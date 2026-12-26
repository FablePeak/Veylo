using Veylo.Services;
using Veylo.Vault;

namespace Veylo.State;

/// <summary>The generator's saved settings, and what it made this session.</summary>
public sealed partial class AppModel
{
    public GeneratorSettings Generator => _settings.Generator;

    /// <summary>The values copied or used, newest first. In memory only, and emptied when a vault locks.</summary>
    public IReadOnlyList<GeneratorHistoryEntry> Generated { get; private set; } = [];

    public void SetGenerator(GeneratorSettings generator)
    {
        if (generator == _settings.Generator) return;
        _settings = _settings with { Generator = generator };
        SaveSettings();
    }

    public void RememberGenerated(string value, GeneratorMode kind, string? site = null) =>
        Generated = GeneratorHistory.Remembering(value, kind, site, _services.Time.GetUtcNow(), Generated);

    public void ClearGeneratorHistory()
    {
        Generated = [];
        Touch();
    }
}
