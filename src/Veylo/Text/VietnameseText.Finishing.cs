namespace Veylo.Text;

public sealed partial class VietnameseText
{
    public override string SettingsPages => "Các trang cài đặt";
    public override string Accounts => "Tài khoản";
    public override string BrowserPage => "Trình duyệt";
    public override string About => "Giới thiệu";
    public override string Theme => "Giao diện";
    public override string LightTheme => "Sáng";
    public override string DarkTheme => "Tối";
    public override string UseLightTheme => "Chuyển sang giao diện sáng";
    public override string UseDarkTheme => "Chuyển sang giao diện tối";
    public override string ReduceMotion => "Giảm chuyển động";
    public override string ReduceMotionHelp => "Tắt chuyển động của nút, menu và vòng tiến trình. Cài đặt của Windows vẫn luôn được tuân theo.";
    public override string ReduceTransparency => "Giảm độ trong suốt";
    public override string ReduceTransparencyHelp => "Hộp thoại che hẳn trang phía sau thay vì làm mờ.";
    public override string OpenAtLogin => "Mở Veylo khi bạn đăng nhập Windows";
    public override string OpenAtLoginFailed => "Windows không cho phép thay đổi.";
    public override string DemoHasNoAccounts => "Bản dùng thử không có tài khoản và máy chủ.";
    public override string NoBrowserHere => "Không kết nối được trình duyệt trên hệ thống này.";

    public override string AboutTagline => "Ứng dụng máy tính cho Bitwarden và Vaultwarden trên Windows.";
    public override string VersionNumber(string version) => $"Phiên bản {version}";
    public override string CheckForUpdates => "Kiểm tra cập nhật";
    public override string CheckForUpdatesDaily => "Mỗi ngày tìm phiên bản mới một lần";
    public override string CheckForUpdatesHelp => "Hỏi GitHub về bản phát hành mới nhất. Không gửi gì về bạn hay kho của bạn, và chỉ cài khi bạn đồng ý.";
    public override string DemoHasNoUpdates => "Bản dùng thử không kết nối mạng, nên không tìm bản cập nhật.";
    public override string CheckingForUpdates => "Đang tìm phiên bản mới…";
    public override string UpToDate => "Đây là phiên bản mới nhất.";
    public override string UpdateIsAvailable(string version) => $"Đã có phiên bản {version}.";
    public override string UpdateShort(string version) => $"Cập nhật lên {version}";
    public override string InstallUpdate => "Cập nhật và mở lại";
    public override string InstallUpdateHelp => "Veylo sẽ đóng, mở lại và ở trạng thái khóa. Hãy lưu nội dung đang sửa trước.";
    public override string DownloadingUpdate(string version, int percent) => $"Đang tải phiên bản {version}: {percent}%";
    public override string RestartingForUpdate => "Đang mở phiên bản mới…";
    public override string UpdateNoConnection => "GitHub không trả lời. Hãy kiểm tra kết nối rồi thử lại.";
    public override string UpdateNoRelease => "Không tìm thấy bản phát hành nào.";
    public override string UpdateBadDownload => "Tệp tải về không đúng với tệp của bản phát hành. Chưa có gì thay đổi.";
    public override string UpdateNotReplaced => "Veylo không ghi được vào thư mục của chính nó. Hãy chuyển Veylo sang thư mục của bạn, hoặc tự tải phiên bản mới.";
    public override string DownloadPage => "Trang tải về";
    public override string LicenseLine => "Phần mềm tự do theo Giấy phép Công cộng GNU phiên bản 3.0.";
    public override string NotAffiliated => "Không liên kết với Bitwarden, Inc. hay dự án Vaultwarden.";
    public override string NoticesLine => "Công trình của người khác mà Veylo dùng được ghi trong THIRD_PARTY_NOTICES.md, kèm theo mỗi bản phát hành và mã nguồn.";
    public override string SourceCode => "Mã nguồn";

    public override string Help => "Trợ giúp";
    public override string FindTopic => "Tìm chủ đề";
    public override string NoMatchingTopics => "Không có chủ đề phù hợp. Hãy thử từ khác.";

