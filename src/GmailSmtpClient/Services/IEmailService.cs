using MimeKit;

namespace GmailSmtpClient.Services;

public interface IEmailService
{
    Task SendAsync(MimeMessage message, string password, CancellationToken token, SendTrace trace);
}
