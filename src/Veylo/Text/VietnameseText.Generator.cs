using Veylo.Crypto;
using Veylo.Vault;

namespace Veylo.Text;

public sealed partial class VietnameseText
{
    public override string Generator => "Trình tạo";
    public override string GeneratorModeName(GeneratorMode mode) => mode switch
    {
        GeneratorMode.Password => "Mật khẩu",
        GeneratorMode.Passphrase => "Cụm mật khẩu",
        GeneratorMode.Username => "Tên người dùng",
        GeneratorMode.Pin => "Mã PIN",
        GeneratorMode.SshKey => "Khoá SSH",
        _ => "",
    };
    public override string GeneratorType => "Loại giá trị";
    public override string GeneratedValue => "Giá trị đã tạo";
    public override string Regenerate => "Tạo lại";
    public override string PinStats(int digits) => $"{digits} chữ số · Hợp với nơi khoá lại sau vài lần nhập sai";
    public override string CharacterCount(int count) => $"{count} ký tự";
    public override string WordCount(int count) => $"{count} từ";
    public override string CrackTime(double seconds) => seconds switch
    {
        < 1 => "bẻ được ngay",
        < 3600 => "vài phút để bẻ",
        < 86400 => "vài giờ để bẻ",
        < 86400d * 365 => "vài ngày để bẻ",
        < 86400d * 365 * 1000 => "nhiều năm để bẻ",
        _ => "nhiều thế kỷ để bẻ",
    };
    public override string EnterEmail => "Nhập địa chỉ email của bạn bên dưới.";
    public override string EnterDomain => "Nhập tên miền catch-all của bạn bên dưới.";

    public override string Length => "Độ dài";
    public override string LengthHint => "Giá trị từ 5 đến 128.";
    public override string IncludeCharacters => "Bao gồm";
    public override string MinNumbers => "Số chữ số tối thiểu";
    public override string MinSpecial => "Số ký tự đặc biệt tối thiểu";
    public override string AvoidAmbiguous => "Tránh ký tự dễ nhầm";
    public override string NumberOfWords => "Số từ";
    public override string WordsHint => "Giá trị từ 3 đến 20. Dùng từ 6 từ trở lên để có cụm mật khẩu mạnh.";
    public override string WordSeparator => "Dấu ngăn giữa các từ";
    public override string Capitalize => "Viết hoa chữ đầu";
    public override string IncludeNumber => "Thêm một chữ số";
    public override string UsernameType => "Kiểu";
    public override string UsernameKindName(UsernameKind kind) => kind switch
    {
        UsernameKind.RandomWord => "Từ ngẫu nhiên",
        UsernameKind.PlusAddressed => "Email có dấu cộng",
        UsernameKind.CatchAll => "Email catch-all",
        _ => "",
    };
    public override string Domain => "Tên miền";
    public override string PlusHint => "Thêm một nhãn ngẫu nhiên, ví dụ ban+k3x9q2ma@example.com, để biết ai đã chia sẻ địa chỉ của bạn.";
    public override string CatchAllHint => "Địa chỉ ngẫu nhiên tại tên miền nhận thư cho mọi hộp thư.";
    public override string PinLengthHint => "Giá trị từ 4 đến 16. Phần lớn thẻ và điện thoại dùng 4 đến 6 chữ số.";
    public override string AvoidPatterns => "Tránh dãy dễ đoán";
    public override string PatternsHint => "Bỏ các dãy người ta thử đầu tiên, như 123, 987 hoặc 777.";

    public override string KeyType => "Loại khoá";
    public override string Ed25519Hint => "Ngắn, nhanh và được GitHub, GitLab và máy chủ OpenSSH chấp nhận.";
    public override string KeyComment => "Chú thích";
    public override string KeyCommentHint => "Được thêm vào cuối khoá công khai để phân biệt các khoá. Đổi chú thích vẫn giữ nguyên khoá.";
    public override string PrivateKeyForgotten => "Khoá riêng tư được giữ ẩn. Nó sẽ bị quên khi bạn rời trang này, trừ khi bạn lưu vào kho.";
    public override string NewKey => "Khoá mới";
    public override string CopyPrivateKey => "Sao chép khoá riêng tư";
    public override string CopyPublicKey => "Sao chép khoá công khai";
    public override string SaveAsSshKey => "Lưu thành khoá SSH…";
    public override string DefaultKeyName => "Khoá SSH";
    public override string UseGenerated(GeneratorMode mode) => mode == GeneratorMode.Pin ? "Dùng mã PIN này" : $"Dùng {GeneratorModeName(mode).ToLower(Culture)} này";

    public override string History => "Lịch sử";
    public override string ClearHistory => "Xoá lịch sử";
    public override string ClearHistoryTitle => "Xoá lịch sử trình tạo?";
    public override string ClearHistoryMessage => "Các giá trị ở đây sẽ bị quên. Các mục đã lưu không bị ảnh hưởng.";
    public override string HistoryEmptyTitle => "Chưa có gì";
    public override string HistoryEmptyHint => "Giá trị bạn sao chép hoặc dùng hiện ở đây cho đến khi kho bị khoá.";
    public override string CopyHistoryValue(string time) => $"Sao chép giá trị tạo lúc {time}";
}
