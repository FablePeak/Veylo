using System.Security.Cryptography;
using AwAUI.Mvvm;
using Veylo.Crypto;
using Veylo.State;
using Veylo.Vault;

namespace Veylo.ViewModels;

/// <summary>
/// The generator: the value it shows and its options. The options are saved. The value and an SSH key live only as
/// long as this does.
/// </summary>
public sealed class GeneratorViewModel : ObservableObject, IDisposable
{
    /// <summary>A guess is taken to cost an attacker this many tries a second.</summary>
    const double GuessesPerSecond = 1e10;

    readonly AppModel _app;
    GeneratorSettings _settings;
    byte[]? _seed;
    string _comment = "";

    /// <param name="modes">What a form offers, or null for everything, as the generator page does.</param>
    public GeneratorViewModel(AppModel app, IReadOnlyList<GeneratorMode>? modes = null)
    {
        _app = app;
        _settings = app.Generator;
        Modes = modes ?? Enum.GetValues<GeneratorMode>();
        if (!Modes.Contains(_settings.Mode)) _settings = _settings with { Mode = Modes[0] };
        if (_settings.Username.Email.Length == 0 && app.Sources is [var first, ..])
        {
            _settings = _settings with { Username = _settings.Username with { Email = first.Account.Email } };
        }

        Make();
    }

    public int Revision { get; private set; }

    public IReadOnlyList<GeneratorMode> Modes { get; }

    public GeneratorMode Mode => _settings.Mode;

    public GeneratorSettings Settings => _settings;

    /// <summary>The generated value; empty for a username that is still missing its email or domain, or an SSH key.</summary>
    public string Value { get; private set; } = "";

    public SshKeyPair? Key { get; private set; }

    public string Comment
    {
        get => _comment;
        set
        {
            if (_comment == value || _seed is null) return;
            _comment = value;
            // The same key, with the new comment.
            Key = SshKeyPair.Ed25519(_seed, value);
            Touch();
        }
    }

    public void SetMode(GeneratorMode mode)
    {
        if (mode == Mode || !Modes.Contains(mode)) return;
        _settings = _settings with { Mode = mode };
        Forget();
        Save();
        Make();
        Touch();
    }

    /// <summary>Takes changed options and makes a value that follows them.</summary>
    public void Change(GeneratorSettings settings)
    {
        if (settings == _settings) return;
        _settings = settings;
        Save();
        Make();
        Touch();
    }

    public void Regenerate()
    {
        Forget();
        Make();
        Touch();
    }

    /// <summary>The entropy of what the options make, or null for a user name, which is no secret.</summary>
    public double? Bits => Mode switch
    {
        GeneratorMode.Password => _settings.Password.EntropyBits,
        GeneratorMode.Passphrase => _settings.Passphrase.EntropyBits,
        GeneratorMode.Pin => Math.Log2(_settings.Pin.Combinations),
        GeneratorMode.Username or GeneratorMode.SshKey => null,
        _ => null,
    };

    /// <summary>How long guessing half of all values takes.</summary>
    public double? CrackSeconds => Bits is { } bits ? Math.Pow(2, bits - 1) / GuessesPerSecond : null;

    /// <summary>Puts the value into the history, after it was copied or used.</summary>
    public void Remember()
    {
        _app.RememberGenerated(Value, Mode);
        Touch();
    }

    public void ClearHistory()
    {
        _app.ClearGeneratorHistory();
        Touch();
    }

    public void Dispose() => Forget();

    void Make()
    {
        var mode = Mode;
        if (mode == GeneratorMode.SshKey)
        {
            Value = "";
            _seed ??= SshKeyPair.NewEd25519Seed();
            Key = SshKeyPair.Ed25519(_seed, _comment);
            return;
        }

        Value = mode switch
        {
            GeneratorMode.Password => _settings.Password.Generate(),
            GeneratorMode.Passphrase => _settings.Passphrase.Generate(),
            GeneratorMode.Username => _settings.Username.Generate() ?? "",
            GeneratorMode.Pin => _settings.Pin.Generate(),
            _ => "",
        };
    }

    void Forget()
    {
        if (_seed is not null) CryptographicOperations.ZeroMemory(_seed);
        _seed = null;
        Key = null;
        Value = "";
    }

    void Save() => _app.SetGenerator(_settings);

    void Touch()
    {
        Revision++;
        RaisePropertyChanged(nameof(Revision));
    }
}
