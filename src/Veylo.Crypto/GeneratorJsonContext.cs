using System.Text.Json.Serialization;

namespace Veylo.Crypto;

/// <summary>Generator settings, with upstream's field names. A field missing from the JSON keeps its default.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PasswordGenerator))]
[JsonSerializable(typeof(PassphraseGenerator))]
[JsonSerializable(typeof(UsernameGenerator))]
[JsonSerializable(typeof(PinGenerator))]
public sealed partial class GeneratorJsonContext : JsonSerializerContext;
