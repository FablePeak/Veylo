using System.Security.Cryptography;
using Veylo.Crypto;
using Veylo.Vault;

namespace Veylo.Sessions;

/// <summary>How a password change, a change of key settings or a sign-out everywhere ended.</summary>
public closed record SecurityOutcome
{
    private SecurityOutcome()
    {
    }

    public sealed record Done : SecurityOutcome;

    /// <summary>The server did it, but this computer has to sign in again, for example with a two-step code.</summary>
    public sealed record SignInAgain : SecurityOutcome;

    /// <summary>The server did it, and the account was logged out here meanwhile: nothing of it was saved again.</summary>
    public sealed record LoggedOut : SecurityOutcome;

    /// <summary>The server changed the password, but this computer could not save it.</summary>
    public sealed record NotSaved : SecurityOutcome;

    /// <summary>No usable answer: the server may or may not have done it.</summary>
    public sealed record NoAnswer : SecurityOutcome;

    public sealed record Refused(ApiError Error) : SecurityOutcome;
}

/// <summary>Account security, sign-in requests, emergency access, equivalent domains and event logs.</summary>
public sealed partial class AccountSession
{
    public string? UserId => _profile?.Id;

    /// <summary>Five words to compare out loud: this account's fingerprint phrase. Empty before the first sync.</summary>
    public IReadOnlyList<string> Fingerprint()
    {
        if (_profile is not { } profile)
        {
            return [];
        }

        using var key = Keyring.PrivateKey(profile, _userKey);
        return key is null ? [] : Crypto.Fingerprint.Phrase(key.PublicKeySpki(), profile.Id);
    }

    /// <summary>The server's login hash for this password, once it is known to open the account.</summary>
    /// <exception cref="SessionException">The password is wrong.</exception>
    public async Task<string> PasswordHashAsync(string password)
    {
        var account = Account;
        return await Task.Run(() => Hash(account, password));
    }

    private static string Hash(SavedAccount account, string password)
    {
        var masterKey = Kdf.MasterKey(password, account.Email, account.Kdf, account.PasswordSalt);
        try
        {
            using var stretched = SymmetricKeyPair.Stretched(masterKey);
            CryptographicOperations.ZeroMemory(EncString.Parse(account.ProtectedUserKey).Decrypt(stretched));
            return Kdf.MasterPasswordHash(masterKey, password);
        }
        catch (CryptoException)
        {
            throw new SessionException(SessionError.WrongPassword);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(masterKey);
        }
    }

    /// <summary>
    /// A call of the server. An access token that ran out is renewed once, so that it is not reported as a failure.
    /// </summary>
    private async Task<T> AuthorizedAsync<T>(VaultClient client, Func<VaultClient, Task<T>> call)
    {
        try
        {
            return await call(client);
        }
        catch (ApiException error) when (error.Error is ApiError.Http { Status: 401 })
        {
            var token = await client.RefreshAccessTokenAsync();
            try
            {
                await _services.Store.SetRefreshTokenAsync(token, Id, _userKey);
            }
            catch (Exception)
            {
                // The Credential Manager refused. The client has the token, so the call can go on; at worst the next
                // unlock has to sign in again.
            }

            return await call(client);
        }
    }

    private Task<T> ServerAsync<T>(Func<VaultClient, Task<T>> call) => AuthorizedAsync(Client(), call);

    private Task ServerAsync(Func<VaultClient, Task> call) => ServerAsync(async client =>
    {
        await call(client);
        return true;
    });

    public Task<IReadOnlyList<DeviceInfo>> DevicesAsync() => ServerAsync(client => client.DevicesAsync());

    public Task<ServerConfig> ServerConfigAsync() => Client().ConfigAsync();

    // Changing the master password, the key settings, and signing out everywhere. Each is prepared while the account
    // is open and run after it is locked: nothing of the vault stays on screen while the server is asked.

