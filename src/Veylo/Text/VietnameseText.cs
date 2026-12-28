using System.Globalization;
using Veylo.Vault;

namespace Veylo.Text;

/// <summary>
/// Vietnamese. The terms are approved by the user: use the ones that are already here.
/// Master password, passkey, Send and Watchtower are not translated.
/// </summary>
public sealed partial class VietnameseText : AppText
{
    public override CultureInfo Culture { get; } = CultureInfo.GetCultureInfo("vi-VN");

    public override string Cancel => "Huỷ";
    public override string Done => "Xong";
    public override string Back => "Quay lại";
    public override string Continue => "Tiếp tục";
    public override string Close => "Đóng";
    public override string Working => "Đang xử lý";
    public override string Settings => "Cài đặt";
    public override string Lock => "Khoá";
    public override string LockAll => "Khoá tất cả";
    public override string LogOut => "Đăng xuất";
    public override string AddAccount => "Thêm tài khoản";
    public override string Reveal => "Hiện";
    public override string Hide => "Ẩn";
    public override string Copy => "Sao chép";
    public override string Open => "Mở";
    public override string RevealNamed(string name) => $"Hiện {name}";
    public override string HideNamed(string name) => $"Ẩn {name}";
    public override string CopyNamed(string name) => $"Sao chép {name}";
    public override string OpenNamed(string name) => $"Mở {name}";
    public override string Copied(string name) => $"Đã sao chép: {name}";

    public override string WelcomeBack => "Chào mừng trở lại";
    public override string SignInSubtitle => "Đăng nhập vào kho Bitwarden hoặc Vaultwarden của bạn.";
    public override string PasswordStaysHere => "Master password của bạn không bao giờ rời khỏi máy này.";
    public override string TwoStepTitle => "Đăng nhập hai bước";
    public override string TwoStepSubtitle => "Nhập mã 6 số từ ứng dụng xác thực.";
    public override string VerifyDeviceTitle => "Xác minh thiết bị này";
    public override string VerifyDeviceSubtitle(string email) => $"Bitwarden đã gửi mã xác minh tới {email}.";
    public override string SsoPasswordTitle => "Mở khoá kho của bạn";
    public override string SsoPasswordSubtitle(string email) =>
        $"Đã đăng nhập bằng {email}. Master password sẽ giải mã kho trên máy tính này.";
    public override string Server => "Máy chủ";
    public override string SelfHosted => "Tự triển khai";
    public override string ServerUrl => "Địa chỉ máy chủ";
    public override string EnterServerAddress => "Nhập địa chỉ máy chủ";
    public override string CheckingServer => "Đang kiểm tra máy chủ…";
    public override string Reachable(string server) => $"{server} · kết nối được";
    public override string CantReachServer => "Không kết nối được máy chủ này";
    public override string CustomEnvironment => "Môi trường tuỳ chỉnh";
    public override string CustomEnvironmentHelp =>
        "Chỉ cần khi các dịch vụ nằm ở địa chỉ khác nhau. Để trống ô nào thì dùng địa chỉ máy chủ.";
    public override string WebVaultUrl => "Kho trên web";
    public override string IdentityUrl => "Định danh";
    public override string IconsUrl => "Biểu tượng";
    public override string NotificationsUrl => "Thông báo";
    public override string ClearAll => "Xoá tất cả";
    public override string InvalidUrl(string url) => $"“{url}” không phải địa chỉ hợp lệ.";
    public override string PlainHttpNotAllowed =>
        "Máy chủ trên Internet phải dùng https://. Chỉ trong mạng nội bộ mới được dùng http://.";
    public override string EnterValidServer => "Nhập địa chỉ máy chủ hợp lệ.";
    public override string EnterEmailFirst => "Hãy nhập email trước.";
    public override string EnterMasterPassword => "Hãy nhập Master password.";
    public override string EnterCode => "Hãy nhập mã xác minh.";
    public override string EnterPin => "Hãy nhập mã PIN.";
    public override string Email => "Email";
    public override string MasterPassword => "Master password";
    public override string ForgotPassword => "Quên mật khẩu?";
    public override string HintTitle => "Gợi ý Master password";
    public override string HintExplanation =>
        "Không ai khôi phục được Master password, kể cả máy chủ. Nếu bạn đã đặt gợi ý, chúng tôi có thể gửi qua email.";
    public override string SendHint => "Gửi gợi ý";
    public override string HintSent => "Nếu tài khoản này có gợi ý, email đang được gửi tới bạn.";
    public override string LogIn => "Đăng nhập";
    public override string Verify => "Xác minh";
    public override string VerificationCode => "Mã xác minh";
    public override string ResendCode => "Gửi lại mã";
    public override string Or => "hoặc";
    public override string LogInWithSso => "Đăng nhập một lần (SSO)";
    public override string SsoIdentifier => "Mã định danh SSO";
    public override string SsoIdentifierHelp =>
        "Mã định danh SSO của tổ chức bạn. Với Vaultwarden, nhập gì cũng được.";
    public override string SsoLinkNotice =>
        "Trong lúc bạn đăng nhập, Veylo tạm nhận các liên kết bitwarden:// rồi trả lại như cũ.";
    public override string SsoWaiting => "Hãy đăng nhập tiếp trong trình duyệt.";
    public override string LogInWithDevice => "Đăng nhập bằng thiết bị khác";
    public override string ApproveOnDevice => "Phê duyệt trên một thiết bị bạn đã đăng nhập";
    public override string CheckPhrase => "Hãy chắc rằng thiết bị đó hiện đúng cụm từ này:";
    public override string SignInNotApproved => "Yêu cầu đăng nhập chưa được phê duyệt.";
    public override string DeviceNotKnown =>
        "Chưa gửi được yêu cầu: tài khoản này chưa từng đăng nhập trên máy này. Hãy kiểm tra email và máy chủ, rồi đăng nhập bằng Master password một lần trước.";

