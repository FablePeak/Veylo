using System.Text.Json;
using Veylo.Bridge;
using Veylo.Crypto;
using Veylo.Services;
using Veylo.State;
using Veylo.Vault;

namespace Veylo.Browser;

/// <summary>
/// Answers the browser extension. Anything that reveals a secret needs an unlocked vault and an approval in the app
/// that names the browser; the rest is names and usernames. Call it on the UI thread.
/// </summary>
public sealed partial class BrowserBridge
{
    /// <summary>How long the codes of a site stay approved, and how long a "remember" may follow its fill.</summary>
    public static readonly TimeSpan RevealTime = TimeSpan.FromSeconds(60);

    /// <summary>A code with this little time left would often expire on its way into the page.</summary>
    const int CodeMarginSeconds = 3;

    readonly AppModel _app;
    readonly Dictionary<string, long> _approvedAt = [with(StringComparer.Ordinal)];
    readonly Dictionary<(string Browser, string Origin), long> _revealedSites = [];

    // So that the logins in use come first.
    readonly Dictionary<string, DateTimeOffset> _lastFilled = [with(StringComparer.Ordinal)];

    // Filled from a search: submitting one of these is not a new login to save.
    readonly Dictionary<string, HashSet<string>> _filledFromSearch = [with(StringComparer.Ordinal)];

    readonly SemaphoreSlim _asking = new(1, 1);
    (string Account, string Id, string Browser, string Origin, long At)? _approvedRemember;

    // Goes up at every lock, so that nothing asked before one is answered after it.
    int _locks;

    public BrowserBridge(AppModel app)
    {
        _app = app;
        app.Locked += Clear;
    }

    TimeProvider Time => _app.Services.Time;
    DateTimeOffset Now => Time.GetUtcNow();

