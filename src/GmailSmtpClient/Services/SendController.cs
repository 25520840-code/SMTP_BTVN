using GmailSmtpClient.Models;
using GmailSmtpClient.Validators;

namespace GmailSmtpClient.Services;

public sealed class SendController(IEmailService service)
{
    private int busy;

    public async Task<Result> SendAsync(Draft draft, string password, CancellationToken cancel,
        Action<string>? log = null)
    {
        if (Interlocked.Exchange(ref busy, 1) != 0) return Result.Busy;
        var trace = new SendTrace(log);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        deadline.CancelAfter(TimeSpan.FromMinutes(5));
        try
        {
            trace.Begin(Stage.Compose);
            deadline.Token.ThrowIfCancellationRequested();
            DraftValidator.Check(draft, password);
            using var message = await Composer.BuildAsync(draft, deadline.Token);
            string normalized = string.Concat(password.Where(c => !char.IsWhiteSpace(c)));
            await service.SendAsync(message, normalized, deadline.Token, trace);
            return Result.Accepted;
        }
        catch (Exception ex)
        {
            return trace.Failure(ex, cancel.IsCancellationRequested, deadline.IsCancellationRequested);
        }
        finally { Interlocked.Exchange(ref busy, 0); }
    }
}
