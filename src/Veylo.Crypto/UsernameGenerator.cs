using System.Globalization;
using System.Text.Json.Serialization;

namespace Veylo.Crypto;

[JsonConverter(typeof(JsonStringEnumConverter<UsernameKind>))]
public enum UsernameKind
{
    [JsonStringEnumMemberName("randomWord")]
    RandomWord,

    [JsonStringEnumMemberName("plusAddressed")]
    PlusAddressed,

    [JsonStringEnumMemberName("catchAll")]
    CatchAll,
}

/// <summary>Usernames: a random word, a plus-addressed email, or a random address at a catch-all domain.</summary>
public sealed record UsernameGenerator
{
    private const string TagAlphabet = "abcdefghijkmnpqrstuvwxyz23456789";

    public UsernameKind Kind { get; set; } = UsernameKind.RandomWord;

    public bool Capitalize { get; set; }

    public bool IncludeNumber { get; set; }

    /// <summary>Plus-addressed: the mailbox to add a tag to (you@example.com becomes you+k3x9q2ab@example.com).</summary>
    public string Email { get; set; } = "";

    /// <summary>Catch-all: the domain that accepts any address.</summary>
    public string Domain { get; set; } = "";

    /// <summary>Returns <c>null</c> when the chosen kind is missing its email or domain.</summary>
    public string? Generate()
    {
        switch (Kind)
        {
            case UsernameKind.RandomWord:
                var list = PassphraseGenerator.WordList;
                var word = list[PasswordGenerator.Uniform(list.Count)];
                if (Capitalize)
                {
                    word = PassphraseGenerator.Capitalized(word);
                }

                return IncludeNumber
                    ? word + PasswordGenerator.Uniform(10_000).ToString("D4", CultureInfo.InvariantCulture)
                    : word;

            case UsernameKind.PlusAddressed:
                var parts = Email.Trim().Split('@', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length != 2 || !parts[1].Contains('.'))
                {
                    return null;
                }

                var local = parts[0].Split('+', StringSplitOptions.RemoveEmptyEntries) is [var first, ..] ? first : parts[0];
                return $"{local}+{Tag(8)}@{parts[1]}";

            case UsernameKind.CatchAll:
                var domain = Domain.Trim(' ', '@');
                return domain.Contains('.') && !domain.Contains(' ') ? $"{Tag(10)}@{domain}" : null;

            default:
                return null;
        }
    }

    private static string Tag(int length) =>
        string.Create(length, 0, static (span, _) =>
        {
            foreach (ref var c in span)
            {
                c = PasswordGenerator.Pick(TagAlphabet);
            }
        });
}