    /// <param name="next">The new password; the current one again to change only the key settings.</param>
    /// <returns>Sends the change and brings this computer up to date. The session may be closed by then.</returns>
    /// <exception cref="SessionException">The current password is wrong, or the account is offline.</exception>
    public async Task<Func<Task<SecurityOutcome>>> PreparePasswordChangeAsync(
        string current, string next, KdfConfig kdf, string? hint)
    {
        var client = Client();
        var account = Account;
        // A copy: locking clears the session's own.
        var combined = _userKey.Combined();
        string currentHash;
        MasterPasswordChange change;
        try
        {
            (currentHash, change) = await Task.Run(() =>
            {
                var hash = Hash(account, current);
                using var key = SymmetricKeyPair.FromCombined(combined);
                return (hash, MasterPasswordChange.Create(account.Email, next, kdf, key, account.PasswordSalt));
            });
        }
        finally
        {
            CryptographicOperations.ZeroMemory(combined);
        }

        var onlyKdf = next == current;
        return async () =>
        {
            try
            {
                await AuthorizedAsync(client, async server =>
                {
                    await (onlyKdf
                        ? server.ChangeKdfAsync(currentHash, change)
                        : server.ChangeMasterPasswordAsync(currentHash, change, hint));
                    return true;
                });
            }
            catch (ApiException error)
            {
                return Failed(error.Error);
            }

            // The server has the new password. The saved vault is not touched: its key stays the same.
            try
            {
                var saved = _services.Store.Load(account.Id) ?? account;
                if (!_services.Store.SaveKey(saved with { Kdf = change.Kdf, ProtectedUserKey = change.ProtectedUserKey }))
                {
                    return new SecurityOutcome.LoggedOut();
                }
            }
            catch (AccountStoreException)
            {
                return new SecurityOutcome.NotSaved();
            }

            return await SignInOnceMoreAsync(client, account, next);
        };
    }

    /// <returns>Signs out every session and signs this computer back in. The session may be closed by then.</returns>
    /// <exception cref="SessionException">The password is wrong, or the account is offline.</exception>
    public async Task<Func<Task<SecurityOutcome>>> PrepareSignOutEverywhereAsync(string password)
    {
        var client = Client();
        var account = Account;
        var hash = await PasswordHashAsync(password);
        return async () =>
        {
            try
            {
                await AuthorizedAsync(client, async server =>
                {
                    await server.DeauthorizeSessionsAsync(hash);
                    return true;
                });
            }
            catch (ApiException error)
            {
                return Failed(error.Error);
            }

            return await SignInOnceMoreAsync(client, account, password);
        };
    }

    // A server or a proxy that breaks off (any 5xx, or a timeout) may have made the change before it did.
    private static SecurityOutcome Failed(ApiError error) => error is ApiError.Http { Status: -1 or 408 or >= 500 }
        ? new SecurityOutcome.NoAnswer()
        : new SecurityOutcome.Refused(error);

    /// <summary>The change ended every sign-in, this computer's too.</summary>
    private async Task<SecurityOutcome> SignInOnceMoreAsync(VaultClient client, SavedAccount account, string password)
    {
        if (_services.Store.IsErased(account.Id))
        {
            return new SecurityOutcome.LoggedOut();
        }

        try
        {
            var login = await client.LoginAsync(account.Email, password);
            // This session, and its key, may be closed by now.
            using var userKey = login.UserKey;
            await _services.Store.SetRefreshTokenAsync(login.RefreshToken, account.Id, userKey);
            return _services.Store.IsErased(account.Id) ? new SecurityOutcome.LoggedOut() : new SecurityOutcome.Done();
        }
        catch (Exception)
        {
            if (_services.Store.IsErased(account.Id))
            {
                return new SecurityOutcome.LoggedOut();
            }

            // Whatever failed, the token kept here is of the ended sign-in.
            try
            {
                await _services.Store.RemoveRefreshTokenAsync(account.Id);
            }
            catch (Exception)
            {
                // The server refuses it anyway.
            }

            return new SecurityOutcome.SignInAgain();
        }
    }

    // Two-step login

    public Task<IReadOnlyDictionary<int, bool>> TwoFactorProvidersAsync() =>
        ServerAsync(client => client.TwoFactorProvidersAsync());

    public async Task<AuthenticatorSetup> AuthenticatorSetupAsync(string password)
    {
        var hash = await PasswordHashAsync(password);
        return await ServerAsync(client => client.AuthenticatorSetupAsync(hash));
    }

    public async Task EnableAuthenticatorAsync(AuthenticatorSetup setup, string code, string password)
    {
        var hash = await PasswordHashAsync(password);
        await ServerAsync(client => client.EnableAuthenticatorAsync(setup, code, hash));
    }

    public async Task DisableTwoFactorAsync(int type, string password)
    {
        var hash = await PasswordHashAsync(password);
        await ServerAsync(client => client.DisableTwoFactorAsync(type, hash));
    }

    public async Task<string?> RecoveryCodeAsync(string password)
    {
        var hash = await PasswordHashAsync(password);
        return await ServerAsync(client => client.TwoFactorRecoveryCodeAsync(hash));
    }

