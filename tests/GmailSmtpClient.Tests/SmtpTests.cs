using GmailSmtpClient.Models;
using GmailSmtpClient.Services;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Xunit;

namespace GmailSmtpClient.Tests;

public sealed class SmtpTests
{
    // Chỉ dùng loopback với dữ liệu giả, mô phỏng phần hội thoại sau STARTTLS.
    private sealed class LocalService(int port, bool legacy) : IEmailService
    {
        public async Task SendAsync(MimeMessage message, string password, CancellationToken token, SendTrace trace)
        {
            trace.Begin(Stage.Connect);
            var client = new SmtpClient();
            try
            {
                await client.ConnectAsync("127.0.0.1", port, SecureSocketOptions.None, token);
                if (legacy)
                {
                    trace.Begin(Stage.Authenticate);
                    await client.AuthenticateAsync(message.From.Mailboxes.Single().Address, password, token);
                    throw new InvalidOperationException();
                }
                await SmtpEmailService.SubmitAsync(client, message, password, token, trace);
            }
            catch (Exception error) { trace.RecordError(error); throw; }
            finally { await SmtpEmailService.CloseAsync(client, token, trace); }
        }
    }

    private sealed class Server(string scenario)
    {
        public int Logins, Plain, Messages;
        public async Task Run(TcpListener listener, CancellationToken token)
        {
            using var peer = await listener.AcceptTcpClientAsync(token);
            using var stream = peer.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII);
            using var writer = new StreamWriter(stream, Encoding.ASCII) { NewLine = "\r\n", AutoFlush = true };
            await writer.WriteLineAsync("220 test.invalid ESMTP");
            while (await reader.ReadLineAsync(token) is string line)
            {
                if (line.StartsWith("EHLO "))
                {
                    string mechanisms = scenario == "plain" ? "PLAIN" : "LOGIN PLAIN XOAUTH2";
                    await writer.WriteLineAsync($"250-test.invalid\r\n250-SIZE 35882577\r\n250-8BITMIME\r\n250-PIPELINING\r\n250-AUTH {mechanisms}\r\n250-CHUNKING\r\n250 SMTPUTF8");
                }
                else if (line.StartsWith("AUTH PLAIN"))
                {
                    Plain++;
                    if (scenario != "plain") return; // Mô phỏng mất kết nối khi dùng PLAIN.
                    await writer.WriteLineAsync("235 OK");
                }
                else if (line == "AUTH LOGIN")
                {
                    Logins++;
                    await writer.WriteLineAsync("334 VXNlcm5hbWU6");
                    await reader.ReadLineAsync(token);
                    await writer.WriteLineAsync("334 UGFzc3dvcmQ6");
                    bool matched = await reader.ReadLineAsync(token) == Convert.ToBase64String("synthetic"u8);
                    Assert.True(matched);
                    await writer.WriteLineAsync(scenario == "auth" ? "535 PRIVATE_MARKER" : scenario == "busy" ? "454 PRIVATE_MARKER" : "235 OK");
                }
                else if (line.StartsWith("MAIL FROM:"))
                {
                    if (scenario == "before") return;
                    await writer.WriteLineAsync("250 OK");
                }
                else if (line.StartsWith("RCPT TO:"))
                    await writer.WriteLineAsync(scenario == "rcpt" ? "550 PRIVATE_MARKER" : "250 OK");
                else if (line == "DATA")
                {
                    await writer.WriteLineAsync("354 continue");
                    while (true)
                    {
                        var content = await reader.ReadLineAsync(token);
                        if (content == null) throw new EndOfStreamException();
                        if (content == ".") break;
                    }
                    Messages++;
                    if (scenario is "lost" or "small") return;
                    await writer.WriteLineAsync(scenario switch
                    {
                        "reject" => "554 PRIVATE_MARKER",
                        "later" => "451 PRIVATE_MARKER",
                        _ => "250 PRIVATE_MARKER"
                    });
                    if (scenario == "quit") return;
                }
                else if (line == "QUIT")
                {
                    await writer.WriteLineAsync("221 bye");
                    return;
                }
                else if (line == "RSET") await writer.WriteLineAsync("250 OK");
                else throw new InvalidOperationException("Unexpected SMTP verb");
            }
        }
    }

    [Theory]
    [InlineData("legacy", Result.Network, 0, "Xác thực")]
    [InlineData("auth", Result.Auth, 0, "535")]
    [InlineData("busy", Result.Temporary, 0, "454")]
    [InlineData("before", Result.Network, 0, "chưa gửi nội dung")]
    [InlineData("rcpt", Result.Rejected, 0, "550")]
    [InlineData("lost", Result.Unknown, 1, "chưa rõ kết quả DATA")]
    [InlineData("reject", Result.Refused, 1, "554")]
    [InlineData("later", Result.Temporary, 1, "451")]
    [InlineData("quit", Result.Accepted, 1, "SMTP 250")]
    [InlineData("plain", Result.Accepted, 1, "SMTP 250")]
    [InlineData("small", Result.Unknown, 1, "chưa rõ kết quả DATA")]
    [InlineData("ok", Result.Accepted, 1, "SMTP 250")]
    public async Task Dialogue(string scenario, Result expected, int messages, string diagnostic)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var server = new Server(scenario);
        var serve = server.Run(listener, limit.Token);
        var service = new LocalService(((IPEndPoint)listener.LocalEndpoint).Port, scenario == "legacy");
        var dir = Directory.CreateTempSubdirectory("smtp-test-");
        try
        {
            var file = Path.Combine(dir.FullName, "download.jpg");
            File.WriteAllBytes(file, new byte[83131]);
            var draft = new Draft("sender@example.org", "to@example.org", "", "", "PRIVATE_MARKER", "Xin chào", scenario == "small" ? [] : [file]);
            var log = new List<string>();
            var result = await new SendController(service).SendAsync(draft, "syn\u00a0the\u202ftic", limit.Token, log.Add);
            await serve;
            string text = string.Join("\n", log);
            Assert.Equal(expected, result);
            Assert.Equal(messages, server.Messages);
            Assert.Equal(scenario is "legacy" or "plain" ? 1 : 0, server.Plain);
            Assert.Equal(scenario is "legacy" or "plain" ? 0 : 1, server.Logins);
            Assert.Contains(diagnostic, text);
            Assert.Contains("Đóng kết nối", text);
            Assert.Contains(" ms]", text);
            foreach (var secret in new[] { "PRIVATE_MARKER", "example.org", "synthetic", "Xin chào", "download.jpg", file })
                Assert.DoesNotContain(secret, text);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void WrappedTimeoutAndCancellation()
    {
        var log = new List<string>();
        var trace = new SendTrace(log.Add);
        trace.Begin(Stage.Connect);
        var error = new IOException("PRIVATE_MARKER", new SocketException((int)SocketError.TimedOut));
        Assert.Equal(Result.Timeout, trace.Failure(error, false, false));
        Assert.Contains("10060", log[^2]);
        Assert.DoesNotContain("PRIVATE_MARKER", string.Join("", log));
        trace.Report(1);
        Assert.Equal(Result.Unknown, trace.Failure(new OperationCanceledException(), true, false));
        trace.Confirm(250);
        trace.CleanupFailure(error);
        Assert.DoesNotContain("PRIVATE_MARKER", string.Join("", log));
        Assert.Equal(Result.Accepted, trace.Failure(error, false, true));
    }
}
