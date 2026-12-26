using System.Text.RegularExpressions;

namespace Veylo.Services;

/// <summary>
/// The emails to offer for a sign-up form: the accounts' own, then the ones the logins use most. Lowercased, without
/// duplicates, at most three.
/// </summary>
public static partial class SignUpEmails
{
    public static IReadOnlyList<string> Ranked(IEnumerable<string> accounts, IEnumerable<string> usernames)
    {
        var used = usernames
            .Select(username => username.Trim().ToLowerInvariant())
            .Where(username => Address().IsMatch(username))
            .GroupBy(username => username, StringComparer.Ordinal)
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => group.Key);
        return
        [
            .. accounts.Select(account => account.ToLowerInvariant())
                .Concat(used)
                .Where(email => email.Length > 0)
                .Distinct(StringComparer.Ordinal)
                .Take(3),
        ];
    }

    [GeneratedRegex(@"\A[^@\s]+@[^@\s]+\.[^@\s]+\z")]
    private static partial Regex Address();
}