    public async Task SendTwoFactorEmailAsync(string email, string password)
    {
        var hash = await PasswordHashAsync(password);
        await ServerAsync(client => client.SendTwoFactorEmailAsync(email, hash));
    }

    public async Task EnableEmailTwoFactorAsync(string email, string code, string password)
    {
        var hash = await PasswordHashAsync(password);
        await ServerAsync(client => client.EnableEmailTwoFactorAsync(email, code, hash));
    }

    // Sign-in requests of other devices

    public Task<IReadOnlyList<SignInRequest>> PendingSignInsAsync() => ServerAsync(client => client.PendingSignInsAsync());

    /// <summary>The asking device's phrase, to compare with what its screen shows. Empty for an unreadable key.</summary>
    public IReadOnlyList<string> Fingerprint(SignInRequest request) =>
        PublicKey(request.PublicKey) is { } spki
            ? Crypto.Fingerprint.Phrase(spki, Kdf.NormalizedEmail(Account.Email))
            : [];

    /// <summary>Approving hands the asking device the user key, wrapped with its public key.</summary>
    public async Task AnswerSignInAsync(SignInRequest request, bool approve)
    {
        string? wrapped = null;
        if (approve)
        {
            using var key = RsaKey(request.PublicKey);
            var combined = _userKey.Combined();
            try
            {
                wrapped = key.Encrypt(combined);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(combined);
            }
        }

        await ServerAsync(client => client.AnswerSignInAsync(request.Id, wrapped, approve));
    }

    private static byte[]? PublicKey(string base64)
    {
        var data = new byte[base64.Length];
        return Convert.TryFromBase64String(base64, data, out var written) && written > 0 ? data[..written] : null;
    }

    private static RsaPublicKey RsaKey(string? base64) => base64 is not null && PublicKey(base64) is { } spki
        ? new RsaPublicKey(spki)
        : throw new CryptoException(new CryptoError.MalformedEncString());

    // Emergency access

    public Task<IReadOnlyList<EmergencyContact>> EmergencyContactsAsync(bool granted) =>
        ServerAsync(client => client.EmergencyContactsAsync(granted));

    /// <summary>The id and token in the link of an invitation email, or null when it is not such a link.</summary>
    public static (string Id, string Token)? InviteLink(string link)
    {
        var text = link.Trim();
        var query = text[(text.IndexOf('?', StringComparison.Ordinal) + 1)..];
        string? id = null, token = null;
        foreach (var pair in query.Split('&'))
        {
            var parts = pair.Split('=', 2);
            if (parts.Length != 2) continue;
            if (parts[0] == "id") id = Uri.UnescapeDataString(parts[1]);
            if (parts[0] == "token") token = Uri.UnescapeDataString(parts[1]);
        }

        return id is { Length: > 0 } && token is { Length: > 0 } ? (id, token) : null;
    }

    public Task AcceptEmergencyInviteAsync(string id, string token) =>
        ServerAsync(client => client.AcceptEmergencyInviteAsync(id, token));

    public Task InviteEmergencyContactAsync(string email, bool takeover, int waitDays) =>
        ServerAsync(client => client.InviteEmergencyContactAsync(email, takeover, waitDays));

    /// <summary>The contact's public key and its phrase, to compare before the key is trusted.</summary>
    public async Task<(string Key, IReadOnlyList<string> Phrase)?> ContactKeyAsync(EmergencyContact contact)
    {
        if (contact.UserId is not { } userId
            || await ServerAsync(client => client.PublicKeyAsync(userId)) is not { } key
            || PublicKey(key) is not { } spki)
        {
            return null;
        }

        return (key, Crypto.Fingerprint.Phrase(spki, userId));
    }

    /// <param name="publicKey">The key whose phrase was compared, not a newly fetched one.</param>
    public async Task ConfirmEmergencyContactAsync(EmergencyContact contact, string publicKey)
    {
        using var key = RsaKey(publicKey);
        var combined = _userKey.Combined();
        string wrapped;
        try
        {
            wrapped = key.Encrypt(combined);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(combined);
        }

        await ServerAsync(client => client.EmergencyAccessAsync("confirm", contact.Id, wrapped));
    }

    /// <summary>Action: initiate, approve, reject, delete or reinvite.</summary>
    public Task EmergencyAccessAsync(string action, EmergencyContact contact) =>
        ServerAsync(client => client.EmergencyAccessAsync(action, contact.Id));

