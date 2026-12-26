using Veylo.Sessions;
using Veylo.Vault;

namespace Veylo.ViewModels;

public sealed partial class AccountViewModel
{
    public static readonly IReadOnlyList<int> WaitChoices = [1, 2, 3, 7, 14, 30, 90];

    /// <summary>The people this account trusts; null until read.</summary>
    public IReadOnlyList<EmergencyContact>? Trusted { get; private set; }

    /// <summary>The accounts that trust this one.</summary>
    public IReadOnlyList<EmergencyContact>? Grantors { get; private set; }

    public static string NameOf(EmergencyContact contact) =>
        contact.Name is { Length: > 0 } name ? $"{name} ({contact.Email})" : contact.Email;

    async Task LoadEmergencyAsync()
    {
        Problem = "";
        Trusted = await ReadAsync(() => Session.EmergencyContactsAsync(granted: false));
        Grantors = await ReadAsync(() => Session.EmergencyContactsAsync(granted: true));
        Touch();
    }

    async Task EmergencyThenReloadAsync(Func<Task> work)
    {
        var dialog = Dialog;
        if (!await RunAsync(work) || Dialog != dialog) return;
        Close();
        await LoadEmergencyAsync();
    }

    public Task AddContactAsync(string email, bool takeover, int waitDays) =>
        EmergencyThenReloadAsync(() => Session.InviteEmergencyContactAsync(email.Trim(), takeover, waitDays));

    public async Task AcceptInviteAsync(string link)
    {
        if (AccountSession.InviteLink(link) is not var (id, token))
        {
            Error = T.InviteLinkInvalid;
            Touch();
            return;
        }

        await EmergencyThenReloadAsync(() => Session.AcceptEmergencyInviteAsync(id, token));
    }

    public async Task ResendAsync(EmergencyContact contact)
    {
        Problem = "";
        if (await RunAsync(() => Session.EmergencyAccessAsync("reinvite", contact))) Done = T.InvitationSent;
        else Problem = Error;
        Touch();
    }

    /// <summary>Fetches the contact's key and shows its phrase before anything is trusted.</summary>
    public async Task ReviewContactAsync(EmergencyContact contact)
    {
        Problem = "";
        AccountDialog? next = null;
        if (await RunAsync(async () =>
            {
                if (await Session.ContactKeyAsync(contact) is var (key, phrase))
                {
                    next = new AccountDialog.ConfirmContact(contact, key, phrase);
                }
            }) && !IsGone)
        {
            if (next is not null) Open(next);
            else Problem = T.CouldNotGetKey;
        }
        else
        {
            Problem = Error;
        }

        Touch();
    }

    public Task ConfirmContactAsync() => Dialog is AccountDialog.ConfirmContact confirm
        ? EmergencyThenReloadAsync(() => Session.ConfirmEmergencyContactAsync(confirm.Contact, confirm.Key))
        : Task.CompletedTask;

    /// <summary>Asks before an action on a contact. Each names who it happens to.</summary>
    public void Ask(string action, EmergencyContact contact)
    {
        var name = NameOf(contact);
        var (title, message, button) = action switch
        {
            "delete" => (T.RemoveContact, T.RemoveContactMessage(name), T.Remove),
            "approve" => (T.ApproveAccess, T.ApproveAccessMessage(name, contact.Takeover), T.Approve),
            "reject" => (T.RejectAccess, T.RejectAccessMessage(name), T.Reject),
            "revoke" => (T.RevokeAccess, T.RevokeAccessMessage(name), T.Revoke),
            _ => (T.RequestAccess, T.RequestAccessMessage(name, contact.WaitDays), T.RequestAccess),
        };
        Open(new AccountDialog.Confirm(title, message, button, async () =>
        {
            // The server takes an approval back the same way it refuses a request.
            await Session.EmergencyAccessAsync(action == "revoke" ? "reject" : action, contact);
            await LoadEmergencyAsync();
        }) { Deletes = action == "delete" });
    }

    public async Task ViewVaultAsync(EmergencyContact contact)
    {
        Problem = "";
        IReadOnlyList<VaultItem>? items = null;
        if (await RunAsync(async () => items = await Session.EmergencyViewAsync(contact)) && !IsGone && items is not null)
        {
            Open(new AccountDialog.TheirVault(
                contact, [.. items.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase)]));
        }
        else
        {
            Problem = Error;
        }

        Touch();
    }

    public bool NeedsPassword(VaultItem item) => _app.NeedsConfirmation(item);

    /// <summary>For an item that asks for the master password: that of this account.</summary>
    public Task<bool> ConfirmItemAsync(VaultItem item, string password) => _app.ConfirmAsync(item, password);

    public Task TakeOverAsync(string password) => Dialog is AccountDialog.TakeOver takeOver
        ? EmergencyThenReloadAsync(async () =>
        {
            await Session.TakeOverAsync(takeOver.Contact, password);
            Done = T.PasswordSetFor(takeOver.Contact.Email);
        })
        : Task.CompletedTask;
}
