namespace Veylo.Text;

public sealed partial class VietnameseText
{
    public override string ClockWrong(int seconds) =>
        $"Đồng hồ máy tính {(seconds < 0 ? "chậm" : "nhanh")} {ClockSpan(Math.Abs((long)seconds))}";

    public override string ClockWrongMessage =>
        "So với máy chủ của tài khoản. Mã dùng một lần có thể bị từ chối. Để chỉnh lại, mở Cài đặt của Windows › " +
        "Thời gian & ngôn ngữ › Ngày & giờ (Date & time) rồi chọn Đồng bộ ngay (Sync now).";

    public override string ClockWrongShort =>
        "Mã có thể bị từ chối. Mở Cài đặt của Windows › Thời gian & ngôn ngữ › Ngày & giờ rồi chọn Đồng bộ ngay (Sync now).";

    string ClockSpan(long seconds) => seconds switch
    {
        < 120 => string.Create(Culture, $"{seconds:N0} giây"),
        < 2 * 3600 => string.Create(Culture, $"{seconds / 60:N0} phút"),
        < 2 * 86400 => string.Create(Culture, $"{seconds / 3600:N0} giờ"),
        _ => string.Create(Culture, $"{seconds / 86400:N0} ngày"),
    };
}
