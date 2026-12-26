using System.Text.Json;

namespace Veylo.Vault;

/// <summary>The outer JSON of a V2 <c>SealedCipherBlob</c>, as a cipher's <c>data</c> holds it.</summary>
public static class SealedBlobFormat
{
    /// <summary>
    /// True when <paramref name="data"/> is a supported sealed blob:
    /// <c>{"format_version":1,"wrapped_cek":…,"envelope":…}</c>.
    /// </summary>
    public static bool IsSealedBlob(string? data)
    {
        if (data is null || !data.AsSpan().TrimStart().StartsWith("{"))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(data);
            var root = document.RootElement;
            return root.TryGetProperty("format_version", out var version)
                && version.ValueKind == JsonValueKind.Number && version.TryGetInt32(out var number) && number == 1
                && root.TryGetProperty("wrapped_cek", out var key) && key.ValueKind == JsonValueKind.String
                && root.TryGetProperty("envelope", out var envelope) && envelope.ValueKind == JsonValueKind.String;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
