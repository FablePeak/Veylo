using Veylo.Vault;

namespace Veylo.Text;

public sealed partial class VietnameseText
{
    public override string CodeImportTitle => "Nhập từ Google Authenticator";
    public override string CodeImportSteps =>
        "Trên điện thoại, mở Google Authenticator, chọn Chuyển tài khoản rồi Xuất tài khoản. Ứng dụng sẽ hiện một hoặc nhiều mã QR.";
    public override string CodeImportPictures =>
        "Đưa ảnh của từng mã QR vào máy này rồi quét tại đây. Mỗi ảnh chứa khoá tạo mã của bạn: đừng gửi qua tin nhắn.";
    public override string FromImageFiles => "Từ các tệp ảnh";
    public override string ExportCodesRead(int read, int expected) => $"Đã đọc {read}/{expected} mã QR";
    public override string ExportCodesMissing => "Hãy quét các mã QR còn lại của bản xuất này, hoặc tiếp tục với những tài khoản đã đọc.";
    public override string DamagedExportCode => "Mã xuất này bị hỏng. Hãy chụp lại ảnh.";
    public override string ExportCodeReadAlready => "Mã QR này đã được đọc. Hãy hiện mã tiếp theo.";
    public override string NotAnExportCode =>
        "Mã QR này không phải bản xuất của Google Authenticator. Để thêm mã riêng của một trang web, hãy sửa mục đăng nhập của trang đó.";
    public override string CodeImportChoose => "Chọn nơi lưu từng mã. Mục đăng nhập đã có mã sẽ không bị thay đổi.";
    public override string CodeGoesTo(string name) => $"Nơi lưu mã của {name}";
    public override string AsNewLogin => "Mục đăng nhập mới";
    public override string DoNotImport => "Không nhập";
    public override string CodesAlreadyHeld(int count) => $"{count} tài khoản đã có sẵn trong kho.";
    public override string NoCodesToImport => "Không có gì mới để nhập.";
    public override string UnsupportedCode(UnsupportedAccount account) => account.CounterBased
        ? $"{account.Title}: không hỗ trợ mã theo bộ đếm"
        : $"{account.Title}: không hỗ trợ loại mã này";
    public override string CodeTargetsChanged => "Một mục đăng nhập bạn chọn vừa thay đổi. Hãy xem lại danh sách rồi nhập lại.";
    public override string ImportCodes(int count) => $"Nhập {count} tài khoản";
    public override string ImportedCodes(int attached, int created) =>
        $"Thêm vào mục đã có: {attached}. Mục đăng nhập mới: {created}.";
    public override string DeleteCodePictures =>
        "Hãy đăng nhập thử một lần bằng mã của Veylo trước khi xoá tài khoản khỏi Google Authenticator. Sau đó xoá các ảnh mã QR.";
}
