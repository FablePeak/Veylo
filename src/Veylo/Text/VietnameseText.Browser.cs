namespace Veylo.Text;

public sealed partial class VietnameseText
{
    public override string BrowserOff => "Hãy bật tiện ích trình duyệt trong Veylo › Cài đặt.";
    public override string BrowserLocked => "Kho đang khoá. Hãy mở khoá Veylo trước.";
    public override string BrowserNotApproved => "Không được cho phép.";
    public override string BrowserLoginGone => "Thông tin đăng nhập đó không còn trong kho.";
    public override string BrowserUnreadable => "Veylo không đọc được yêu cầu. Tiện ích có cùng phiên bản không?";
    public override string BrowserUnsupported => "Veylo không hỗ trợ yêu cầu này.";
    public override string BrowserNoAnswer => "Veylo không trả lời được.";
    public override string BrowserNothingToSave => "Không có gì để lưu.";
    public override string BrowserAlreadyAnswered => "Đã trả lời trong Veylo.";
    public override string BrowserChooseAccount => "Hãy chọn một tài khoản đã mở khoá.";
    public override string BrowserChooseFolder => "Hãy chọn thư mục khác.";
    public override string BrowserChooseLogin => "Hãy chọn một đăng nhập trong Veylo, hoặc lưu thành mục mới.";
    public override string BrowserLoginChanged => "Đăng nhập này đã bị sửa hoặc xoá. Hãy chọn lại.";
    public override string BrowserSaving => "Đang lưu…";
    public override string BrowserCouldNotSave => "Không lưu được. Mục này vẫn đang chờ trong Veylo.";
    public override string BrowserNotForSite(string name, string host) => $"“{name}” không dành cho {host}.";
    public override string BrowserSignsInWith(string name, string provider) => $"“{name}” đăng nhập bằng {provider}: hãy dùng nút đó trên trang.";
    public override string BrowserHasNo(string name, string what) => $"“{name}” không có {what}.";
    public override string BrowserOpenInVeylo(string name) => $"“{name}” yêu cầu master password; hãy mở trong Veylo.";
    public override string BrowserSiteNotAdded(string name) => $"Không thêm được trang vào “{name}”.";

    public override string BrowserFieldName(string field) => field switch
    {
        "username" => "tên đăng nhập",
        "totp" => "mã xác minh",
        _ => "mật khẩu",
    };

    public override string UnknownBrowser => "Một chương trình";
    public override string BrowserAsksTitle(string browser) => $"{browser} đang hỏi";
    public override string BrowserAsks(string browser, string action) => $"Cho phép {browser} {action}?";
    public override string BrowserShowCodes(string host) => $"hiện mã xác minh cho {host}";
    public override string BrowserFill(string name, string host) => $"điền “{name}” trên {host}";
    public override string BrowserFillAndAdd(string name, string host) => $"điền “{name}” trên {host} và thêm trang này vào thông tin đăng nhập";
    public override string BrowserFillElsewhere(string name, string host) => $"điền “{name}” trên {host}, một trang chưa được lưu cho mục này";
    public override string BrowserCopy(string what, string name, string host) => $"sao chép {what} của “{name}” cho {host}";
    public override string BrowserUnencrypted(string action) =>
        $"{action}, qua http:// không mã hoá, nơi người khác trên mạng có thể đọc được";
    public override string BrowserUpdatePassword(string name, string? detail, string host) =>
        $"cập nhật mật khẩu của “{name}”{InBrackets(detail)} từ {host}";
    public override string BrowserAddUsername(string name, string? detail, string host) =>
        $"thêm email vào “{name}”{InBrackets(detail)} từ {host}";
    public override string BrowserShowFolders(string account) => $"hiện tên các thư mục của {account}";
    public override string Allow => "Cho phép";

    public override string LoginsToSave(int count) => $"{count} đăng nhập chờ lưu";
    public override string LoginsToSaveTitle => "Đăng nhập chờ lưu";
    public override string SaveLoginFor(string site) => $"Lưu thông tin đăng nhập cho {site}?";
    public override string UpdatePasswordFor(string name) => $"Cập nhật mật khẩu cho “{name}”?";
    public override string RememberSignIn(string site, string provider) => $"Ghi nhớ rằng bạn đăng nhập {site} bằng {provider}?";
    public override string ChooseLoginFor(string site) => $"Cập nhật đăng nhập nào của {site}?";
    public override string LoginToUpdate => "Đăng nhập cần cập nhật";
    public override string ChooseLoginToUpdate => "Chọn một đăng nhập hoặc lưu thành mục mới";
    public override string SaveAsNew => "Lưu thành mục mới";
    public override string LoginToUpdateGone => "Đăng nhập cần cập nhật đã bị sửa hoặc xoá.";
    public override string ChangeDestination => "Đổi nơi lưu…";
    public override string AccountUnavailable => "Tài khoản không dùng được";
    public override string FolderUnavailable => "Thư mục không dùng được";
    public override string Discard => "Bỏ";
    public override string Update => "Cập nhật";
    public override string NoUsername => "Không có tên đăng nhập";
    public override string SavesTo(string account) => $"Lưu vào {account}";
    public override string FromYourBrowser(string host) => $"Từ trình duyệt · {host}";
    public override string SaveForNamed(string action, string subject) => $"{action}: {subject}";

