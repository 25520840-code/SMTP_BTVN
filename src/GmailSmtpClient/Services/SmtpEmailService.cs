using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace GmailSmtpClient.Services;

public sealed class SmtpEmailService : IEmailService
{
    public async Task SendAsync(MimeMessage message, string password, CancellationToken token, SendTrace trace)
    {
        trace.Begin(Stage.Connect);
        var client = new SmtpClient { Timeout = 60000 };
        try
        {
            using (var connect = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                connect.CancelAfter(TimeSpan.FromSeconds(60));
                await client.ConnectAsync("smtp.gmail.com", 587, SecureSocketOptions.StartTls, connect.Token);
            }
            if (!client.IsSecure) throw new NotSupportedException();
            await SubmitAsync(client, message, password, token, trace);
        }
        catch (Exception error)
        {
            trace.RecordError(error);
            throw;
        }
        finally
        {
            await CloseAsync(client, token, trace);
        }
    }

    internal static async Task SubmitAsync(SmtpClient client, MimeMessage message, string password,
        CancellationToken token, SendTrace trace)
    {
        trace.Begin(Stage.Authenticate);
        string sender = message.From.Mailboxes.Single().Address;
        // Chọn một cơ chế được quảng bá, không thử lại khi xác thực thất bại.
        SaslMechanism mechanism = client.AuthenticationMechanisms.Contains("LOGIN")
            ? new SaslMechanismLogin(sender, password)
            : client.AuthenticationMechanisms.Contains("PLAIN")
                ? new SaslMechanismPlain(sender, password)
                : throw new NotSupportedException();
        using (var auth = CancellationTokenSource.CreateLinkedTokenSource(token))
        {
            auth.CancelAfter(TimeSpan.FromSeconds(60));
            await client.AuthenticateAsync(mechanism, auth.Token);
        }

        trace.Begin(Stage.Submit);
        var result = (SmtpSendResult)await client.SendAsync(message, token, trace);
        trace.Confirm((int)result.StatusCode);
    }

    internal static async Task CloseAsync(SmtpClient client, CancellationToken token, SendTrace trace)
    {
        trace.Cleanup("đang xử lý…");
        try
        {
            if (client.IsConnected)
            {
                using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(4));
                await client.DisconnectAsync(!token.IsCancellationRequested, cleanup.Token);
            }
            trace.Cleanup("đã ngắt kết nối.");
        }
        catch (Exception e) { trace.CleanupFailure(e); }
        finally
        {
            try { client.Dispose(); }
            catch (Exception e) { trace.CleanupFailure(e); }
        }
    }
}
