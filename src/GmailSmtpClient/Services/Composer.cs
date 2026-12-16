using GmailSmtpClient.Models;
using GmailSmtpClient.Validators;
using MimeKit;

namespace GmailSmtpClient.Services;

public static class Composer
{
    public const int Limit = 18 * 1024 * 1024;

    public static async Task<MimeMessage> BuildAsync(Draft draft, CancellationToken token)
    {
        var message = new MimeMessage { Subject = draft.Subject };
        try
        {
            message.From.Add(DraftValidator.Parse(draft.Sender));
            message.To.AddRange(DraftValidator.Split(draft.To).Select(DraftValidator.Parse));
            message.Cc.AddRange(DraftValidator.Split(draft.Cc).Select(DraftValidator.Parse));
            message.Bcc.AddRange(DraftValidator.Split(draft.Bcc).Select(DraftValidator.Parse));
            var body = new TextPart("plain");
            body.SetText(System.Text.Encoding.UTF8, draft.Body);
            message.Body = body;
            if (draft.Files.Length == 0) return message;

            var mixed = new Multipart("mixed") { body };
            message.Body = mixed;
            long remaining = Limit;
            foreach (string path in draft.Files)
            {
                await using var file = new FileStream(path, FileMode.Open, FileAccess.Read,
                    FileShare.Read, 81920, true);
                if (file.Length > remaining) throw new InputError(Result.TooLarge);
                remaining -= file.Length;
                var bytes = new byte[(int)file.Length];
                await file.ReadExactlyAsync(bytes, token);
                mixed.Add(new MimePart("application", "octet-stream")
                {
                    Content = new MimeContent(new MemoryStream(bytes, false)),
                    ContentDisposition = new ContentDisposition(ContentDisposition.Attachment),
                    ContentTransferEncoding = ContentEncoding.Base64,
                    FileName = Path.GetFileName(path)
                });
            }
            return message;
        }
        catch
        {
            message.Dispose();
            throw;
        }
    }
}
