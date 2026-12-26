using Veylo.Crypto;
using Veylo.Vault;

namespace Veylo.Text;

public sealed partial class EnglishText
{
    public override string Generator => "Generator";
    public override string GeneratorModeName(GeneratorMode mode) => mode switch
    {
        GeneratorMode.Password => "Password",
        GeneratorMode.Passphrase => "Passphrase",
        GeneratorMode.Username => "Username",
        GeneratorMode.Pin => "PIN",
        GeneratorMode.SshKey => "SSH key",
        _ => "",
    };
    public override string GeneratorType => "Kind of value";
    public override string GeneratedValue => "Generated value";
    public override string Regenerate => "Regenerate";
    public override string PinStats(int digits) => $"{digits} digits · Best where wrong guesses lock you out";
    public override string CharacterCount(int count) => $"{count} characters";
    public override string WordCount(int count) => $"{count} words";
    public override string CrackTime(double seconds) => seconds switch
    {
        < 1 => "cracked instantly",
        < 3600 => "minutes to crack",
        < 86400 => "hours to crack",
        < 86400d * 365 => "days to crack",
        < 86400d * 365 * 1000 => "years to crack",
        _ => "centuries to crack",
    };
    public override string EnterEmail => "Enter your email address below.";
    public override string EnterDomain => "Enter your catch-all domain below.";

    public override string Length => "Length";
    public override string LengthHint => "Value must be between 5 and 128.";
    public override string IncludeCharacters => "Include";
    public override string MinNumbers => "Minimum numbers";
    public override string MinSpecial => "Minimum special";
    public override string AvoidAmbiguous => "Avoid ambiguous characters";
    public override string NumberOfWords => "Number of words";
    public override string WordsHint => "Value must be between 3 and 20. Use 6 words or more to generate a strong passphrase.";
    public override string WordSeparator => "Word separator";
    public override string Capitalize => "Capitalize";
    public override string IncludeNumber => "Include number";
    public override string UsernameType => "Type";
    public override string UsernameKindName(UsernameKind kind) => kind switch
    {
        UsernameKind.RandomWord => "Random word",
        UsernameKind.PlusAddressed => "Plus-addressed email",
        UsernameKind.CatchAll => "Catch-all email",
        _ => "",
    };
    public override string Domain => "Domain";
    public override string PlusHint => "Adds a random tag, e.g. you+k3x9q2ma@example.com, so you can tell who shared your address.";
    public override string CatchAllHint => "A random address at a domain that accepts any mailbox.";
    public override string PinLengthHint => "Value must be between 4 and 16. Most cards and phones use 4 to 6 digits.";
    public override string AvoidPatterns => "Avoid easy patterns";
    public override string PatternsHint => "Skips runs people try first, such as 123, 987 or 777.";

    public override string KeyType => "Key type";
    public override string Ed25519Hint => "Short, fast and accepted by GitHub, GitLab and OpenSSH servers.";
    public override string KeyComment => "Comment";
    public override string KeyCommentHint => "Added to the end of the public key so you can tell your keys apart. Changing it keeps the same key.";
    public override string PrivateKeyForgotten => "The private key stays hidden. It is forgotten when you leave this page unless you save it to your vault.";
    public override string NewKey => "New key";
    public override string CopyPrivateKey => "Copy private key";
    public override string CopyPublicKey => "Copy public key";
    public override string SaveAsSshKey => "Save as SSH key…";
    public override string DefaultKeyName => "SSH Key";
    public override string UseGenerated(GeneratorMode mode) => $"Use {GeneratorModeName(mode).ToLowerInvariant().Replace("pin", "PIN")}";

    public override string History => "History";
    public override string ClearHistory => "Clear history";
    public override string ClearHistoryTitle => "Clear generator history?";
    public override string ClearHistoryMessage => "The values listed here are forgotten. Items you saved are not affected.";
    public override string HistoryEmptyTitle => "Nothing yet";
    public override string HistoryEmptyHint => "Values you copy or use appear here until the vault locks.";
    public override string CopyHistoryValue(string time) => $"Copy the value made at {time}";
}