    /// <summary>The other account's user key, opened with this account's private key.</summary>
    private SymmetricKeyPair GrantorKey(string? wrapped)
    {
        using var mine = _profile is { } profile ? Keyring.PrivateKey(profile, _userKey) : null;
        if (wrapped is null || mine is null)
        {
            throw new CryptoException(new CryptoError.MacMismatch());
        }

        var combined = mine.Decrypt(wrapped);
        try
        {
            return SymmetricKeyPair.FromCombined(combined);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(combined);
        }
    }

    /// <summary>
    /// As an approved contact: the other account's items, read only. They are filed under this account, so that an item
    /// that asks for the master password asks for this person's.
    /// </summary>
    public async Task<IReadOnlyList<VaultItem>> EmergencyViewAsync(EmergencyContact contact)
    {
        var (ciphers, wrapped) = await ServerAsync(client => client.EmergencyViewAsync(contact.Id));
        using var key = GrantorKey(wrapped);
        var list = System.Text.Json.Nodes.JsonNode.Parse(ciphers) ?? new System.Text.Json.Nodes.JsonArray();
        // A minimal sync payload around their items, decoded like our own.
        var payload = new System.Text.Json.Nodes.JsonObject
        {
            ["profile"] = new System.Text.Json.Nodes.JsonObject
            {
                ["id"] = contact.UserId ?? "", ["email"] = contact.Email, ["key"] = "",
            },
            ["folders"] = new System.Text.Json.Nodes.JsonArray(),
            ["ciphers"] = list,
        };
        return
        [
            .. VaultDecoder.EmergencyItems(System.Text.Encoding.UTF8.GetBytes(payload.ToJsonString()), key)
                .Where(item => !item.IsDeleted)
                .Select(item => item with { AccountId = Id }),
        ];
    }

    /// <summary>Gives the other account a new master password, as its approved takeover contact.</summary>
    public async Task TakeOverAsync(EmergencyContact contact, string newPassword)
    {
        var (kdf, wrapped) = await ServerAsync(client => client.EmergencyTakeoverAsync(contact.Id));
        using var key = GrantorKey(wrapped);
        var combined = key.Combined();
        MasterPasswordChange change;
        try
        {
            change = await Task.Run(() =>
            {
                using var copy = SymmetricKeyPair.FromCombined(combined);
                return MasterPasswordChange.Create(contact.Email, newPassword, kdf, copy);
            });
        }
        finally
        {
            CryptographicOperations.ZeroMemory(combined);
        }

        await ServerAsync(client => client.EmergencySetPasswordAsync(contact.Id, change));
    }

    // Sites that share sign-ins

    public Task<DomainRules> ReadDomainRulesAsync() => ServerAsync(client => client.DomainRulesAsync());

    /// <returns>False when the rules were saved but the sync after it failed: they apply at the next one.</returns>
    public async Task<bool> SaveDomainRulesAsync(DomainRules rules)
    {
        await ServerAsync(client => client.SaveDomainRulesAsync(rules));
        try
        {
            await RefreshAsync();
            return true;
        }
        catch (Exception error) when (error is ApiException or SessionException or OperationCanceledException)
        {
            return false;
        }
    }

    // Event logs

    /// <summary>An organization's events of the last days, newest first, and the names of its members.</summary>
    public async Task<(IReadOnlyList<OrgEvent> Events, IReadOnlyDictionary<string, string> Names)> EventsAsync(
        string organizationId, int days)
    {
        var now = _services.Time.GetUtcNow();
        var events = await ServerAsync(client => client.OrganizationEventsAsync(organizationId, now.AddDays(-days), now));
        IReadOnlyDictionary<string, string> names = new Dictionary<string, string>();
        try
        {
            names = await ServerAsync(client => client.OrganizationMembersAsync(organizationId));
        }
        catch (ApiException)
        {
            // The log is still worth showing without names.
        }

        return (events, names);
    }

    /// <summary>
    /// Takes the new key settings of this account, changed while it was open: they are what the master password is
    /// checked against.
    /// </summary>
    internal void TakeKey(SavedAccount saved) =>
        Account = Account with { Kdf = saved.Kdf, ProtectedUserKey = saved.ProtectedUserKey };

    /// <summary>
    /// Drops the connection and makes a new one, after the trusted certificates or extra headers changed. The saved
    /// vault stays on screen.
    /// </summary>
    public async Task ReconnectAsync()
    {
        if (_closed.IsCancellationRequested)
        {
            return;
        }

        _connecting.Cancel();
        var live = _live;
        _live = null;
        var client = _client;
        _client = null;
        _headers = null;
        if (live is not null)
        {
            await live.DisposeAsync();
        }

        client?.Dispose();
        await ResumeAsync();
    }
}
