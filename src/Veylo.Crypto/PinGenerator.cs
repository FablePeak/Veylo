using System.Text.Json.Serialization;

namespace Veylo.Crypto;

/// <summary>Numeric PINs (device unlock, cards, door codes). Digits only, from the same CSPRNG as passwords.</summary>
public sealed record PinGenerator
{
    public const int MinLength = 4;
    public const int MaxLength = 16;

    public int Length { get; set; } = 6;

    /// <summary>Rejects PINs people guess first: a digit three times in a row (777) or a run of three (123, 987).</summary>
    public bool AvoidPatterns { get; set; } = true;

    /// <summary>Every possible PIN of this length (an upper bound when patterns are avoided).</summary>
    [JsonIgnore]
    public double Combinations => Math.Pow(10, Math.Clamp(Length, MinLength, MaxLength));

    public string Generate()
    {
        var digits = new int[Math.Clamp(Length, MinLength, MaxLength)];
        while (true)
        {
            for (var i = 0; i < digits.Length; i++)
            {
                digits[i] = PasswordGenerator.Uniform(10);
            }

            if (!AvoidPatterns || !HasPattern(digits))
            {
                return string.Concat(digits.Select(d => (char)('0' + d)));
            }
        }
    }

    /// <summary>Three in a row of the same digit, or three ascending or descending by one.</summary>
    internal static bool HasPattern(ReadOnlySpan<int> digits)
    {
        for (var i = 2; i < digits.Length; i++)
        {
            int a = digits[i - 2], b = digits[i - 1], c = digits[i];
            if ((a == b && b == c) || (b - a == c - b && Math.Abs(b - a) == 1))
            {
                return true;
            }
        }

        return false;
    }
}
