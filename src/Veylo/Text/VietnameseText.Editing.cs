using Veylo.Services;
using Veylo.Vault;

namespace Veylo.Text;

public sealed partial class VietnameseText
{
    string Items(int count) => string.Create(Culture, $"{count:N0} mục");

    public override string NewItem => "Mục mới";
    public override string ItemTypeName(ItemKind kind) => kind switch
    {
        ItemKind.Login => "Thông tin đăng nhập",
        ItemKind.Card => "Thẻ",
        ItemKind.Identity => "Danh tính",
        ItemKind.Note => "Ghi chú bảo mật",
        ItemKind.SshKey => "Khoá SSH",
        ItemKind.BankAccount => "Tài khoản ngân hàng",
        ItemKind.DriversLicense => "Giấy phép lái xe",
        ItemKind.Passport => "Hộ chiếu",
        _ => "Mục",
    };
    public override string NewItemOfKind(ItemKind kind) => ItemTypeName(kind) + " mới";
    public override string EditItem => "Sửa mục";
    public override string CloneItem => "Nhân bản mục";
    public override string CloneName(string name) => $"{name} - Bản sao";
    public override string DefaultItemName => "Mục";

    public override string Edit => "Sửa";
    public override string Clone => "Nhân bản";
    public override string Save => "Lưu";
    public override string Create => "Tạo";
    public override string Remove => "Gỡ bỏ";
    public override string RemoveNamed(string name) => $"Gỡ {name}";
    public override string Rename => "Đổi tên";
    public override string Undo => "Hoàn tác";
    public override string Move => "Chuyển";
    public override string Restore => "Khôi phục";
    public override string Unarchive => "Bỏ lưu trữ";
    public override string ArchiveItem => "Lưu trữ";
    public override string MoveToTrash => "Chuyển vào thùng rác";
    public override string DeleteForever => "Xoá vĩnh viễn";
    public override string AddToFavorites => "Thêm vào yêu thích";
    public override string RemoveFromFavorites => "Bỏ khỏi yêu thích";
    public override string OpenWebsite => "Mở website";
    public override string ConnectSsh => "Kết nối bằng SSH";
    public override string NoSshClient => "Máy này không có chương trình SSH.";
    public override string SelectedCount(int count) => string.Create(Culture, $"Đã chọn {count:N0}");
    public override string ClearSelection => "Bỏ chọn";
    public override string Actions => "Thao tác";

    public override string Name => "Tên";
    public override string NamePlaceholder => "ví dụ: GitHub";
    public override string UsernamePlaceholder => "ban@example.com";
    public override string ChooseAccount => "Chọn tài khoản…";
    public override string Generate => "Tạo mật khẩu";
    public override string Strength => "Độ mạnh";
    public override string StrengthName(StrengthLevel level) => level switch
    {
        StrengthLevel.Weak => "Yếu",
        StrengthLevel.Fair => "Trung bình",
        StrengthLevel.Strong => "Mạnh",
        StrengthLevel.VeryStrong => "Rất mạnh",
        _ => "",
    };
    public override string TotpPlaceholder => "otpauth://… hoặc khoá base32";
    public override string InvalidTotp => "Đây không phải khoá mã một lần hợp lệ.";
    public override string Websites => "Website";
    public override string WebsiteNumber(int number) => string.Create(Culture, $"Website {number}");
    public override string AddWebsite => "Thêm website";
    public override string MoveUp => "Đưa lên";
    public override string MatchDetection => "Cách so khớp";
    public override string MatchName(UriMatch? match) => match switch
    {
        null => "Mặc định",
        UriMatch.Domain => "Tên miền gốc",
        UriMatch.Host => "Máy chủ",
        UriMatch.StartsWith => "Bắt đầu bằng",
        UriMatch.Exact => "Chính xác",
        UriMatch.RegularExpression => "Biểu thức chính quy",
        UriMatch.Never => "Không bao giờ",
        _ => "Mặc định",
    };
    public override string SiteOnly => "Chỉ giữ tên trang";
    public override string ShowHiddenValues => "Hiện giá trị đã ẩn";
    public override string Favorite => "Yêu thích";
    public override string Reprompt => "Hỏi lại master password";
    public override string RepromptHelp => "Trước khi hiện hoặc sao chép thông tin bí mật của mục này.";
    public override string OtherDetails => "Chi tiết khác";
    public override string PropertyName(string key) => key switch
    {
        "cardholderName" => Label(FieldLabel.Cardholder),
        "brand" => "Loại thẻ",
        "number" => Label(FieldLabel.CardNumber),
        "expMonth" => "Tháng hết hạn",
        "expYear" => "Năm hết hạn",
        "code" => Label(FieldLabel.SecurityCode),
        "title" => "Danh xưng",
        "email" => Label(FieldLabel.Email),
        "phone" => Label(FieldLabel.Phone),
        "company" => Label(FieldLabel.Company),
        "username" => Label(FieldLabel.Username),
        "address1" => "Địa chỉ dòng 1",
        "address2" => "Địa chỉ dòng 2",
        "address3" => "Địa chỉ dòng 3",
        "city" => "Thành phố",
        "state" => "Tỉnh hoặc bang",
        "postalCode" => "Mã bưu chính",
        "country" => "Quốc gia",
        "ssn" => Label(FieldLabel.NationalId),
        "privateKey" => Label(FieldLabel.PrivateKey),
        "publicKey" => Label(FieldLabel.PublicKey),
        "keyFingerprint" => Label(FieldLabel.Fingerprint),
        _ => DocumentField(key),
    };
    public override string GenerateSshKey => "Tạo khoá Ed25519";
    public override string ImportSshKey => "Nhập khoá SSH…";
    public override string ReplaceKey => "Thay khoá";
    public override string HiddenPrivateKey(string type) => $"Khoá riêng {type} · đã ẩn";
    public override string InvalidSshKey => "Hãy chọn khoá riêng dạng UTF-8, không mã hoá, nhỏ hơn 1 MB.";