    public override IReadOnlyList<HelpTopic> HelpTopics(string paletteKeys) =>
    [
        new("vault", "Kho của bạn",
            "Thông tin đăng nhập, thẻ, danh tính, ghi chú, khoá SSH, tài khoản ngân hàng, giấy phép lái xe và hộ chiếu, cùng thư mục, yêu thích, lưu trữ và thùng rác. Kho dùng chung của tổ chức nằm bên cạnh kho của bạn. Chọn nhiều mục bằng Ctrl+bấm, Shift+bấm hoặc Ctrl+A để thao tác cùng lúc."),
        new("search", "Tìm kiếm",
            "Ctrl+F đưa đến ô phía trên danh sách, ô này tìm trong mọi kho đang mở theo tên, tên đăng nhập hoặc trang web. Bộ lọc giữ nguyên đến khi bạn bỏ: gõ bộ lọc, chẳng hạn type:card, hoặc chọn trong menu Bộ lọc. Backspace trong ô trống bỏ bộ lọc cuối."),
        new("palette", "Tìm kiếm và lệnh",
            (paletteKeys.Length == 0 ? "Đặt phím tắt trong Cài đặt › Phím tắt toàn hệ thống để mở từ mọi chương trình; trong Veylo dùng Ctrl+K."
                : $"{paletteKeys} mở từ mọi chương trình, Ctrl+K mở trong Veylo.")
            + " Ở đây bạn tìm mục hoặc chạy lệnh. Khi mở trên chương trình khác, Enter sao chép mật khẩu của thông tin đăng nhập; nếu bật so khớp với trang web đang mở, thông tin đăng nhập của trang trên trình duyệt được xếp đầu."),
        new("copy", "Sao chép",
            "Thông tin bí mật đã sao chép không vào lịch sử clipboard và được xoá sau một lúc; chọn thời gian trong Cài đặt › Bảo mật. Công cụ điều khiển từ xa hoặc công cụ clipboard vẫn có thể lấy một bản."),
        new("lock", "Khoá và mở khoá",
            "Veylo khoá sau một thời gian không dùng, và khi Windows ngủ hoặc khoá màn hình. Mã PIN có thể mở khoá thay cho master password: bật trong Cài đặt › Tài khoản."),
        new("codes", "Mã xác minh",
            "Thông tin đăng nhập có khoá xác thực hiện mã và số giây còn lại. Khi sửa mục, có thể đọc mã QR của trang từ màn hình, tệp ảnh hoặc clipboard."),
        new("browser", "Tiện ích trình duyệt",
            "Bật trong Cài đặt › Trình duyệt rồi bấm Kết nối cạnh trình duyệt của bạn. Các bước thêm tiện ích hiện ngay ở đó cho tới khi tiện ích liên lạc được với Veylo. Điền và sao chép đều hỏi bạn trong Veylo trước."),
        new("watchtower", "Watchtower",
            "Watchtower liệt kê mật khẩu yếu, dùng lại hoặc bị lộ, thông tin đăng nhập còn dùng http, và trang có đăng nhập hai bước. Kiểm tra lộ mật khẩu chỉ gửi năm ký tự đầu của dấu vân tay mật khẩu."),
        new("send", "Send",
            "Send chia sẻ văn bản hoặc tệp bằng liên kết mã hoá, liên kết ngừng hoạt động vào ngày bạn chọn."),
        new("offline", "Khi không có mạng",
            "Bạn có thể mở khoá và đọc bản sao kho trên máy này. Thay đổi cần máy chủ và không được giữ lại để gửi sau."),
        new("transfer", "Nhập và xuất",
            "Nhập từ trình quản lý mật khẩu khác, và xuất kho của bạn, trong Cài đặt › Chung. Tệp xuất không mã hoá chứa mọi mật khẩu ở dạng đọc được: xoá nó khi dùng xong."),
    ];

    public override string ShowShortcuts => "Phím tắt bàn phím";
    public override string FindShortcut => "Tìm phím hoặc lệnh";
    public override string NoMatchingShortcuts => "Không có phím phù hợp. Hãy thử từ khác.";
    public override string KeysEverywhere => "Trong mọi chương trình";
    public override string KeysInVeylo => "Trong Veylo";
    public override string KeysInSearchBox => "Trong ô tìm kiếm";
    public override string KeysInList => "Trong danh sách mục";
    public override string KeysInPalette => "Trong tìm kiếm và lệnh";
    public override string KeysInDialogs => "Trong hộp thoại";
    public override string FiltersToType => "Bộ lọc gõ được";
    public override string ClickKey => "bấm";
    public override string FocusSearch => "Đến ô tìm kiếm";
    public override string ChooseSuggestion => "Chọn gợi ý";
    public override string AcceptSuggestion => "Lấy gợi ý";
    public override string ClearSearchStep => "Đóng gợi ý, rồi xoá chữ, rồi bỏ bộ lọc";
    public override string RemoveLastFilter => "Bỏ bộ lọc cuối";
    public override string IntoList => "Xuống danh sách";
    public override string MoveInList => "Di chuyển giữa các mục";
    public override string SelectSeveral => "Chọn nhiều mục";
    public override string SelectAll => "Chọn mọi mục trong danh sách";
    public override string PasswordUpdated(string when) => $"Đổi mật khẩu {when}";
    public override string PasswordHistory(int count) => string.Create(Culture, $"Lịch sử mật khẩu ({count})");
    public override string RevealAll => "Hiện tất cả";
    public override string HideAll => "Ẩn tất cả";
    public override string EarlierPassword(int number) => string.Create(Culture, $"mật khẩu cũ {number}");
    public override string Replaced(string when) => $"Đã thay {when}";
    public override string PasswordHistoryNote => "Các mật khẩu trước đây của mục này. Năm mật khẩu gần nhất được giữ lại.";
    public override string RunHighlighted => "Dùng mục đang được chọn";
    public override string ShowActions => "Hiện thao tác của mục";
    public override string GoBack => "Quay lại, hoặc đóng";
    public override string CloseDialog => "Đóng hộp thoại";
    public override string NextControl => "Sang điều khiển tiếp theo";
    public override string PressControl => "Bấm điều khiển đang được chọn";
}