    public override string BrowserExtension => "Tiện ích trình duyệt";
    public override string BrowserAllow => "Cho phép tiện ích trình duyệt";
    public override string BrowserAutoShowLabel => "Hiện gợi ý khi chọn ô đăng nhập";
    public override string BrowserCopyTotpLabel => "Sao chép mã xác minh sau khi điền đăng nhập";
    public override string BrowserAskLabel => "Hỏi trước khi điền";
    public override string AskEveryTime => "Lần nào cũng hỏi";
    public override string AskOncePerMinute => "Mỗi phút một lần";
    public override string AskOncePerTenMinutes => "10 phút một lần";
    public override string AskUntilLock => "Một lần, đến khi khoá kho";
    public override string BrowserHint => "Gợi ý chỉ hiện tên và tên đăng nhập. Điền và sao chép đều hỏi bạn ở đây trước, và không có gì được lưu khi bạn chưa trả lời. Tiện ích chỉ hoạt động khi Veylo đang chạy.";
    public override string ConnectBrowser => "Kết nối trình duyệt";
    public override string ConnectHint => "Kết nối cho phép trình duyệt liên lạc với Veylo. Trình duyệt còn cần có tiện ích Veylo. Kết nối lại nếu bạn chuyển Veylo sang chỗ khác. Nếu Brave hoặc Vivaldi không tìm thấy Veylo, hãy kết nối cả Google Chrome.";
    public override string BrowserIsConnected => "Đã kết nối";
    public override string BrowserIsNotConnected => "Chưa kết nối";
    public override string BrowserIsWaiting => "Đang chờ tiện ích";
    public override string BrowserIsOff => "Tiện ích trình duyệt đang tắt ở phần trên";
    public override string BrowserIsOtherCopy => "Đã kết nối với một bản Veylo khác";
    public override string Connect => "Kết nối";
    public override string ConnectNamed(string browser) => $"Kết nối {browser}";
    public override string ConnectFailed => "Không đổi được kết nối. Thư mục của Veylo hoặc registry không cho phép.";
    public override string HostMissing => "Không có Veylo.BrowserHost.exe bên cạnh chương trình, nên không kết nối được trình duyệt.";
    public override string AddExtension => "Thêm tiện ích vào trình duyệt";
    public override string AddExtensionHint => "Với các trình duyệt dưới đây, tiện ích chưa có trên cửa hàng, nên bạn cần tự thêm.";
    public override string GetExtension => "Tải tiện ích";
    public override string GetExtensionFor(string browser) => $"Tải cho {browser}";
    public override IReadOnlyList<string> StoreSteps(string browser) =>
    [
        $"Bấm \"{GetExtensionFor(browser)}\". Nếu trang mở trong trình duyệt khác, hãy chép địa chỉ sang {browser}.",
        "Chọn nút cài (Get) trên trang đó.",
        "Mở một trang web bất kỳ. Trạng thái ở trên sẽ đổi thành Đã kết nối.",
    ];
    public override IReadOnlyList<string> ChromiumSteps(string pages) =>
    [
        "Tải veylo-extension-…-chrome.zip và giải nén vào một thư mục cố định.",
        $"Trong trình duyệt, mở {pages} và bật chế độ dành cho nhà phát triển (Developer mode).",
        "Bấm nút tải tiện ích đã giải nén (Load unpacked) và chọn thư mục đó.",
        "Mở một trang web bất kỳ. Trạng thái ở trên sẽ đổi thành Đã kết nối.",
    ];
    public override IReadOnlyList<string> FirefoxSteps =>
    [
        "Tải veylo-extension-…-firefox.zip.",
        "Trong Firefox, mở about:debugging và chọn Firefox này (This Firefox).",
        "Bấm nút tải tiện ích tạm thời (Load Temporary Add-on) và chọn tệp zip.",
        "Mở một trang web bất kỳ. Trạng thái ở trên sẽ đổi thành Đã kết nối.",
    ];
    public override string FirefoxForgets => "Firefox quên tiện ích khi đóng. Sau đó hãy nạp lại.";
    public override string BrowserPipeTaken => "Một chương trình khác, hoặc một bản Veylo khác, đang trả lời trình duyệt.";
}