    public override string CustomFields => "Trường tuỳ chỉnh";
    public override string AddField => "Thêm trường";
    public override string CustomFieldName => "Tên trường";
    public override string CustomFieldValue => "Giá trị";
    public override string CustomFieldType => "Kiểu trường";
    public override string CustomFieldTypeName(CustomFieldKind kind) => kind switch
    {
        CustomFieldKind.Hidden => "Ẩn",
        CustomFieldKind.Boolean => "Có / Không",
        CustomFieldKind.Linked => "Liên kết",
        _ => "Văn bản",
    };

    public override string AddFiles => "Thêm tệp…";
    public override string ReplaceFile => "Thay tệp…";
    public override string ReplacementSelected => "Đã chọn tệp thay thế";
    public override string AttachmentName => "Tên tệp";
    public override string ChangesAppliedOnSave => "Thay đổi được áp dụng khi bạn lưu.";
    public override string FilesUploadAfterSave => "Tệp được tải lên sau khi mục được lưu.";
    public override string FilesEncrypted => "Tệp được mã hoá trước khi tải lên. Mỗi tệp tối đa 500 MB.";
    public override string FileTooLarge(string name) => $"“{name}” lớn hơn 500 MB.";
    public override string CouldNotReadFile(string name) => $"Không đọc được “{name}”.";
    public override string SaveAs => "Lưu ra…";
    public override string SavedFile(string name) => $"Đã lưu “{name}”";
    public override string CouldNotSaveFile(string name) => $"Không lưu được “{name}”.";
    public override string CanOnlyBeSaved => "Veylo chỉ mở tài liệu và hình ảnh. Hãy lưu tệp này ra để dùng.";

    public override string NewFolder => "Thư mục mới";
    public override string NewFolderEllipsis => "Thư mục mới…";
    public override string FolderName => "Tên thư mục";
    public override string NestHint => "Dùng / để lồng thư mục, ví dụ Work/Servers.";
    public override string ParentFolder => "Nằm trong";
    public override string TopLevel => "Cấp ngoài cùng";
    public override string RenameFolder => "Đổi tên thư mục";
    public override string FolderNameWithoutSlash => "Tên mới không được chứa “/”.";
    public override string DeleteFolder => "Xoá thư mục";
    public override string DeleteFolderTitle(string name) => $"Xoá thư mục “{name}”?";
    public override string DeleteFolderMessage => "Các mục bên trong không bị xoá mà được chuyển ra khỏi thư mục.";
    public override string DeleteFolderLevelMessage =>
        "Chỉ xoá cấp này. Các thư mục con được đưa lên một cấp cùng các mục của chúng. Mục nằm ngay trong thư mục này không bị xoá mà được chuyển ra ngoài.";
    public override string NewFolderInside(string name) => $"Thư mục mới trong {name}";
    public override string MoveToFolder => "Chuyển vào thư mục";
    public override string FolderNotInAccount => "Tài khoản của mục không có thư mục đó.";