    public override string LockedTitle => "Veylo đang khoá";
    public override string Account => "Tài khoản";
    public override string Unlock => "Mở khoá";
    public override string WrongMasterPassword => "Sai Master password.";
    public override string LogOutQuestion(string email) => $"Đăng xuất {email}?";
    public override string LogOutExplanation => "Kho đã lưu và phiên đăng nhập trên máy tính này sẽ bị xoá.";

    public override string WrongEmailOrPassword => "Sai email hoặc Master password.";

    public override string WrongCode => "Sai mã xác minh. Hãy kiểm tra rồi thử lại.";
    public override string CheckEmailPasswordAndRegion =>
        "Kiểm tra lại email, Master password và máy chủ. Với Bitwarden, hãy chọn đúng khu vực của kho trên web (bitwarden.com hoặc bitwarden.eu).";
    public override string CaptchaRequired =>
        "Bitwarden yêu cầu captcha. Hãy đăng nhập một lần tại vault.bitwarden.com từ mạng này rồi thử lại.";
    public override string ServerError(int status) => $"Máy chủ báo lỗi ({status}).";
    public override string ServerErrorWithMessage(int status, string message) =>
        $"Máy chủ báo lỗi ({status}): {message}";
    public override string CouldNotReachServer => "Không kết nối được máy chủ.";
    public override string InvalidServerAddress => "Địa chỉ máy chủ không hợp lệ. Hãy kiểm tra rồi thử lại.";
    public override string InsecureServerAddress => PlainHttpNotAllowed;
    public override string TwoStepRequired => "Tài khoản này cần mã đăng nhập hai bước.";
    public override string NewDeviceRequired =>
        "Máy chủ đã gửi mã qua email để xác minh thiết bị này. Nhập mã để tiếp tục.";
    public override string EncryptionKeysNotVerified =>
        "Veylo không xác minh được khoá mã hoá của tài khoản. Hãy đăng nhập lại hoặc dùng kho Bitwarden trên web.";
    public override string NewerEncryption =>
        "Tài khoản này dùng kiểu mã hoá mới hơn. Hãy cập nhật Veylo hoặc dùng kho Bitwarden trên web.";
    public override string UnsupportedKdf(int kdf) =>
        $"Máy chủ dùng cách dẫn xuất khoá mà Veylo chưa hỗ trợ ({kdf}).";
    public override string MissingUserKey => "Máy chủ không gửi khoá mã hoá của tài khoản.";
    public override string UnexpectedResponse(int status) => $"Máy chủ trả lời không đúng dự kiến ({status}).";
    public override string SsoRejected(string? reason) =>
        string.IsNullOrWhiteSpace(reason) ? "Đăng nhập SSO bị từ chối." : $"Đăng nhập SSO bị từ chối: {reason}";
    public override string SsoStateMismatch => "Phản hồi SSO không khớp với yêu cầu. Hãy thử lại.";
    public override string NoMasterPassword => "Tài khoản này không có Master password, mà Veylo cần có.";
    public override string CouldNotDecrypt => "Không giải mã được dữ liệu từ máy chủ.";
    public override string UnsafeKeySettings =>
        "Máy chủ gửi thiết lập dẫn xuất khoá không an toàn. Đã dừng đăng nhập.";
    public override string SomethingWentWrong => "Đã xảy ra lỗi.";

