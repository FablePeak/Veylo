using Veylo.Crypto;
using Veylo.Vault;

namespace Veylo.Text;

public abstract partial class AppText
{
    public abstract string Generator { get; }
    public abstract string GeneratorModeName(GeneratorMode mode);
    public abstract string GeneratorType { get; }
    public abstract string GeneratedValue { get; }
    public abstract string Regenerate { get; }
    public abstract string PinStats(int digits);
    public abstract string CharacterCount(int count);
    public abstract string WordCount(int count);
    public abstract string CrackTime(double seconds);
    public abstract string EnterEmail { get; }
    public abstract string EnterDomain { get; }

    public abstract string Length { get; }
    public abstract string LengthHint { get; }
    public abstract string IncludeCharacters { get; }
    public abstract string MinNumbers { get; }
    public abstract string MinSpecial { get; }
    public abstract string AvoidAmbiguous { get; }
    public abstract string NumberOfWords { get; }
    public abstract string WordsHint { get; }
    public abstract string WordSeparator { get; }
    public abstract string Capitalize { get; }
    public abstract string IncludeNumber { get; }
    public abstract string UsernameType { get; }
    public abstract string UsernameKindName(UsernameKind kind);
    public abstract string Domain { get; }
    public abstract string PlusHint { get; }
    public abstract string CatchAllHint { get; }
    public abstract string PinLengthHint { get; }
    public abstract string AvoidPatterns { get; }
    public abstract string PatternsHint { get; }

    public abstract string KeyType { get; }
    public abstract string Ed25519Hint { get; }
    public abstract string KeyComment { get; }
    public abstract string KeyCommentHint { get; }
    public abstract string PrivateKeyForgotten { get; }
    public abstract string NewKey { get; }
    public abstract string CopyPrivateKey { get; }
    public abstract string CopyPublicKey { get; }
    public abstract string SaveAsSshKey { get; }
    public abstract string DefaultKeyName { get; }
    public abstract string UseGenerated(GeneratorMode mode);

    public abstract string History { get; }
    public abstract string ClearHistory { get; }
    public abstract string ClearHistoryTitle { get; }
    public abstract string ClearHistoryMessage { get; }
    public abstract string HistoryEmptyTitle { get; }
    public abstract string HistoryEmptyHint { get; }
    public abstract string CopyHistoryValue(string time);
}
