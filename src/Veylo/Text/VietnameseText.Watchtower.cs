using Veylo.Vault;

namespace Veylo.Text;

public sealed partial class VietnameseText
{
    public override string Watchtower => "Watchtower";
    public override string WatchtowerScore => "điểm";
    public override string NeedAttention(int problems, int logins) => $"{problems} trên {logins} thông tin đăng nhập cần chú ý.";
    public override string CheckForBreaches => "Kiểm tra lộ lọt";
    public override string CheckAgain => "Kiểm tra lại";
    public override string CheckingBreaches => "Đang kiểm tra…";
    public override string BreachesCheckedAt(string when) => $"Đã kiểm tra lúc {when}";
    public override string BreachPrivacy => "Chỉ gửi 5 ký tự đầu của mã băm SHA-1 của từng mật khẩu tới Have I Been Pwned. Mật khẩu không bao giờ rời khỏi máy này.";
    public override string BreachesUnavailable => "Không kiểm tra lộ lọt được với dữ liệu mẫu.";
    public override string BreachCheckFailed => "Không kết nối được tới Have I Been Pwned. Hãy thử lại sau.";

    public override string IssueTitle(WatchtowerIssue issue) => issue switch
    {
        WatchtowerIssue.Breached => "Đã lộ trong các vụ rò rỉ",
        WatchtowerIssue.Reused => "Mật khẩu dùng lại",
        WatchtowerIssue.Weak => "Mật khẩu yếu",
        WatchtowerIssue.Insecure => "Website không an toàn",
        WatchtowerIssue.TwoFactor => "Có thể bật đăng nhập hai bước",
        WatchtowerIssue.CardExpiring => "Thẻ sắp hết hạn",
        WatchtowerIssue.Duplicate => "Thông tin đăng nhập trùng lặp",
        WatchtowerIssue.OldPassword => "Mật khẩu nhiều năm chưa đổi",
        _ => "",
    };
    public override string IssueAdvice(WatchtowerIssue issue) => issue switch
    {
        WatchtowerIssue.Breached => "Các mật khẩu này có trong những vụ rò rỉ đã biết. Hãy đổi trên từng trang.",
        WatchtowerIssue.Reused => "Một lần lộ là lộ mọi trang dùng chung mật khẩu. Mỗi nhóm giữ lại một, còn lại đặt mật khẩu mới.",
        WatchtowerIssue.Weak => "Mật khẩu ngắn hoặc đơn giản rất dễ đoán. Hãy tạo mật khẩu dài hơn.",
        WatchtowerIssue.Insecure => "Các trang này được lưu với http://, nên mật khẩu đi mà không mã hoá.",
        WatchtowerIssue.TwoFactor => "Các trang này có mã dùng một lần. Bật đăng nhập hai bước ở đó rồi lưu mã vào đây.",
        WatchtowerIssue.CardExpiring => "Đã hết hạn hoặc sẽ hết hạn trong hai tháng tới. Nhập ngày của thẻ mới khi nhận được.",
        WatchtowerIssue.Duplicate => "Cùng tên người dùng trên cùng trang được lưu nhiều lần. Giữ mục đúng, chuyển phần còn lại vào Thùng rác.",
        WatchtowerIssue.OldPassword => "Ba năm trở lên chưa đổi. Mật khẩu mạnh và không dùng lại thì giữ được; tài khoản quan trọng nên đổi.",
        _ => "",
    };
    public override string PasswordFinding(WatchtowerIssue issue) => issue switch
    {
        WatchtowerIssue.Breached => "Mật khẩu có trong một vụ rò rỉ",
        WatchtowerIssue.Reused => "Mật khẩu còn dùng ở mục khác",
        WatchtowerIssue.Weak => "Mật khẩu yếu",
        WatchtowerIssue.Insecure => "Lưu cho trang http://, gửi đi không mã hoá",
        _ => "",
    };
    public override string ShowInWatchtower => "Xem trong Watchtower";

    public override string NoReusedLeft => "Không còn mật khẩu dùng lại. Hãy đặt mật khẩu mới trên từng trang bên dưới.";
    public override string FinishOnEachSite => "Hoàn tất trên từng trang";
    public override string FinishOnEachSiteHint => "Đã lưu mật khẩu mới ở đây. Hãy đổi cả trên trang đó rồi đánh dấu xong.";
    public override string SharingGroup(int count) => $"{count} thông tin đăng nhập dùng chung một mật khẩu";
    public override string PickTheOneToKeep => "Chọn mục được giữ";
    public override string ChangeTheOthers(int count) => $"Đổi {count} mục còn lại";
    public override string SelectLogins => "Chọn";
    public override string MoveSelectedToTrash(int count) => $"Chuyển {count} mục vào Thùng rác…";
    public override string KeepThisOne => "Giữ mục này";
    public override string Keeping => "Đang giữ";
    public override string ChangeToNewPassword => "Mật khẩu mới";
    public override string CopyUsername => "Sao chép tên người dùng";
    public override string ShowAllGroups(int count) => $"Hiện cả {count} nhóm";
    public override string ShowAllIssues => "Hiện tất cả";

    public override string HowToTurnOn => "Cách bật";
    public override string AddCode => "Thêm mã";
    public override string UpdateCard => "Cập nhật thẻ";
    public override string ChangeOnSite => "Đổi trên trang";
    public override string ChangePasswordHere => "Đổi mật khẩu";
    public override string ShowItem => "Xem mục";
    public override string SeenTimes(int count) => $"Đã thấy {count:N0} lần";
    public override string CardExpired(string date) => $"Đã hết hạn {date}";
    public override string CardExpires(string date) => $"Hết hạn {date}";
    public override string PasswordSet(string date) => $"đặt ngày {date}";
    public override string EditedOn(string date) => $"sửa ngày {date}";
    public override string ArchivedMark => "Đã lưu trữ";
    public override string LookingGood => "Mọi thứ ổn";
    public override string NoLocalIssues => "Không có mật khẩu yếu, dùng lại hay không an toàn. Hãy kiểm tra lộ lọt để chắc chắn.";
    public override string NoIssuesFound => "Không phát hiện vấn đề.";
    public override string RunChecksFirst => "Hãy chạy kiểm tra để tìm mật khẩu bị lộ.";
}
