using Veylo.Vault;

namespace Veylo.Text;

public sealed partial class VietnameseText
{
    public override string ImportAndExport => "Nhập và xuất";
    public override string ImportTitle => "Nhập dữ liệu";
    public override string ExportTitle => "Xuất kho";
    public override string ImportSources =>
        "Từ Bitwarden, 1Password, LastPass, Proton Pass, Dashlane, Apple Passwords hoặc trình duyệt của bạn.";
    public override string ChooseImportFile => "Chọn tệp";
    public override string ImportFileKinds => "JSON, CSV hoặc .1pux của 1Password";
    public override string OrDropFile => "Bạn cũng có thể thả tệp vào đây.";
    public override string ImportFileType => "Tệp nhập";
    public override string FileIsProtected(string name) => $"“{name}” được bảo vệ bằng mật khẩu";
    public override string FilePassword => "Mật khẩu tệp";
    public override string ConfirmFilePassword => "Nhập lại mật khẩu tệp";
    public override string FilePasswordsDiffer => "Hai mật khẩu không khớp.";
    public override string ImportRefused(ImportError error) => error switch
    {
        ImportError.PasswordRequired => "Tệp này cần mật khẩu.",
        ImportError.WrongPassword => "Mật khẩu tệp không đúng.",
        ImportError.OtherAccount =>
            "Tệp này được mã hoá bằng khoá của tài khoản khác. Hãy nhập nó vào tài khoản đó, hoặc xuất lại với mật khẩu bảo vệ.",
        ImportError.Unsupported => "Veylo không nhập được định dạng của tệp này.",
        ImportError.Empty => "Tệp này không có gì để nhập.",
        ImportError.KeePass => "Chưa hỗ trợ tệp KeePass.",
        ImportError.TooLarge => "Tệp này quá lớn, không nhập được.",
        _ => "",
    };
    public override string CouldNotOpenFile => "Không mở được tệp đó.";
    public override string ImportInto => "Nhập vào";
    public override string ImportFormatName(ImportFormat format) => format switch
    {
        ImportFormat.BitwardenJson => "Bitwarden JSON",
        ImportFormat.BitwardenPasswordProtected => "Bitwarden JSON, có mật khẩu bảo vệ",
        ImportFormat.BitwardenAccountEncrypted => "Bitwarden JSON, mã hoá bằng khoá tài khoản",
        ImportFormat.BitwardenCsv => "Bitwarden CSV",
        ImportFormat.ChromeCsv => "CSV của Chrome, Edge, Brave hoặc Arc",
        ImportFormat.SafariCsv => "CSV của Safari hoặc Apple Passwords",
        ImportFormat.FirefoxCsv => "CSV của Firefox",
        ImportFormat.OnePassword1Pux => "1Password (.1pux)",
        ImportFormat.OnePasswordCsv => "CSV của 1Password",
        ImportFormat.LastPassCsv => "CSV của LastPass",
        ImportFormat.ProtonPassCsv => "CSV của Proton Pass",
        ImportFormat.DashlaneCsv => "CSV của Dashlane",
        _ => "",
    };
    public override string CountOfKind(ItemKind kind, int count) => $"{ItemTypeName(kind)}: {count}";
    public override string PasskeyCount(int count) => $"Passkey: {count}";
    public override string FolderCount(int count) => $"Thư mục: {count}";
    public override string CollectionCount(int count) => $"Bộ sưu tập: {count}";
    public override string SkipDuplicates(int count) => $"Bỏ qua {count} mục có vẻ bị trùng";
    public override string DuplicatesExplanation => "Cùng loại, tên, tên đăng nhập, trang web và mật khẩu với một mục bạn đã có, hoặc giống hệt một mục khác trong file.";
    public override string OtherPasswords(int count) => $"{count} mục đã có trong kho với mật khẩu khác. Chúng được nhập thành mục riêng để bạn giữ lại mục đúng.";
    public override string CannotImport(int count) => $"{count} mục không nhập được";
    public override string ImportProblemText(ImportProblem problem) => problem switch
    {
        ImportProblem.UnknownType unknown => $"Mục {unknown.Item}: loại mục không xác định",
        ImportProblem.UnsupportedRow row => $"Dòng {row.Row}: không nhập được loại “{row.Type}” từ CSV",
    };
    public override string EncryptedBeforeSending => "Được mã hoá trên máy này trước khi gửi đi.";
    public override string ImportCount(int count) => $"Nhập {count} mục";
    public override string Importing => "Đang mã hoá và nhập…";
    public override string ImportedCount(int count) => $"Đã nhập {count} mục";
    public override string ImportSavedNotSynced => "Đã nhập xong. Đồng bộ thất bại; đừng nhập lại tệp này.";
    public override string ImportStopped => "Việc nhập đã dừng. Hãy đồng bộ và kiểm tra kho trước khi nhập lại.";
    public override string DeliveryReport(int confirmed, int uncertain, int notSent) =>
        $"Đã xác nhận: {confirmed}. Chưa xác nhận: {uncertain}. Chưa gửi: {notSent}.";
    public override string ImportFailed(string reason) => $"Không nhập được: {reason}";
    public override string CouldNotSyncAfterImport => "Không đồng bộ được. Kho trên máy này không thay đổi.";

    public override string ExportVaultChoice => "Kho";
    public override string ExportFormatLabel => "Định dạng";
    public override string ExportFormatName(ExportFormat format) => format switch
    {
        ExportFormat.EncryptedJson => "Bitwarden có mật khẩu bảo vệ (nên dùng)",
        ExportFormat.Json => "Bitwarden JSON",
        ExportFormat.Csv => "Bitwarden CSV",
        _ => "",
    };
    public override string NotEncrypted => "Không mã hoá";
    public override string NotEncryptedWarning =>
        "Ai lấy được tệp này đều đọc được mọi mật khẩu trong đó. Đừng để nó trong thư mục dùng chung hay được đồng bộ, và xoá nó khi dùng xong. Để sao lưu, hãy chọn Bitwarden có mật khẩu bảo vệ.";
    public override string ProtectedExportHint =>
        "Đặt mật khẩu cho tệp. Mọi ứng dụng Bitwarden đều mở được bằng mật khẩu đó.";
    public override string ExportLeavesOut => "Tệp đính kèm và các mục trong thùng rác không được xuất.";
    public override string ExportUnsupportedItem =>
        "Kho này có loại mục không được hỗ trợ. Hãy xuất bằng ứng dụng Bitwarden mới hơn để giữ đủ dữ liệu.";
    public override string ExportCannotRead => "Không đọc được kho. Hãy đồng bộ rồi thử lại.";
    public override string Export => "Xuất";
    public override string Exported(int count, int skipped, int unreadable)
    {
        var text = $"Đã xuất {count} mục";
        if (skipped > 0) text += $" · CSV không chứa được {skipped} mục";
        if (unreadable > 0) text += $" · {unreadable} mục không đọc được";
        return text;
    }
}