    public override string VaultDestination => "Kho";
    public override string MyVault => "Kho của tôi";
    public override string MovingIsOneWay => "Chỉ chuyển được một chiều: sau đó mục thuộc về tổ chức.";
    public override string ChooseCollection => "Chọn ít nhất một bộ sưu tập.";
    public override string NoWritableCollections => "Tổ chức này không có bộ sưu tập nào bạn được thêm vào.";
    public override string MoveToOrganization => "Chuyển vào tổ chức…";
    public override string MoveToOrganizationTitle => "Chuyển vào tổ chức";
    public override string ShareExplanation(int count) => count == 1
        ? "Chia sẻ mục này với thành viên của tổ chức."
        : "Chia sẻ các mục này với thành viên của tổ chức.";
    public override string Organization => "Tổ chức";
    public override string CollectionsCommand => "Bộ sưu tập…";
    public override string WhoCanSee(string organization) => $"Ai trong {organization} được xem mục này.";
    public override string LeaveOrganization => "Rời tổ chức";
    public override string LeaveTitle(string name) => $"Rời “{name}”?";
    public override string LeaveMessage =>
        "Các mục của tổ chức sẽ bị gỡ khỏi máy này. Muốn lấy lại, quản trị viên phải mời bạn lần nữa.";

    public override string DiscardTitle => "Bỏ các thay đổi?";
    public override string DiscardMessage => "Những gì bạn đã nhập chưa được lưu.";
    public override string DiscardChanges => "Bỏ thay đổi";
    public override string KeepEditing => "Tiếp tục sửa";
    public override string TrashTitle(int count) => $"Chuyển {Items(count)} vào thùng rác?";
    public override string TrashMessage => "Bạn có thể khôi phục từ thùng rác sau này.";
    public override string DeleteTitle(int count) => $"Xoá vĩnh viễn {Items(count)}?";
    public override string CantUndo => "Không thể hoàn tác.";

    public override string ItemCreated => "Đã tạo mục";
    public override string ItemSaved => "Đã lưu mục";
    public override string MovedItems(int count) => $"Đã chuyển {Items(count)}";
    public override string SharedItems(int count, string organization) => $"Đã chuyển {Items(count)} vào {organization}";
    public override string MovedToTrash(int count) => $"Đã chuyển {Items(count)} vào thùng rác";
    public override string RestoredItems(int count) => $"Đã khôi phục {Items(count)}";
    public override string DeletedItems(int count) => $"Đã xoá vĩnh viễn {Items(count)}";
    public override string ArchivedItems(int count) => $"Đã lưu trữ {Items(count)}";
    public override string UnarchivedItems(int count) => $"Đã bỏ lưu trữ {Items(count)}";
    public override string AddedToFavorites => "Đã thêm vào yêu thích";
    public override string RemovedFromFavorites => "Đã bỏ khỏi yêu thích";
    public override string FolderCreated => "Đã tạo thư mục";
    public override string FolderRenamed => "Đã đổi tên thư mục";
    public override string FolderDeleted => "Đã xoá thư mục";
    public override string CollectionsUpdated => "Đã cập nhật bộ sưu tập";
    public override string LeftOrganization(string name) => $"Đã rời “{name}”";

    public override string SomeNotChanged(int count, string error) => $"Không đổi được {Items(count)}: {error}";
    public override string AttachmentNotSaved(string error) => $"Đã lưu mục, nhưng chưa lưu được tệp đính kèm: {error}";
    public override string ArchiveNotSupported => "Máy chủ này chưa hỗ trợ lưu trữ.";
    public override string ChangesNeedConnection => "Đang ngoại tuyến — muốn thay đổi cần kết nối được với máy chủ.";
    public override string ChangedElsewhere =>
        "Mục này đã bị sửa ở nơi khác. Hãy tải lại kho rồi sửa lại.";
    public override string Reload => "Tải lại";
    public override string NotAllowedHere => "Bạn không thể thay đổi ở đây.";
    public override string Refused(CompatibilityError error) => error switch
    {
        CompatibilityError.UnsupportedType =>
            "Veylo chưa hỗ trợ kiểu mục này. Hãy dùng ứng dụng Bitwarden mới để thay đổi.",
        CompatibilityError.UnavailableFields =>
            "Veylo không đọc được đầy đủ các trường của mục này nên sẽ không thay đổi nó.",
        CompatibilityError.LegacyAttachment =>
            "Mục này có tệp đính kèm kiểu cũ; hãy chuyển nó bằng web vault.",
        CompatibilityError.ProtectedRestriction =>
            "Có một giới hạn Veylo không giữ được. Hãy thay đổi bằng web vault.",
    };

    public override string NewItemSiteOnly => "Với thông tin đăng nhập mới, chỉ lưu tên trang của website";
}
