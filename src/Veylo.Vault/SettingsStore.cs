using System.Text.Json;

namespace Veylo.Vault;

/// <summary>Settings of the app as a whole, in <c>settings.json</c>. Nothing secret.</summary>
public sealed record AppSettings
{
    /// <summary>The identifier of this computer, created once.</summary>
    public required string DeviceIdentifier { get; init; }

    /// <summary>Added CA certificates (public), as PEM or DER data.</summary>
    public IReadOnlyList<byte[]> TrustedCertificates { get; init; } = [];

    /// <summary>"en" or "vi"; null follows Windows.</summary>
    public string? Language { get; init; }

    public bool WebsiteIcons { get; init; } = true;
}

/// <summary>Reads and writes <see cref="AppSettings"/> in the data folder.</summary>
public sealed class SettingsStore(string dataFolder)
{
    private readonly string _path = Path.Combine(dataFolder, "settings.json");

    /// <summary>The saved settings. The first call creates the device identifier and saves it.</summary>
    public AppSettings Load()
    {
        SettingsFile? file = null;
        try
        {
            if (File.Exists(_path))
            {
                file = JsonSerializer.Deserialize(File.ReadAllBytes(_path), StoreJsonContext.Default.SettingsFile);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            // Unreadable settings are replaced by the defaults.
        }

        var settings = new AppSettings
        {
            DeviceIdentifier = file?.DeviceIdentifier ?? Connection.NewDeviceIdentifier(),
            TrustedCertificates = file?.TrustedCertificates ?? [],
            Language = file?.Language,
            WebsiteIcons = file?.WebsiteIcons ?? true,
        };
        if (file?.DeviceIdentifier is null)
        {
            Save(settings);
        }

        return settings;
    }

    /// <summary>Keeps the settings; a failure leaves the previous file and is reported, not thrown.</summary>
    public bool Save(AppSettings settings)
    {
        var file = new SettingsFile(
            settings.DeviceIdentifier, [.. settings.TrustedCertificates], settings.Language, settings.WebsiteIcons);
        try
        {
            Directory.CreateDirectory(dataFolder);
            AtomicFile.Write(_path, JsonSerializer.SerializeToUtf8Bytes(file, StoreJsonContext.Default.SettingsFile));
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}

internal sealed record SettingsFile(string? DeviceIdentifier, byte[][]? TrustedCertificates, string? Language, bool? WebsiteIcons);
