using GmailSmtpClient.Models;
using GmailSmtpClient.Services;
using MailKit.Security;
using MailKit.Net.Smtp;
using MimeKit;
using System.Net.Sockets;
using Xunit;

namespace GmailSmtpClient.Tests;

public sealed class OfflineTests : IDisposable
{
    private static readonly Draft Basic = new("sender@example.org", "to@example.org", "", "", "Test", "Hello", []);
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("nt106-");
    private string FileOf(string name, params byte[] data)
    {
        string path = Path.Combine(folder.FullName, name);
        File.WriteAllBytes(path, data);
        return path;
    }

    private sealed class Fake(Func<Task> action) : IEmailService
    {
        public int Calls;
        public Task SendAsync(MimeMessage message, string password, CancellationToken token, SendTrace trace)
        {
            trace.Begin(Stage.Connect);
            Interlocked.Increment(ref Calls);
            return action();
        }
    }

    private static Task<Result> Try(Draft draft, Exception? error = null, string value = "synthetic") =>
        new SendController(new Fake(() => error == null ? Task.CompletedTask : Task.FromException(error)))
            .SendAsync(draft, value, default);

    private static async Task<MimeMessage> RoundTrip(Draft draft)
    {
        using var original = await Composer.BuildAsync(draft, default);
        using var stream = new MemoryStream();
        await original.WriteToAsync(stream);
        stream.Position = 0;
        return await MimeMessage.LoadAsync(stream);
    }

    [Fact] public async Task TC01_Plain()
    {
        using var m = await RoundTrip(Basic);
        Assert.Equal("Hello", m.TextBody!.TrimEnd());
        Assert.Empty(m.Attachments);
        Assert.Equal(Result.Accepted, await Try(Basic));
    }

    [Fact] public async Task TC02_Vietnamese()
    {
        const string text = "Xin chào,\nĐường phố, biển xanh, tiếng Việt\nĂ Â Đ Ê Ô Ơ Ư\nă â đ ê ô ơ ư";
        using var m = await RoundTrip(Basic with { Body = text });
        Assert.Equal(text, m.TextBody!.ReplaceLineEndings("\n").TrimEnd());
        Assert.Equal("utf-8", m.Body!.ContentType.Charset, true);
    }

    [Fact] public async Task TC03_OneFile()
    {
        using var m = await RoundTrip(Basic with { Files = [FileOf("a.txt", 65)] });
        Assert.IsType<Multipart>(m.Body);
        Assert.Single(m.Attachments);
    }

    [Fact] public async Task TC04_Multiple()
    {
        using var m = await RoundTrip(Basic with { Files = [FileOf("a", 1), FileOf("b", 2)] });
        Assert.Equal(new[] { "a", "b" }, m.Attachments.Cast<MimePart>().Select(x => x.FileName));
    }

    [Fact] public async Task TC05_UnicodeFileName()
    {
        const string name = "Tài liệu kiểm thử tiếng Việt.txt";
        using var m = await RoundTrip(Basic with { Files = [FileOf(name, 1)] });
        Assert.Equal(name, m.Attachments.Cast<MimePart>().Single().FileName);
    }

    [Fact] public async Task TC06_InvalidRecipient()
    {
        foreach (var bad in new[] { "name", "a@", "x@local", "a@example.org, ", "a@b.co\r\nBcc:x@y.co" })
            Assert.Equal(Result.Address, await Try(Basic with { To = bad }));
        Assert.Equal(Result.Address, await Try(Basic with { Bcc = "bad" }));
        Assert.Equal(Result.Rejected, await Try(Basic, new SmtpCommandException(
            SmtpErrorCode.RecipientNotAccepted, (SmtpStatusCode)550, MailboxAddress.Parse(Basic.To), "synthetic")));
    }

    [Fact] public async Task TC07_AuthSimulation() =>
        Assert.Equal(Result.Auth, await Try(Basic, new AuthenticationException("synthetic")));

    [Fact] public async Task TC08_Required()
    {
        foreach (var d in new[] { Basic with { Sender = "" }, Basic with { To = "" },
            Basic with { Subject = "" }, Basic with { Body = " " } })
            Assert.Equal(Result.Required, await Try(d));
        Assert.Equal(Result.Required, await Try(Basic, value: ""));
    }

    [Fact] public async Task TC09_FileErrors()
    {
        Assert.Equal(Result.Missing, await Try(Basic with { Files = [Path.Combine(folder.FullName, "missing")] }));
        var path = FileOf("large");
        using (var file = File.OpenWrite(path))
        {
            file.SetLength(Composer.Limit + 1);
            Assert.Equal(Result.Unreadable, await Try(Basic with { Files = [path] }));
        }
        Assert.Equal(Result.TooLarge, await Try(Basic with { Files = [path] }));
    }

    [Fact] public async Task TC10_NetworkSimulation()
    {
        Assert.Equal(Result.Network, await Try(Basic, new SocketException((int)SocketError.NetworkDown)));
        Assert.Equal(Result.Timeout, await Try(Basic, new TimeoutException()));
        Assert.Equal(Result.Tls, await Try(Basic, new System.Security.Authentication.AuthenticationException()));
        Assert.Equal(Result.Cancelled, await new SendController(new Fake(() => Task.CompletedTask))
            .SendAsync(Basic, "synthetic", new CancellationToken(true)));
    }

    [Fact] public async Task TC11_Recipients()
    {
        var d = Basic with { To = "a@example.org; b@example.org", Cc = "c@example.org", Bcc = "d@example.org" };
        using var m = await Composer.BuildAsync(d, default);
        Assert.Equal(2, m.To.Count);
        Assert.Single(m.Cc);
        Assert.Single(m.Bcc);
        Assert.Equal(Result.Accepted, await Try(d));
    }

    [Fact] public async Task TC12_Subject()
    {
        const string subject = "Kiểm thử gửi thư điện tử bằng giao thức SMTP";
        using var m = await RoundTrip(Basic with { Subject = subject });
        Assert.Equal(subject, m.Subject);
    }

    [Fact] public async Task TC13_Integrity()
    {
        var data = Enumerable.Range(0, 65537).Select(i => (byte)i).ToArray();
        using var m = await RoundTrip(Basic with { Files = [FileOf("binary.dat", data)] });
        using var target = new MemoryStream();
        await m.Attachments.Cast<MimePart>().Single().Content!.DecodeToAsync(target);
        Assert.Equal(data, target.ToArray());
    }

    [Fact] public async Task TC14_Guard()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = new Fake(() => gate.Task);
        var controller = new SendController(fake);
        var first = controller.SendAsync(Basic, "synthetic", default);
        Assert.Equal(Result.Busy, await controller.SendAsync(Basic, "synthetic", default));
        gate.SetResult();
        Assert.Equal(Result.Accepted, await first);
        Assert.Equal(1, fake.Calls);
        Assert.Equal(Result.Accepted, await controller.SendAsync(Basic, "synthetic", default));
    }

    [Fact] public async Task TC15_LogPrivacy()
    {
        const string marker = "SYNTHETIC_MARKER";
        var result = await Try(Basic, new AuthenticationException(marker), marker);
        var log = string.Join("\n", Enum.GetValues<Result>().Append(result).Select(Notices.Log));
        foreach (var text in new[] { marker, Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(marker)),
            Basic.Sender, Basic.To, Basic.Body, Basic.Subject })
            Assert.DoesNotContain(text, log);
    }

    public void Dispose() => folder.Delete(true);
}
