using Veylo.Sessions;
using Veylo.State;

namespace Veylo.Text;

public sealed partial class EnglishText
{
    string SecurityNoticeText(SecurityNotice notice) => notice.Outcome switch
    {
        null => notice.Action switch
            {
                SecurityAction.MasterPassword => $"Changing the master password of {notice.Email}…",
                SecurityAction.KeySettings => $"Changing the encryption key settings of {notice.Email}…",
                _ => $"Signing {notice.Email} out everywhere…",
            },
        SecurityOutcome.Done => notice.Action switch
            {
                SecurityAction.MasterPassword => $"The master password of {notice.Email} is changed. Unlock with the new one.",
                SecurityAction.KeySettings => $"The encryption key settings of {notice.Email} are changed. Unlock with your master password.",
                _ => $"{notice.Email} is signed out everywhere else.",
            },
        SecurityOutcome.SignInAgain => notice.Action switch
            {
                SecurityAction.MasterPassword => $"The master password of {notice.Email} is changed. Unlock with the new one.",
                SecurityAction.KeySettings => $"The encryption key settings of {notice.Email} are changed. Unlock with your master password.",
                _ => $"{notice.Email} is signed out everywhere else.",
            }
            + " This computer has to sign in again to keep syncing: log out and sign in.",
        SecurityOutcome.LoggedOut => notice.Action switch
            {
                SecurityAction.MasterPassword => $"The master password of {notice.Email} is changed. The account is logged out here: sign in with the new one.",
                SecurityAction.KeySettings => $"The encryption key settings of {notice.Email} are changed. The account is logged out here.",
                _ => $"{notice.Email} is signed out everywhere.",
            },
        SecurityOutcome.NotSaved => $"The server changed the password of {notice.Email}, but this computer could not save it. Log out and sign in with the new password.",
        SecurityOutcome.NoAnswer => $"No answer from the server: the change for {notice.Email} may or may not have happened. If your old password stops working, sign in with the new one.",
        SecurityOutcome.Refused refused => $"Nothing was changed for {notice.Email}. " + Error(refused.Error),
    };
}
