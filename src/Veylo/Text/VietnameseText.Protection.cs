namespace Veylo.Text;

public sealed partial class VietnameseText
{
    public override string Security => "Bảo mật";
    public override string LockAfterInactivity => "Khoá khi không dùng";
    public override string WhenTimedOut => "Khi hết thời gian";
    public override string NeverTime => "Không bao giờ";
    public override string Minutes(int minutes) => minutes == 60 ? "1 giờ" : $"{minutes} phút";
    public override string LockOnSleep => "Khoá khi máy ngủ hoặc khi khoá màn hình";
    public override string ClearCopiedAfter => "Xoá nội dung đã sao chép sau";
    public override string Seconds(int seconds) => seconds switch
    {
        60 => "1 phút",
        120 => "2 phút",
        _ => $"{seconds} giây",
    };
    public override string ClipboardHelp =>
        "Nội dung đã sao chép không vào lịch sử clipboard. Công cụ điều khiển máy từ xa vẫn có thể giữ một bản.";
    public override string HideFromCapture => "Ẩn Veylo khỏi chia sẻ màn hình và ảnh chụp";
    public override string HideFromCaptureHelp => "Cuộc họp, bản ghi và ảnh chụp không thấy cửa sổ của Veylo. Hầu hết công cụ điều khiển từ xa cũng vậy, nên đừng bật khi bạn đang dùng máy này từ máy khác.";
    public override string DefaultChoice(string value) => $"Mặc định ({value})";
    public override string AccountLockAfter(string email) => $"Khoá khi không dùng, {email}";
    public override string AccountWhenTimedOut(string email) => $"Khi hết thời gian, {email}";

    public override string CopiedClears(string name, int seconds) => $"Đã sao chép: {name} · xoá sau {seconds} giây";
    public override string ClearClipboard => "Xoá clipboard";
    public override string ClipboardCleared => "Đã xoá clipboard";
    public override string CouldNotCopy => "Không sao chép được vào clipboard.";

    public override string ConfirmItsYou => "Xác nhận là bạn";
    public override string AsksForMasterPassword(string name) => $"“{name}” yêu cầu master password.";

    public override string Pin => "PIN";
    public override string PinAgain => "Nhập lại PIN";
    public override string UnlockWithPin => "Mở khoá bằng PIN";
    public override string PinHelp => "PIN ngắn dùng thay master password. Sai năm lần thì PIN bị tắt.";
    public override string UnlockHello => "Mở khoá bằng Windows Hello";
    public override string HelloHelp => "Mở khoá tài khoản này trên máy này, kể cả sau khi khởi động lại. Xác nhận master password để bật.";
    public override string HelloFailed => "Không mở khoá được bằng Windows Hello. Hãy dùng master password rồi thiết lập lại Windows Hello.";
    public override string HelloSetupFailed => "Không thay đổi được Windows Hello. Hãy thử lại.";
    public override string HelloNotSetUp => "Máy này chưa thiết lập Windows Hello. Trong Windows, mở Settings › Accounts › Sign-in options, thêm mã PIN Windows Hello rồi bật lại ở đây.";
    public override string UnlockOnceForPin => "Mở khoá tài khoản này một lần để đặt PIN.";
    public override string PinAfterRestart => "Hỏi master password sau khi khởi động lại";
    public override string PinMinimum => "Ít nhất 4 ký tự";
    public override string PinMismatch => "Hai PIN không khớp.";
    public override string PinWarning => "Ai biết PIN đều mở được tài khoản này trên máy này.";
    public override string TurnOn => "Bật";
    public override string SetPinFor(string email) => $"Đặt PIN cho {email}";
    public override string CouldNotSetPin => "Không đặt được PIN. Mở khoá tài khoản rồi thử lại.";
    public override string UseMasterPassword => "Dùng master password";
    public override string UsePin => "Dùng PIN";
    public override string WrongPin(int triesLeft) => $"PIN sai. Còn {triesLeft} lần thử.";
    public override string PinErased => "Nhập sai PIN quá nhiều lần nên PIN đã tắt. Hãy dùng master password.";
    public override string PinGone => "Không còn mở khoá được bằng PIN. Hãy dùng master password.";
}
