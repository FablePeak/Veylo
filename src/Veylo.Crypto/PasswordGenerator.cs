using System.Security.Cryptography;
using System.Text.Json.Serialization;

namespace Veylo.Crypto;

/// <summary>Random passwords from the system CSPRNG, with at least one character from every selected class.</summary>
public sealed record PasswordGenerator
{
    public const int MinLength = 5;
    public const int MaxLength = 128;

    private const string Upper = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
    private const string Lower = "abcdefghijklmnopqrstuvwxyz";
    private const string Numbers = "0123456789";
    private const string SymbolSet = "!@#$%^&*-_=+?";
    private const string Ambiguous = "0O1lI";

    public int Length { get; set; } = 20;

    public bool Uppercase { get; set; } = true;

    public bool Lowercase { get; set; } = true;

    public bool Digits { get; set; } = true;

    public bool Symbols { get; set; } = true;

    /// <summary>Drops look-alikes such as 0/O and 1/l/I.</summary>
    public bool AvoidAmbiguous { get; set; } = true;

    /// <summary>At least this many digits, when digits are on.</summary>
    public int MinNumbers { get; set; } = 1;

    /// <summary>At least this many symbols, when symbols are on.</summary>
    public int MinSpecial { get; set; } = 1;

    /// <summary>Entropy in bits, for the strength meter.</summary>
    [JsonIgnore]
    public double EntropyBits =>
        Math.Max(Length, 1) * Math.Log2(Math.Max(Classes().Sum(set => set.Length), 2));

    public string Generate()
    {
        var classes = Classes();
        if (classes.Count == 0)
        {
            classes = [Lower];
        }

        var all = string.Concat(classes);
        var digits = classes.Find(set => set.Contains('2'));
        var symbols = classes.Find(set => set.Contains('!'));

        // Required picks: the minimum digits and symbols, and one from every other class.
        var characters = new List<char>();
        if (digits is not null)
        {
            for (var i = 0; i < Math.Max(MinNumbers, 1); i++)
            {
                characters.Add(Pick(digits));
            }
        }

        if (symbols is not null)
        {
            for (var i = 0; i < Math.Max(MinSpecial, 1); i++)
            {
                characters.Add(Pick(symbols));
            }
        }

        foreach (var set in classes)
        {
            if (set != digits && set != symbols)
            {
                characters.Add(Pick(set));
            }
        }

        var length = Math.Max(Math.Clamp(Length, MinLength, MaxLength), characters.Count);
        while (characters.Count < length)
        {
            characters.Add(Pick(all));
        }

        var result = characters.ToArray();
        RandomNumberGenerator.Shuffle<char>(result);
        return new string(result);
    }

    /// <summary>A uniform integer in 0..&lt;n. <see cref="RandomNumberGenerator.GetInt32(int)"/> rejects, so there is no modulo bias.</summary>
    internal static int Uniform(int n) => RandomNumberGenerator.GetInt32(n);

    internal static char Pick(string set) => set[Uniform(set.Length)];

    private List<string> Classes()
    {
        string[] sets = [Uppercase ? Upper : "", Lowercase ? Lower : "", Digits ? Numbers : "", Symbols ? SymbolSet : ""];
        return
        [
            .. sets
                .Select(set => AvoidAmbiguous ? string.Concat(set.Where(c => !Ambiguous.Contains(c))) : set)
                .Where(set => set.Length > 0),
        ];
    }
}
