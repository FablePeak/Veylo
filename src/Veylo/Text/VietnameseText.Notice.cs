using Veylo.Sessions;
using Veylo.State;

namespace Veylo.Text;

public sealed partial class VietnameseText
{
    string SecurityNoticeText(SecurityNotice notice) => notice.Outcome switch
    {
        null => notice.Action switch
            {
                SecurityAction.MasterPassword => $"Đang đổi Master password của {notice.Email}…",
                SecurityAction.KeySettings => $"Đang đổi cài đặt khoá mã hoá của {notice.Email}…",
                _ => $"Đang đăng xuất {notice.Email} ở mọi nơi…",
            },
        SecurityOutcome.Done => notice.Action switch
            {
                SecurityAction.MasterPassword => $"Đã đổi Master password của {notice.Email}. Hãy mở khoá bằng mật khẩu mới.",
                SecurityAction.KeySettings => $"Đã đổi cài đặt khoá mã hoá của {notice.Email}. Hãy mở khoá bằng Master password.",
                _ => $"Đã đăng xuất {notice.Email} ở mọi nơi khác.",
            },
        SecurityOutcome.SignInAgain => notice.Action switch
            {
                SecurityAction.MasterPassword => $"Đã đổi Master password của {notice.Email}. Hãy mở khoá bằng mật khẩu mới.",
                SecurityAction.KeySettings => $"Đã đổi cài đặt khoá mã hoá của {notice.Email}. Hãy mở khoá bằng Master password.",
                _ => $"Đã đăng xuất {notice.Email} ở mọi nơi khác.",
            }
            + " Máy tính này phải đăng nhập lại để tiếp tục đồng bộ: hãy đăng xuất rồi đăng nhập.",
        SecurityOutcome.LoggedOut => notice.Action switch
            {
                SecurityAction.MasterPassword => $"Đã đổi Master password của {notice.Email}. Tài khoản đã đăng xuất ở máy này: hãy đăng nhập bằng mật khẩu mới.",
                SecurityAction.KeySettings => $"Đã đổi cài đặt khoá mã hoá của {notice.Email}. Tài khoản đã đăng xuất ở máy này.",
                _ => $"Đã đăng xuất {notice.Email} ở mọi nơi.",
            },
        SecurityOutcome.NotSaved => $"Máy chủ đã đổi mật khẩu của {notice.Email}, nhưng máy tính này không lưu được. Hãy đăng xuất rồi đăng nhập bằng mật khẩu mới.",
        SecurityOutcome.NoAnswer => $"Máy chủ không trả lời: thay đổi cho {notice.Email} có thể đã hoặc chưa thực hiện. Nếu mật khẩu cũ không dùng được nữa, hãy đăng nhập bằng mật khẩu mới.",
        SecurityOutcome.Refused refused => $"Chưa có gì thay đổi cho {notice.Email}. " + Error(refused.Error),
    };
}
