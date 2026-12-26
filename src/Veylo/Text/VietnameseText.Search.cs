namespace Veylo.Text;

public sealed partial class VietnameseText
{
    public override string Filters => "Bộ lọc";
    public override string ClearFilters => "Xoá bộ lọc";
    public override string RemoveFilter(string name) => $"Bỏ bộ lọc {name}";
    public override string AddFilter(string name) => $"Thêm bộ lọc {name}";
    public override string AnyType => "Mọi loại";
    public override string HasOneTimeCode => "Có mã dùng một lần";
    public override string HasPasskeyFilter => "Có passkey";
    public override string WeakOrReused => "Mật khẩu yếu hoặc dùng lại";
    public override string AnyFolder => "Mọi thư mục";
}
