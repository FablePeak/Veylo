using Veylo.Crypto;
using Veylo.Sessions;
using Veylo.Vault;

namespace Veylo.Services;

/// <summary>Made-up vault contents for the demo mode and the tests. Nothing here is a real secret.</summary>
public sealed class SampleVaultSource : IVaultSource
{
    static readonly string[] Sites =
        ["example.com", "example.net", "example.org", "mail.example.com", "shop.example.net", "intranet.example.org"];

    static readonly string[] Names =
        ["Mail", "Bank", "Payroll", "Forum", "VPN", "Cloud console", "Wiki", "Ticket system", "Shop", "Hộp thư công ty"];

    readonly List<VaultItem> _items;

    public SampleVaultSource(TimeProvider time, int logins = 40)
    {
        var now = time.GetUtcNow();
        Account = new SavedAccount
        {
            Id = "demo",
            Email = "alex@example.com",
            Environment = ServerEnvironment.Us,
            Kdf = new KdfConfig.Pbkdf2(600_000),
            ProtectedUserKey = "",
            AddedAt = now,
        };
        LastSynced = now;
        _items = [with(capacity: logins + 3)];

        for (var i = 0; i < logins; i++)
        {
            var name = i < Names.Length ? Names[i] : $"{Names[i % Names.Length]} {i / Names.Length + 1}";
            var host = Sites[i % Sites.Length];
            var user = i % 2 == 0 ? "alex" : "alex.example";
            var password = $"made-up-password-{i}";
            var secret = i % 4 == 0 ? "JBSWY3DPEHPK3PXP" : null;
            List<ItemField> fields =
            [
                ItemField.Of(FieldLabel.Username, user),
                ItemField.Of(FieldLabel.Password, password, secret: true, monospaced: true),
                ItemField.Of(FieldLabel.Website, $"https://{host}/"),
            ];
            _items.Add(new VaultItem
            {
                Id = $"login-{i}",
                AccountId = Account.Id,
                Name = name,
                Username = user,
                Password = password,
                Host = host,
                Uri = $"https://{host}/",
                Uris = [$"https://{host}/"],
                TotpSecret = secret,
                Totp = secret is null ? null : Totp.Parse(secret),
                Favorite = i % 7 == 0,
                FolderId = i % 3 == 0 ? "work" : i % 3 == 1 ? "work-servers" : null,
                FolderName = i % 3 == 0 ? "Work" : i % 3 == 1 ? "Work/Servers" : null,
                Revised = now.AddDays(-i),
                Created = now.AddDays(-i - 30),
                Fields = fields,
            });
        }

        _items.Add(Extra("note", ItemKind.Note, "Office door", now) with
        {
            Notes = "Ask the front desk for a visitor badge.",
        });
        _items.Add(Extra("card", ItemKind.Card, "Company card", now) with
        {
            Fields =
            [
                ItemField.Of(FieldLabel.Cardholder, "Alex Example"),
                ItemField.Of(FieldLabel.CardNumber, "4111111111111111", secret: true, monospaced: true),
                ItemField.Of(FieldLabel.SecurityCode, "000", secret: true),
            ],
        });
        _items.Add(Extra("old", ItemKind.Login, "Old portal", now) with
        {
            IsDeleted = true,
            Deleted = now.AddDays(-3),
        });
    }

    public SavedAccount Account { get; }

    public IReadOnlyList<VaultItem> Items => _items;

    public IReadOnlyList<Grouping> Folders { get; } =
        [new Grouping("work", "Work"), new Grouping("work-servers", "Work/Servers")];

    public IReadOnlyList<Grouping> Organizations => [];

    public int HiddenCount => 0;

    public DateTimeOffset? LastSynced { get; }

    public bool IsSyncing => false;

    public SyncProblem Problem => SyncProblem.None;

    public event Action? Changed;

    public Task RefreshAsync()
    {
        Changed?.Invoke();
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    VaultItem Extra(string id, ItemKind kind, string name, DateTimeOffset now) => new()
    {
        Id = id,
        AccountId = Account.Id,
        Kind = kind,
        Name = name,
        Revised = now,
        Created = now,
    };
}
