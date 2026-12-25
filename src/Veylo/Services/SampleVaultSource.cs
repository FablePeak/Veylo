using Veylo.Models;

namespace Veylo.Services;

/// <summary>Made-up entries kept in memory. Changes are lost when the app closes.</summary>
public sealed class SampleVaultSource(TimeProvider time, int count = 1_000) : IVaultSource
{
    static readonly string[] Services =
        ["Mail", "Git Host", "Cloud Console", "Bank", "Payroll", "VPN", "Forum", "Store", "Wiki", "Chat"];

    static readonly string[] Categories = ["Work", "Personal", "Finance", "Infrastructure"];

    static readonly string[] Users = ["alex", "sam", "kim", "robin", "jordan", "taylor", "morgan"];

    VaultEntry[]? _entries;

    public async Task<IReadOnlyList<VaultEntry>> LoadAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(150), time, cancellationToken);
        _entries ??= Generate(DateOnly.FromDateTime(time.GetLocalNow().DateTime), count);
        return [.. _entries];
    }

    public Task SaveAsync(VaultEntry entry, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var index = Array.FindIndex(_entries ?? [], e => e.Id == entry.Id);
        if (index < 0) throw new InvalidOperationException($"Entry {entry.Id} is not in the vault.");
        _entries![index] = entry;
        return Task.CompletedTask;
    }

    static VaultEntry[] Generate(DateOnly today, int count) =>
        [.. Enumerable.Range(1, count).Select(i =>
        {
            var service = Services[i % Services.Length];
            var user = Users[i % Users.Length];
            return new VaultEntry(
                Id: i,
                Title: $"{service} {i:D4}",
                UserName: $"{user}@mail.example",
                Website: $"https://{service.Replace(" ", "-").ToLowerInvariant()}-{i}.example",
                Category: Categories[i * 7 % Categories.Length],
                Strength: i % 9 == 0 ? PasswordStrength.Weak : i % 4 == 0 ? PasswordStrength.Fair : PasswordStrength.Strong,
                ChangedOn: today.AddDays(-(i * 37 % 540)),
                HasTwoFactor: i % 3 != 0,
                IsReused: i % 11 == 0);
        })];
}
