namespace GmailSmtpClient.Models;

public sealed record Draft(string Sender, string To, string Cc, string Bcc,
    string Subject, string Body, string[] Files);

public enum Result
{
    Sending, Accepted, Busy, Required, Address, Subject, Missing, Unreadable,
    TooLarge, Auth, Network, Timeout, Tls, Rejected, Cancelled, Unknown, Temporary, Refused, Unexpected
}

public static class Notices
{
    public static string Describe(Result result) => result switch
    {
        Result.Sending => "Đang chuẩn bị và gửi thư…",
        Result.Accepted => "Gmail đã nhận thư để chuyển tiếp.",
        Result.Busy => "Đang gửi một thư khác.",
        Result.Required => "Điền người gửi, mật khẩu ứng dụng, người nhận, tiêu đề và nội dung.",
        Result.Address => "Địa chỉ không hợp lệ. Dùng dạng ten@example.org, phân cách bằng dấu phẩy.",
        Result.Subject => "Tiêu đề không được chứa ký tự xuống dòng.",
        Result.Missing => "Không tìm thấy tệp. Vui lòng chọn lại.",
        Result.Unreadable => "Không đọc được tệp. Kiểm tra quyền truy cập hoặc đóng tệp.",
        Result.TooLarge => "Tổng dung lượng tệp vượt giới hạn 18 MiB của ứng dụng.",
        Result.Auth => "Xác thực thất bại. Kiểm tra tài khoản và mật khẩu ứng dụng.",
        Result.Network => "Chưa gửi nội dung thư. Kiểm tra mạng và bước lỗi trong nhật ký.",
        Result.Timeout => "Hết thời gian chờ trước khi gửi nội dung. Kiểm tra kết nối.",
        Result.Tls => "Không thiết lập được TLS. Kiểm tra đồng hồ và chứng chỉ.",
        Result.Rejected => "Máy chủ từ chối người nhận. Kiểm tra địa chỉ.",
        Result.Cancelled => "Đã hủy trước khi gửi nội dung.",
        Result.Unknown => "Chưa rõ Gmail đã nhận thư. Kiểm tra Đã gửi và bên nhận trước khi thử lại.",
        Result.Temporary => "Máy chủ tạm từ chối. Xem mã SMTP trong nhật ký và thử lại sau.",
        Result.Refused => "Máy chủ từ chối. Xem mã SMTP, kiểm tra người gửi và nội dung thư.",
        _ => "Chưa gửi được thư. Xem bước lỗi trong nhật ký."
    };

    public static string Log(Result result) => $"[{DateTime.Now:HH:mm:ss}] {Describe(result)}";
}