    public override string SearchVault => "Tìm trong kho";
    public override string AllVaults => "Tất cả kho";
    public override string AllItems => "Tất cả mục";
    public override string Favorites => "Yêu thích";
    public override string Logins => "Thông tin đăng nhập";
    public override string Cards => "Thẻ";
    public override string Identities => "Danh tính";
    public override string SecureNotes => "Ghi chú bảo mật";
    public override string SshKeys => "Khoá SSH";
    public override string BankAccounts => "Tài khoản ngân hàng";
    public override string DriversLicenses => "Giấy phép lái xe";
    public override string Passports => "Hộ chiếu";
    public override string Folders => "Thư mục";
    public override string NoFolder => "Không có thư mục";
    public override string Collections => "Bộ sưu tập";
    public override string Archive => "Lưu trữ";
    public override string Trash => "Thùng rác";
    public override string Sidebar => "Bộ lọc";
    public override string ItemList => "Danh sách mục";
    public override string ColumnName => "Tên";
    public override string ColumnUserName => "Tên người dùng";
    public override string ColumnWebsite => "Website";
    public override string ColumnFolder => "Thư mục";
    public override string ColumnChanged => "Ngày sửa";
    public override string ItemCount(int shown, int total) => string.Create(Culture, $"{shown:N0} trong {total:N0} mục");
    public override string HiddenItems(int count) => string.Create(Culture, $"{count:N0} mục không hiển thị được");
    public override string SyncNow => "Đồng bộ ngay";
    public override string Syncing => "Đang đồng bộ…";
    public override string Offline => "Ngoại tuyến — đang hiện bản đã lưu";
    public override string SessionExpired => "Phiên đăng nhập đã hết hạn. Hãy đăng xuất rồi đăng nhập lại.";
    public override string SyncFailed => "Không đồng bộ được";
    public override string LastSynced(string when) => $"Đồng bộ lúc {when}";

    public override string NothingSelected => "Chọn một mục";
    public override string NothingSelectedHint => "Chi tiết hiện ở đây. Bấm vào một giá trị để sao chép.";
    public override string ItemDetails => "Chi tiết mục";
    public override string Notes => "Ghi chú";
    public override string Attachments => "Tệp đính kèm";
    public override string Passkey => "Passkey";
    public override string OneTimeCode => "Mã dùng một lần";
    public override string SecondsLeft(int seconds) => $"Còn {seconds} giây";
    public override string Updated(string when) => $"Cập nhật {when}";
    public override string Created(string when) => $"Tạo {when}";
    public override string Deleted(string when) => $"Xoá {when}";
    public override string Archived(string when) => $"Lưu trữ {when}";
    public override string Yes => "Có";
    public override string No => "Không";

