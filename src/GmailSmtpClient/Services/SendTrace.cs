using System.Diagnostics;
using System.Net.Sockets;
using GmailSmtpClient.Models;
using GmailSmtpClient.Validators;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;

namespace GmailSmtpClient.Services;

public enum Stage { Compose, Connect, Authenticate, Submit, Data, Cleanup }

public sealed class SendTrace(Action<string>? log) : ITransferProgress
{
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private int dataStarted;
    public Stage Current { get; private set; } = Stage.Compose;
    public bool Accepted { get; private set; }

    private static string Label(Stage stage) => stage switch
    {
        Stage.Compose => "Kiểm tra và soạn thư",
        Stage.Connect => "Kết nối Gmail và thiết lập STARTTLS",
        Stage.Authenticate => "Xác thực Gmail",
        Stage.Submit => "Gửi địa chỉ người gửi và người nhận",
        Stage.Data => "Truyền DATA và chờ Gmail xác nhận",
        _ => "Đóng kết nối"
    };

    private void Write(Stage stage, string detail) =>
        log?.Invoke($"[+{clock.ElapsedMilliseconds} ms] {Label(stage)} — {detail}");

    public void Begin(Stage stage)
    {
        Current = stage;
        Write(stage, "đang xử lý…");
    }

    // MailKit có thể báo tiến độ trên luồng nền. Chỉ báo lần đầu.
    public void Report(long bytesTransferred, long totalSize) => Report(bytesTransferred);
    public void Report(long bytesTransferred)
    {
        if (bytesTransferred > 0 && Interlocked.Exchange(ref dataStarted, 1) == 0)
            Begin(Stage.Data);
    }

    internal void Confirm(int status)
    {
        Accepted = true;
        Write(Stage.Data, $"Gmail đã nhận thư (SMTP {status}).");
    }

    private bool errorRecorded;
    internal void RecordError(Exception error)
    {
        if (errorRecorded) return;
        errorRecorded = true;
        Write(Current, $"gặp lỗi ({Code(error)}).");
    }

    internal void Cleanup(string detail) => Write(Stage.Cleanup, detail);
    internal void CleanupFailure(Exception error) =>
        Write(Stage.Cleanup, $"không hoàn tất ({Code(error)}). Kết quả gửi giữ nguyên.");

    private static IEnumerable<Exception> Chain(Exception ex)
    {
        Exception? current = ex;
        for (int i = 0; i < 6 && current != null; i++, current = current.InnerException)
            yield return current;
    }

    // Với AUTH, MailKit có thể chỉ đặt mã vào đầu thông báo.
    // Chỉ trả về hằng số đã biết, không chép bất kỳ chuỗi nào từ máy chủ.
    private static int? AuthCode(AuthenticationException error)
    {
        foreach (int code in new[] { 421, 432, 454, 500, 501, 504, 530, 534, 535, 538 })
            if (error.Message.StartsWith($"{code}:", StringComparison.Ordinal))
                return code;
        return null;
    }

    private static string Code(Exception error) => string.Join(" / ", Chain(error).Select(ex => ex switch
    {
        SocketException s => $"SocketException {(int)s.SocketErrorCode}",
        SmtpCommandException s => $"SMTP {(int)s.StatusCode}",
        SmtpProtocolException => "SmtpProtocolException",
        SslHandshakeException => "SslHandshakeException",
        System.Security.Authentication.AuthenticationException => "TLS",
        AuthenticationException a when AuthCode(a) is int code => $"AuthenticationException SMTP {code}",
        AuthenticationException => "AuthenticationException",
        TimeoutException => "TimeoutException",
        OperationCanceledException => "OperationCanceledException",
        IOException => "IOException",
        NotSupportedException => "NotSupportedException",
        UnauthorizedAccessException => "UnauthorizedAccessException",
        InputError => "InputError",
        _ => "Khác"
    }));

    internal Result Failure(Exception error, bool cancelled, bool expired)
    {
        if (Accepted) return Result.Accepted;
        var chain = Chain(error).ToArray();
        var smtp = chain.OfType<SmtpCommandException>().FirstOrDefault();
        bool rejected = smtp != null && (int)smtp.StatusCode is >= 400 and < 600;
        var result = error switch
        {
            InputError input => input.Result,
            _ when Current == Stage.Data && !rejected => Result.Unknown,
            AuthenticationException a when AuthCode(a) is < 500 => Result.Temporary,
            _ when rejected && (int)smtp!.StatusCode < 500 => Result.Temporary,
            _ when rejected && (Current == Stage.Authenticate || (int)smtp!.StatusCode is 530 or 534 or 535) => Result.Auth,
            _ when rejected && smtp!.ErrorCode == SmtpErrorCode.RecipientNotAccepted => Result.Rejected,
            _ when rejected => Result.Refused,
            _ when cancelled => Result.Cancelled,
            _ when expired || chain.Any(e => e is TimeoutException or OperationCanceledException
                or SocketException { SocketErrorCode: SocketError.TimedOut }) => Result.Timeout,
            FileNotFoundException or DirectoryNotFoundException when Current == Stage.Compose => Result.Missing,
            UnauthorizedAccessException or IOException when Current == Stage.Compose => Result.Unreadable,
            SslHandshakeException or System.Security.Authentication.AuthenticationException => Result.Tls,
            NotSupportedException when Current == Stage.Connect => Result.Tls,
            NotSupportedException when Current == Stage.Authenticate => Result.Auth,
            AuthenticationException or ServiceNotAuthenticatedException => Result.Auth,
            SocketException or IOException or SmtpProtocolException or ServiceNotConnectedException => Result.Network,
            _ => Result.Unexpected
        };
        var state = result == Result.Unknown ? "chưa rõ kết quả DATA" :
            rejected ? "máy chủ từ chối" : "chưa gửi nội dung thư";
        string advice = (result, Current) switch
        {
            (Result.Network, Stage.Connect) => " Kiểm tra mạng và cổng 587.",
            (Result.Network, Stage.Authenticate) => " Phiên xác thực bị ngắt. Kiểm tra kết nối trước khi đăng nhập lại.",
            (Result.Network, Stage.Submit) => " Kiểm tra kết nối tới máy chủ SMTP.",
            _ => ""
        };
        RecordError(error);
        Write(Current, $"{state}.{advice}");
        return result;
    }
}
