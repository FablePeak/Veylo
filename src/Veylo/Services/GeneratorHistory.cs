using System.Text;
using Veylo.Vault;

namespace Veylo.Services;

/// <summary>
/// A value the generator made that was copied or used. The list of these is kept in memory only and emptied when a
/// vault locks. It does not print its value.
/// </summary>
public sealed record GeneratorHistoryEntry(Guid Id, string Value, GeneratorMode Kind, DateTimeOffset Date, string? Site)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(nameof(Id)).Append(" = ").Append(Id);
        return true;
    }
}

public static class GeneratorHistory
{
    public const int Limit = 50;

    /// <summary>
    /// The history with <paramref name="value"/> on top. Nothing is added for an empty value, the same value as the
    /// newest one, or an SSH key: a key pair is never kept.
    /// </summary>
    public static IReadOnlyList<GeneratorHistoryEntry> Remembering(
        string value, GeneratorMode kind, string? site, DateTimeOffset date, IReadOnlyList<GeneratorHistoryEntry> history)
    {
        if (value.Length == 0 || kind == GeneratorMode.SshKey || (history is [var newest, ..] && newest.Value == value))
        {
            return history;
        }

        return [new(Guid.NewGuid(), value, kind, date, site), .. history.Take(Limit - 1)];
    }

    /// <summary>The site a value was made for, from the address of a web page; null for anything else.</summary>
    public static string? SiteFromPageUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var page)
            || (page.Scheme != Uri.UriSchemeHttp && page.Scheme != Uri.UriSchemeHttps)
            || page.Host.Length == 0)
        {
            return null;
        }

        var host = page.Host.ToLowerInvariant();
        return host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host;
    }
}
