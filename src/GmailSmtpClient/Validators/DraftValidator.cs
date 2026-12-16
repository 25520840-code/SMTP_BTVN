using GmailSmtpClient.Models;
using MimeKit;

namespace GmailSmtpClient.Validators;

public sealed class InputError(Result result) : Exception
{
    public Result Result { get; } = result;
}

public static class DraftValidator
{
    public static void Check(Draft draft, string password)
    {
        if (new[] { draft.Sender, password, draft.To, draft.Subject, draft.Body }
            .Any(string.IsNullOrWhiteSpace))
            throw new InputError(Result.Required);
        if (draft.Subject.IndexOfAny(['\r','\n']) >= 0)
            throw new InputError(Result.Subject);
        Parse(draft.Sender);
        foreach (var group in new[] { draft.To, draft.Cc, draft.Bcc })
            foreach (var address in Split(group)) Parse(address);
    }

    public static IEnumerable<string> Split(string group) =>
        string.IsNullOrWhiteSpace(group) ? [] : group.Split([',',';'], StringSplitOptions.TrimEntries);

    public static MailboxAddress Parse(string address)
    {
        var value = address.Trim();
        if (!MailboxAddress.TryParse(value, out var mailbox) || mailbox.Address != value ||
            value.Any(char.IsWhiteSpace) || !mailbox.Domain.Contains('.') ||
            mailbox.Domain.Split('.').Any(s => s.Length == 0 || s.StartsWith('-') || s.EndsWith('-') ||
                s.Any(c => c != '-' && !char.IsLetterOrDigit(c))))
            throw new InputError(Result.Address);
        return mailbox;
    }
}