    public override string General => "Chung";
    public override string Appearance => "Hiển thị";
    public override string WebsitesAndLogins => "Website và thông tin đăng nhập";
    public override string StartAndBackground => "Khởi động và chạy nền";
    public override string Locking => "Khoá";
    public override string CopiesAndCapture => "Sao chép và chụp màn hình";
    public override string SameAsSecurity(string time) => $"Theo mục Bảo mật: {time}";
    public override string Language => "Ngôn ngữ";
    public override string SystemLanguage => "Theo hệ thống";
    public override string ShowWebsiteIcons => "Hiện biểu tượng website";
    public override string WebsiteIconsHelp =>
        "Biểu tượng lấy từ máy chủ của tài khoản, nên máy chủ biết trong kho có những website nào.";

    public override string Label(FieldLabel label) => label switch
    {
        FieldLabel.Name => "Tên",
        FieldLabel.CardNumber => "Số thẻ",
        FieldLabel.Cardholder => "Chủ thẻ",
        FieldLabel.Expires => "Hết hạn",
        FieldLabel.SecurityCode => "Mã bảo mật",
        FieldLabel.Email => "Email",
        FieldLabel.Phone => "Điện thoại",
        FieldLabel.Company => "Công ty",
        FieldLabel.Username => "Tên người dùng",
        FieldLabel.Address => "Địa chỉ",
        FieldLabel.NationalId => "Số định danh cá nhân",
        FieldLabel.PassportNumber => "Số hộ chiếu",
        FieldLabel.LicenseNumber => "Số giấy phép",
        FieldLabel.PublicKey => "Khoá công khai",
        FieldLabel.Fingerprint => "Dấu vân tay khoá",
        FieldLabel.PrivateKey => "Khoá riêng tư",
        FieldLabel.Password => "Mật khẩu",
        FieldLabel.AuthenticatorKey => "Khoá xác thực",
        FieldLabel.Website => "Website",
        FieldLabel.Notes => "Ghi chú",
        FieldLabel.CustomField => "Trường tuỳ chỉnh",
        _ => throw new ArgumentOutOfRangeException(nameof(label)),
    };

    public override string DocumentField(string key) => key switch
    {
        "bankName" => "Tên ngân hàng",
        "nameOnAccount" => "Tên chủ tài khoản",
        "accountType" => "Loại tài khoản",
        "accountNumber" => "Số tài khoản",
        "routingNumber" => "Mã định tuyến (routing)",
        "branchNumber" => "Mã chi nhánh",
        "pin" => "Mã PIN",
        "swiftCode" => "Mã SWIFT",
        "iban" => "Số IBAN",
        "bankContactPhone" => "Điện thoại ngân hàng",
        "firstName" => "Tên",
        "middleName" => "Tên đệm",
        "lastName" => "Họ",
        "dateOfBirth" => "Ngày sinh",
        "licenseNumber" => "Số giấy phép",
        "issuingCountry" => "Quốc gia cấp",
        "issuingState" => "Bang/tỉnh cấp",
        "issueDate" => "Ngày cấp",
        "issuingAuthority" => "Cơ quan cấp",
        "expirationDate" => "Ngày hết hạn",
        "licenseClass" => "Hạng giấy phép",
        "surname" => "Họ",
        "givenName" => "Tên",
        "sex" => "Giới tính",
        "birthPlace" => "Nơi sinh",
        "nationality" => "Quốc tịch",
        "passportNumber" => "Số hộ chiếu",
        "passportType" => "Loại hộ chiếu",
        "nationalIdentificationNumber" => "Số định danh cá nhân",
        _ => key,
    };
}