    // A follow-up may change the path, but not the browser, scheme, host or port.
    static string Origin(Uri page) => page.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped);

    bool HasRevealed(string? browser, Uri page) =>
        _revealedSites.TryGetValue((BrowserIdentity.GrantKey(browser), Origin(page)), out var at)
        && Time.GetElapsedTime(at) < RevealTime;

    bool IsUnlocked => _app.Sources.Count > 0;

    IEnumerable<VaultItem> Items => _app.Sources.SelectMany(source => source.Items);

    /// <summary>Takes back what was approved for a time, so that the next request is asked about again.</summary>
    public void ForgetApprovals()
    {
        _approvedAt.Clear();
        _revealedSites.Clear();
        _approvedRemember = null;
    }

    /// <summary>Takes back every approval and drops what waits to be saved.</summary>
    public void Clear()
    {
        _locks++;
        ForgetApprovals();
        _lastFilled.Clear();
        _filledFromSearch.Clear();
        _app.Approval?.Deny();
        ClearSaves();
    }

    /// <summary>One request as it came from the host, and the reply to send back.</summary>
    public async Task<byte[]> AnswerAsync(byte[] request, CancellationToken cancellationToken = default)
    {
        BridgeRequest? read;
        try
        {
            read = JsonSerializer.Deserialize(request, BridgeJson.Default.BridgeRequest);
        }
        catch (JsonException)
        {
            read = null;
        }

        var reply = read is null
            ? BridgeReply.Failure(_app.Text.BrowserUnreadable)
            : await HandleAsync(read, cancellationToken);
        return JsonSerializer.SerializeToUtf8Bytes(reply, BridgeJson.Default.BridgeReply);
    }

    public async Task<BridgeReply> HandleAsync(BridgeRequest request, CancellationToken cancellationToken = default)
    {
        _app.HeardFromBrowser(request.Browser);
        if (!_app.BrowserEnabled)
        {
            return BridgeReply.Failure(_app.Text.BrowserOff, BridgeCodes.ConnectionDisabled);
        }

        return request.Command switch
        {
            BrowserCommands.Match => await MatchAsync(request),
            BrowserCommands.Fill => await FillAsync(request, cancellationToken),
            BrowserCommands.Copy => await CopyAsync(request),
            BrowserCommands.Save => Save(request),
            BrowserCommands.Pending => await PendingAsync(request),
            BrowserCommands.Search => Search(request),
            BrowserCommands.Remember => await RememberAsync(request),
            BrowserCommands.Generate => Generate(request),
            _ => BridgeReply.Failure(_app.Text.BrowserUnsupported),
        };
    }

    // Names, usernames and icons only. The one-time codes shown on a code field are secrets like those of a fill: they
    // wait for an approval, and a refusal still lists the logins, without the digits.
    async Task<BridgeReply> MatchAsync(BridgeRequest request)
    {
        if (!IsUnlocked)
        {
            // The icon and the shortcut set foreground and reveal; a page that loads sets neither.
            if (request.Silent != true && (request.Foreground == true || request.Reveal == true)) _app.ShowMainWindow();
            return Locked() with { AutoShow = _app.BrowserAutoShow };
        }

        if (Page(request.Url) is not { } page)
        {
            return new BridgeReply { Ok = true, Rows = [], AutoShow = _app.BrowserAutoShow };
        }

        var host = page.Host.ToLowerInvariant();
        var withCodes = false;
        if (request.Codes == true && request.Reveal == true
            && LoginsFor(host, page).Where(item => item is { Totp: not null, Reprompt: false }).ToList() is { Count: > 0 } coded)
        {
            var exposed = coded.Exists(item => IsExposed(item, page));
            if (!exposed && HasRevealed(request.Browser, page))
            {
                withCodes = true;
            }
            else if (await ApproveAsync(Asked(_app.Text.BrowserShowCodes(host), exposed), request.Browser, once: exposed))
            {
                if (!exposed && BrowserIdentity.Normalized(request.Browser) is not null)
                    _revealedSites[(BrowserIdentity.GrantKey(request.Browser), Origin(page))] = Time.GetTimestamp();
                withCodes = true;
            }
        }

        // Asked again: the vault may have been locked while the approval waited.
        if (!IsUnlocked) return Locked() with { AutoShow = _app.BrowserAutoShow };

        // The exact address first, then the logins filled most recently, then by name.
        var now = Now;
        var rows = LoginsFor(host, page)
            .OrderByDescending(item => item.Hosts.Contains(host))
            .ThenByDescending(item => _lastFilled.GetValueOrDefault(item.Id))
            .ThenBy(item => item.Name, VaultOrder.Names)
            .Select(item => Row(item) with
            {
                Code = withCodes && !item.Reprompt ? item.Totp?.Code(now) : null,
                Exact = item.Hosts.Contains(host),
                Passkey = item.HasPasskey,
                Provider = item.SignInWith()?.Id(),
            })
            .ToList();
        return new BridgeReply { Ok = true, Rows = rows, AutoShow = _app.BrowserAutoShow, CanSearch = true };
    }

    BridgeReply Search(BridgeRequest request)
    {
        if (!IsUnlocked) return OfferUnlock();
        var found = LoginSaveRules.Search(request.Query ?? "", request.Codes == true, Items);
        return new BridgeReply { Ok = true, Rows = [.. found.Select(Row)] };
    }

    async Task<BridgeReply> RememberAsync(BridgeRequest request)
    {
        if (!IsUnlocked) return Locked();
        if (Page(request.Url) is not { } page
            || _approvedRemember is not { } approved
            || approved.Id != request.Query
            || approved.Browser != BrowserIdentity.GrantKey(request.Browser)
            || approved.Origin != Origin(page)
            || Time.GetElapsedTime(approved.At) >= RevealTime)
        {
            return Denied();
        }

        _approvedRemember = null;
        if (Login(approved.Id) is not { } item || item.AccountId != approved.Account) return Gone();

        var site = approved.Origin;
        var edit = new CipherEdit
        {
            // Already listed but set to Never, say: back to the default, which is what remembering asks for.
            Uris = item.Websites.Contains(site) ? item.Websites : [.. item.Websites, site],
            UriMatches = item.UriMatches.Where(match => match.Key != site)
                .ToDictionary(match => match.Key, match => match.Value, StringComparer.Ordinal),
        };
        return await TryAsync(() => SourceOf(item).UpdateAsync(item.Id, edit))
            ? BridgeReply.Success("remembered")
            : BridgeReply.Failure(_app.Text.BrowserSiteNotAdded(item.Name));
    }

    async Task<BridgeReply> FillAsync(BridgeRequest request, CancellationToken cancellationToken)
    {
        if (!IsUnlocked) return OfferUnlock();
        if (Login(request.Query) is not { } item) return Gone();

        if (Page(request.Url) is not { } page)
            return BridgeReply.Failure(_app.Text.BrowserNotForSite(item.Name, ""));
        var host = page.Host.ToLowerInvariant();
        // Only on a site it belongs to, unless the user searched for it: then every fill is asked about, naming the
        // site, and no earlier approval covers it.
        var belongs = Belongs(item, host, page);
        if (!belongs && request.AnySite != true)
        {
            return BridgeReply.Failure(_app.Text.BrowserNotForSite(item.Name, host));
        }

        if (item.Password is null && item.SignInWith() is { } provider)
        {
            return BridgeReply.Failure(_app.Text.BrowserSignsInWith(item.Name, provider.DisplayName()));
        }

        // The codes revealed on this site a moment ago cover the fill that follows.
        var exposed = IsExposed(item, page);
        var revealed = !item.Reprompt && !exposed && HasRevealed(request.Browser, page);
        if (!belongs)
        {
            var remember = request.Remember == true;
            if (remember && BrowserIdentity.Normalized(request.Browser) is null) return Denied();
            var action = remember
                ? _app.Text.BrowserFillAndAdd(item.Name, host)
                : _app.Text.BrowserFillElsewhere(item.Name, host);
            if (!await ApproveAsync(Asked(action, exposed), request.Browser, item, once: true)) return Denied();
        }
        else if (!revealed)
        {
            var action = Asked(_app.Text.BrowserFill(item.Name, host), exposed);
            if (!await ApproveAsync(action, request.Browser, item, once: exposed)) return Denied();
        }

        // Read again: it may have changed, or the vault locked, while the approval waited.
        if (Login(item.Id) is not { } now) return IsUnlocked ? Gone() : Locked();
        if (now.AccountId != item.AccountId || (now.Reprompt && !item.Reprompt)
            || (belongs && !Belongs(now, host, page)) || (!exposed && IsExposed(now, page))) return Denied();
        if (!belongs)
        {
            if (!_filledFromSearch.TryGetValue(host, out var ids)) _filledFromSearch[host] = ids = [];
            ids.Add(item.Id);
            _approvedRemember = request.Remember == true
                ? (item.AccountId, item.Id, BrowserIdentity.GrantKey(request.Browser), Origin(page), Time.GetTimestamp())
                : null;
        }

        _lastFilled[now.Id] = Now;
        var reply = new BridgeReply { Ok = true, Username = now.Username, Password = now.Password };
        if (now.Totp is not { } totp) return reply;

        var locks = _locks;
        var remaining = totp.SecondsRemaining(Now);
        if (totp.Period > 10 && remaining <= CodeMarginSeconds)
        {
            await Task.Delay(TimeSpan.FromSeconds(remaining + 0.1), _app.Services.Time, cancellationToken);
            if (locks != _locks) return Locked();
        }

        var at = Now;
        var code = totp.Code(at);
        // The same approval as the fill: the next page can paste the code without a second one.
        var copied = _app.BrowserCopyTotp && request.CopyTotp != false && await _app.CopyAsync(code);
        if (locks != _locks) return Locked();
        return reply with
        {
            Totp = code,
            TotpRemaining = totp.SecondsRemaining(at),
            TotpPeriod = totp.Period,
            TotpCopied = copied ? true : null,
        };
    }

    async Task<BridgeReply> CopyAsync(BridgeRequest request)
    {
        if (!IsUnlocked) return OfferUnlock();
        if (Login(request.Query) is not { } item) return Gone();
        var page = Page(request.Url);
        if (page is null || !Belongs(item, page.Host.ToLowerInvariant(), page))
        {
            return BridgeReply.Failure(_app.Text.BrowserNotForSite(item.Name, page?.Host ?? ""));
        }

        var field = (request.Field ?? "password").ToLowerInvariant();
        if (field is not ("username" or "password" or "totp")) return BridgeReply.Failure(_app.Text.BrowserUnsupported);

        var what = _app.Text.BrowserFieldName(field);
        if (ValueOf(item, field) is null) return BridgeReply.Failure(_app.Text.BrowserHasNo(item.Name, what));
        // A login that asks for the master password gives no secret to a browser menu.
        if (item.Reprompt && field != "username") return BridgeReply.Failure(_app.Text.BrowserOpenInVeylo(item.Name));
        var exposed = field != "username" && IsExposed(item, page);
        var asked = Asked(_app.Text.BrowserCopy(what, item.Name, page.Host.ToLowerInvariant()), exposed);
        if (!await ApproveAsync(asked, request.Browser, once: exposed)) return Denied();

        if (Login(item.Id) is not { } now || ValueOf(now, field) is not { } value)
        {
            return IsUnlocked ? Gone() : Locked();
        }

        if (now.AccountId != item.AccountId || (now.Reprompt && field != "username")
            || !Belongs(now, page.Host.ToLowerInvariant(), page)
            || (field != "username" && !exposed && IsExposed(now, page))) return Denied();

        _lastFilled[now.Id] = Now;
        return await _app.CopyAsync(value)
            ? BridgeReply.Success("copied")
            : BridgeReply.Failure(_app.Text.CouldNotCopy);
    }

    string? ValueOf(VaultItem item, string field) => field switch
    {
        "username" => item.Username,
        "password" => item.Password,
        "totp" => item.Totp?.Code(Now),
        _ => null,
    };

    BridgeReply Generate(BridgeRequest request)
    {
        var kind = (request.Field ?? request.Query)?.ToLowerInvariant();
        var settings = _app.Generator;
        if (kind is "username" or "email") return GenerateName(kind == "email", settings.Username);

        if (kind == "passphrase")
        {
            var phrase = settings.Passphrase with
            {
                Words = Math.Clamp(
                    request.Length ?? settings.Passphrase.Words, PassphraseGenerator.MinWords, PassphraseGenerator.MaxWords),
                Separator = request.Separator is { } separator
                    ? separator[..Math.Min(separator.Length, 3)]
                    : settings.Passphrase.Separator,
                Capitalize = request.Capitalize ?? settings.Passphrase.Capitalize,
                IncludeNumber = request.IncludeNumber ?? settings.Passphrase.IncludeNumber,
            };
            _app.SetGenerator(settings with { Passphrase = phrase });
            var words = phrase.Generate();
            Remember(words, GeneratorMode.Passphrase, request.Url);
            return new BridgeReply
            {
                Ok = true, Value = words, Length = phrase.Words, Separator = phrase.Separator,
                Capitalize = phrase.Capitalize, IncludeNumber = phrase.IncludeNumber, EntropyBits = phrase.EntropyBits,
            };
        }

        var password = settings.Password with
        {
            Length = Math.Clamp(
                request.Length ?? settings.Password.Length, PasswordGenerator.MinLength, PasswordGenerator.MaxLength),
            Uppercase = request.Uppercase ?? settings.Password.Uppercase,
            Lowercase = request.Lowercase ?? settings.Password.Lowercase,
            Digits = request.Digits ?? settings.Password.Digits,
            Symbols = request.Symbols ?? settings.Password.Symbols,
            AvoidAmbiguous = request.AvoidAmbiguous ?? settings.Password.AvoidAmbiguous,
            MinNumbers = Math.Clamp(request.MinNumbers ?? settings.Password.MinNumbers, 0, 9),
            MinSpecial = Math.Clamp(request.MinSpecial ?? settings.Password.MinSpecial, 0, 9),
        };
        _app.SetGenerator(settings with { Password = password });
        var value = password.Generate();
        Remember(value, GeneratorMode.Password, request.Url);
        return new BridgeReply
        {
            Ok = true, Value = value, Length = password.Length, Uppercase = password.Uppercase,
            Lowercase = password.Lowercase, Digits = password.Digits, Symbols = password.Symbols,
            AvoidAmbiguous = password.AvoidAmbiguous, MinNumbers = password.MinNumbers,
            MinSpecial = password.MinSpecial, EntropyBits = password.EntropyBits,
        };
    }

    // For a sign-up form: a new username as the generator is set, and while unlocked the user's own emails.
    BridgeReply GenerateName(bool forEmail, UsernameGenerator saved)
    {
        IReadOnlyList<string> emails = IsUnlocked
            ? SignUpEmails.Ranked(
                _app.Sources.Select(source => source.Account.Email),
                Items.Where(item => item is { Kind: ItemKind.Login, IsDeleted: false, IsArchived: false })
                    .Select(item => item.Username).OfType<string>())
            : [];
        var generator = saved with { Email = saved.Email.Length > 0 ? saved.Email : emails.FirstOrDefault() ?? "" };
        // An email field gets an address even when the generator is set to words.
        if (forEmail && generator.Kind == UsernameKind.RandomWord) generator.Kind = UsernameKind.PlusAddressed;
        var value = generator.Generate() ?? (generator with { Kind = UsernameKind.RandomWord }).Generate();
        return new BridgeReply
        {
            Ok = true, Value = value,
            Rows = [.. emails.Select(email => new BridgeRow { Id = email, Name = email })],
        };
    }

    // A value made for a page is kept in the generator's history, so that it is not lost when the page goes away.
    void Remember(string value, GeneratorMode kind, string? url)
    {
        if (GeneratorHistory.SiteFromPageUrl(url) is { } site) _app.RememberGenerated(value, kind, site);
    }

    /// <param name="confirm">The item, which may ask for the master password first.</param>
    /// <param name="once">Always asks, and the answer covers nothing else.</param>
    async Task<bool> ApproveAsync(string action, string? browser, VaultItem? confirm = null, bool once = false)
    {
        var locks = _locks;
        var key = BrowserIdentity.GrantKey(browser);
        // An item that asks for the master password is asked about every time.
        once |= confirm?.Reprompt == true || BrowserIdentity.Normalized(browser) is null;
        await _asking.WaitAsync();
        try
        {
            if (locks != _locks) return false;
            var seconds = _app.BrowserApprovalSeconds;
            if (!once && _approvedAt.TryGetValue(key, out var at)
                && (seconds < 0 || Time.GetElapsedTime(at) < TimeSpan.FromSeconds(seconds))) return true;

            var approval = new BrowserApproval
            {
                Browser = BrowserIdentity.DisplayName(browser, _app.Services.ProgramName) ?? _app.Text.UnknownBrowser,
                Action = action,
                Confirm = confirm is not null && _app.NeedsConfirmation(confirm) ? confirm : null,
            };
            var allowed = await _app.AskBrowserAsync(approval) && locks == _locks;
            if (!allowed) return false;

            if (!once && _app.BrowserApprovalSeconds != 0) _approvedAt[key] = Time.GetTimestamp();
            _app.NoteActivity();
            return true;
        }
        finally
        {
            _asking.Release();
        }
    }

    BridgeReply Locked() => BridgeReply.Failure(_app.Text.BrowserLocked, BridgeCodes.VaultLocked);

    // The user asked for something: the unlock screen comes to the front.
    BridgeReply OfferUnlock()
    {
        _app.ShowMainWindow();
        return Locked();
    }

    BridgeReply Denied() => BridgeReply.Failure(_app.Text.BrowserNotApproved);

    BridgeReply Gone() => BridgeReply.Failure(_app.Text.BrowserLoginGone);

    /// <summary>The address of a web page, or null.</summary>
    static Uri? Page(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var page)
        && (page.Scheme == Uri.UriSchemeHttp || page.Scheme == Uri.UriSchemeHttps)
        && page.Host.Length > 0
            ? page
            : null;

    VaultItem? Login(string? id) =>
        Items.FirstOrDefault(item => item.Id == id
            && item is { Kind: ItemKind.Login, IsDeleted: false, IsArchived: false });

    IVaultSource SourceOf(VaultItem item) => _app.Sources.First(source => source.Items.Contains(item));

    IEnumerable<VaultItem> LoginsFor(string host, Uri page) =>
        _app.Sources.SelectMany(source => LoginSaveRules.Logins(host, page, source.Items, source.Equivalents));

    bool Belongs(VaultItem item, string host, Uri page) =>
        LoginSaveRules.Logins(host, page, [item], SourceOf(item).Equivalents).Count == 1;

    // On a hostile network anyone can answer for http://bank.example and wait for the password that was saved for its
    // https site. Local addresses may use plain http, as the server's own may.
    static bool IsExposed(VaultItem item, Uri page) =>
        ServerAddress.IsPublicPlainHttp(page)
        && !item.Websites.Any(website => WebAddress.Page(website) is { } saved && saved.Scheme == Uri.UriSchemeHttp
            && EquivalentDomains.None.Matches(saved.Host, page.Host));

    string Asked(string action, bool exposed) => exposed ? _app.Text.BrowserUnencrypted(action) : action;

    BridgeRow Row(VaultItem item) => new()
    {
        Id = item.Id,
        Name = item.Name,
        Detail = item.Username ?? "",
        TotpPeriod = item.Totp?.Period,
        Icon = IconOf(item),
    };

    // The icon the vault list already has, so that nothing is asked for that the list would not ask for.
    string? IconOf(VaultItem item)
    {
        if (!_app.ShowWebsiteIcons || _app.Services.Icons is not { } icons || item.Kind != ItemKind.Login
            || item.Host is not { Length: > 0 } host)
        {
            return null;
        }

        if (icons.Get(host) is not { } data)
        {
            // It is there the next time.
            _ = icons.RequestAsync(host, SourceOf(item).Account.Environment);
            return null;
        }

        return data is [0x89, (byte)'P', (byte)'N', (byte)'G', ..] ? Convert.ToBase64String(data) : null;
    }

    static async Task<bool> TryAsync(Func<Task> change)
    {
        try
        {
            await change();
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
