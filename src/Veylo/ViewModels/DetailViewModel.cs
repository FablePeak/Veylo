using AwAUI.Mvvm;
using Veylo.Crypto;
using Veylo.State;
using Veylo.Vault;

namespace Veylo.ViewModels;

/// <summary>The selected item's fields. A secret is masked until it is revealed.</summary>
public sealed class DetailViewModel : ObservableObject, IDisposable
{
    public const string Mask = "••••••••";

    readonly AppModel _app;
    readonly VaultViewModel _vault;
    readonly HashSet<string> _revealed = [with(comparer: StringComparer.Ordinal)];
    (string Account, string Id)? _shown;

    readonly HashSet<int> _revealedPast = [];

    public DetailViewModel(AppModel app, VaultViewModel vault)
    {
        _app = app;
        _vault = vault;
        vault.PropertyChanged += OnVaultChanged;
    }

    public int Revision { get; private set; }

    public VaultItem? Item => _vault.Selected;

    /// <summary>The fields with a value. The authenticator key shows as its one-time code instead.</summary>
    public IReadOnlyList<ItemField> Fields => Item is null
        ? []
        :
        [
            .. Rows(Item).ForDetailDisplay().Where(row =>
                row.Name is not FieldName.Known { Label: FieldLabel.AuthenticatorKey } || Item.Totp is null),
        ];

    /// <summary>
    /// The decoded rows of a login hold only its custom fields: its user name, password and websites are added here,
    /// which upstream shows as its header and its website rows.
    /// </summary>
    static IReadOnlyList<ItemField> Rows(VaultItem item)
    {
        if (item.Kind != ItemKind.Login) return item.Fields;
        List<ItemField> rows = [];
        if (item.Username is { } username) rows.Add(ItemField.Of(FieldLabel.Username, username));
        if (item.Password is { } password)
        {
            rows.Add(ItemField.Of(FieldLabel.Password, password, secret: true, monospaced: true));
        }

        rows.AddRange(item.Fields);
        rows.AddRange(item.Uris.Select((uri, index) => new ItemField(
            "uri-" + index, new FieldName.Known(FieldLabel.Website), uri)));
        return rows;
    }

    public bool IsRevealed(ItemField field) => !field.Secret || _revealed.Contains(field.Id);

    public string Shown(ItemField field)
    {
        if (!IsRevealed(field)) return Mask;
        if (field.IsBoolean) return field.Value == "true" ? _app.Text.Yes : _app.Text.No;
        return field.Name is FieldName.Known { Label: FieldLabel.CardNumber }
            ? field.Value.FormattedAsCardNumber()
            : field.Value;
    }

    /// <summary>The passwords the item had before, newest first.</summary>
    public IReadOnlyList<PastPassword> PastPasswords =>
        Item is null ? [] : [.. Item.PasswordHistory.OrderByDescending(past => past.Date ?? DateTimeOffset.MinValue)];

    public bool HistoryOpen { get; private set; }

    public void ToggleHistory()
    {
        HistoryOpen = !HistoryOpen;
        _revealedPast.Clear();
        Touch();
    }

    public bool IsPastRevealed(int index) => _revealedPast.Contains(index);

    public bool AllPastRevealed => _revealedPast.Count > 0 && _revealedPast.Count == PastPasswords.Count;

    public void TogglePast(int index)
    {
        if (!_revealedPast.Remove(index)) _revealedPast.Add(index);
        Touch();
    }

    public void ToggleAllPast()
    {
        var all = AllPastRevealed;
        _revealedPast.Clear();
        if (!all)
        {
            for (var index = 0; index < PastPasswords.Count; index++) _revealedPast.Add(index);
        }

        Touch();
    }

    public void ToggleReveal(ItemField field)
    {
        if (!_revealed.Remove(field.Id)) _revealed.Add(field.Id);
        Touch();
    }

    /// <summary>The current one-time code, grouped for reading, and the seconds it stays valid.</summary>
    public (string Shown, string Code, int Seconds, int Period)? OneTimeCode()
    {
        if (Item?.Totp is not { } totp) return null;
        var now = _app.Services.Time.GetUtcNow();
        return (totp.DisplayCode(now), totp.Code(now), totp.SecondsRemaining(now), totp.Period);
    }

    public void Dispose() => _vault.PropertyChanged -= OnVaultChanged;

    void OnVaultChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        var now = Item is { } item ? (item.AccountId, item.Id) : ((string, string)?)null;

        // Another item starts masked again.
        if (now != _shown)
        {
            _revealed.Clear();
            _revealedPast.Clear();
            HistoryOpen = false;
        }

        _shown = now;
        Touch();
    }

    void Touch()
    {
        Revision++;
        RaisePropertyChanged(nameof(Revision));
    }
}
