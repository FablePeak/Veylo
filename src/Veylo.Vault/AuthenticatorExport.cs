using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Veylo.Crypto;

namespace Veylo.Vault;

/// <summary>One account of a Google Authenticator export. The link holds its secret, so neither is printed.</summary>
/// <param name="Issuer">The site, or an empty text.</param>
/// <param name="Name">The account at the site, without the site's name before it.</param>
/// <param name="Link">The <c>otpauth://</c> link that a login keeps.</param>
public sealed record AuthenticatorAccount(string Issuer, string Name, string Link)
{
    /// <summary>What to call it: the site, else the account.</summary>
    public string Title => Issuer.Length > 0 ? Issuer : Name;

    private bool PrintMembers(StringBuilder builder) => false;
}

/// <summary>An account whose codes Veylo cannot make.</summary>
/// <param name="CounterBased">Its codes follow a counter (HOTP), not the time.</param>
public sealed record UnsupportedAccount(string Title, bool CounterBased);

/// <summary>What one QR code of an export holds. A large export is split over several, which share a batch id.</summary>
/// <param name="Index">Which of the QR codes this is, from 0.</param>
/// <param name="Size">How many QR codes the export has.</param>
public sealed record AuthenticatorPart(
    int BatchId, int Index, int Size, IReadOnlyList<AuthenticatorAccount> Accounts, IReadOnlyList<UnsupportedAccount> Unsupported);

/// <summary>
/// Reads the QR codes of Google Authenticator's "Transfer accounts": <c>otpauth-migration://offline?data=…</c>, where
/// the data is a protocol buffer message in Base64.
/// </summary>
public static class AuthenticatorExport
{
    /// <summary>The longest link that Bitwarden's limit of 1,000 encrypted characters has room for.</summary>
    public const int LongestLink = 687;

    private const string Scheme = "otpauth-migration://";

    /// <summary>More QR codes than any export has. A larger number is a damaged code.</summary>
    private const int MaxParts = 1_000;

    public static bool IsExport(string text) => text.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase);

    /// <returns>Null when the text is not an export, or a damaged one.</returns>
    public static AuthenticatorPart? Parse(string text)
    {
        if (!IsExport(text) || Data(text) is not { } data)
        {
            return null;
        }

        try
        {
            return Payload(data);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(data);
        }
    }

    private static byte[]? Data(string text)
    {
        const string name = "data=";
        var query = text.IndexOf('?');
        if (query < 0)
        {
            return null;
        }

        foreach (var pair in text[(query + 1)..].Split('&'))
        {
            if (!pair.StartsWith(name, StringComparison.Ordinal))
            {
                continue;
            }

            // A plus sign that was not escaped may have become a space on the way.
            var encoded = Uri.UnescapeDataString(pair[name.Length..])
                .Replace(' ', '+').Replace('-', '+').Replace('_', '/').TrimEnd('=');
            var data = new byte[encoded.Length];
            var padded = encoded.PadRight((encoded.Length + 3) / 4 * 4, '=');
            if (!Convert.TryFromBase64String(padded, data, out var length))
            {
                CryptographicOperations.ZeroMemory(data);
                return null;
            }

            var exact = data[..length];
            CryptographicOperations.ZeroMemory(data);
            return exact;
        }

        return null;
    }

    private static AuthenticatorPart? Payload(ReadOnlySpan<byte> data)
    {
        List<AuthenticatorAccount> accounts = [];
        List<UnsupportedAccount> unsupported = [];
        var (size, index, batch) = (1, 0, 0);
        var message = new Message(data);
        while (message.Next())
        {
            switch (message.Field)
            {
                case 1 when message.IsBytes:
                    if (!Account(message.Bytes, accounts, unsupported))
                    {
                        return null;
                    }

                    break;
                case 3 when !message.IsBytes:
                    size = Math.Max(1, (int)message.Number);
                    break;
                case 4 when !message.IsBytes:
                    index = (int)message.Number;
                    break;
                case 5 when !message.IsBytes:
                    batch = (int)message.Number;
                    break;
            }
        }

        return message.IsDamaged || size > MaxParts || index < 0 || index >= size || accounts.Count + unsupported.Count == 0
            ? null
            : new AuthenticatorPart(batch, index, size, accounts, unsupported);
    }

    /// <returns>False when the message is damaged.</returns>
    private static bool Account(
        ReadOnlySpan<byte> data, List<AuthenticatorAccount> accounts, List<UnsupportedAccount> unsupported)
    {
        ReadOnlySpan<byte> secret = [];
        var (name, issuer) = ("", "");
        var (algorithm, digits, type) = (0L, 0L, 0L);
        var message = new Message(data);
        while (message.Next())
        {
            switch (message.Field)
            {
                case 1 when message.IsBytes:
                    secret = message.Bytes;
                    break;
                case 2 when message.IsBytes:
                    name = Encoding.UTF8.GetString(message.Bytes).Trim();
                    break;
                case 3 when message.IsBytes:
                    issuer = Encoding.UTF8.GetString(message.Bytes).Trim();
                    break;
                case 4 when !message.IsBytes:
                    algorithm = message.Number;
                    break;
                case 5 when !message.IsBytes:
                    digits = message.Number;
                    break;
                case 6 when !message.IsBytes:
                    type = message.Number;
                    break;
            }
        }

        if (message.IsDamaged)
        {
            return false;
        }

        // The name often repeats the site: "Example:alex@example.com".
        if (name.IndexOf(':') is var colon and > 0
            && (issuer.Length == 0 || string.Equals(name[..colon].Trim(), issuer, StringComparison.OrdinalIgnoreCase)))
        {
            issuer = issuer.Length == 0 ? name[..colon].Trim() : issuer;
            name = name[(colon + 1)..].Trim();
        }

        // Numbers of the message's enumerations; 0 is "not given". Anything unknown would make wrong codes.
        var algorithmName = algorithm switch { 0 or 1 => "SHA1", 2 => "SHA256", 3 => "SHA512", _ => null };
        int? digitCount = digits switch { 0 or 1 => 6, 2 => 8, _ => null };
        if (type != 2 || algorithmName is null || digitCount is not { } count || secret.IsEmpty)
        {
            unsupported.Add(new UnsupportedAccount(issuer.Length > 0 ? issuer : name, CounterBased: type == 1));
            return true;
        }

        accounts.Add(new AuthenticatorAccount(issuer, name, Link(issuer, name, secret, algorithmName, count)));
        return true;
    }

    // Bitwarden refuses a key of more than 1,000 characters once encrypted, and with it the whole import. An accented
    // letter takes up to nine characters in a link, and the site is in it twice. The login keeps both names anyway.
    private static string Link(string issuer, string name, ReadOnlySpan<byte> secret, string algorithm, int digits)
    {
        var link = LinkWith(issuer, name, secret, algorithm, digits);
        return link.Length <= LongestLink ? link : LinkWith("", "", secret, algorithm, digits);
    }

    private static string LinkWith(string issuer, string name, ReadOnlySpan<byte> secret, string algorithm, int digits)
    {
        var site = Uri.EscapeDataString(issuer);
        var link = new StringBuilder("otpauth://totp/");
        if (site.Length > 0)
        {
            link.Append(site).Append(':');
        }

        link.Append(Uri.EscapeDataString(name)).Append("?secret=").Append(Totp.Base32(secret));
        if (site.Length > 0)
        {
            link.Append("&issuer=").Append(site);
        }

        // An export carries no period: the app only makes codes that last 30 seconds.
        return link.Append("&algorithm=").Append(algorithm).Append("&digits=").Append(digits).Append("&period=30").ToString();
    }

    /// <summary>The fields of one protocol buffer message, in order.</summary>
    private ref struct Message(ReadOnlySpan<byte> data)
    {
        private ReadOnlySpan<byte> _rest = data;

        public int Field { get; private set; }

        public bool IsBytes { get; private set; }

        public ReadOnlySpan<byte> Bytes { get; private set; }

        public long Number { get; private set; }

        public bool IsDamaged { get; private set; }

        public bool Next()
        {
            if (_rest.IsEmpty || IsDamaged)
            {
                return false;
            }

            var tag = Varint();
            Field = (int)(tag >> 3);
            Bytes = [];
            Number = 0;
            IsBytes = false;
            switch (tag & 7)
            {
                case 0:
                    Number = (long)Varint();
                    break;
                case 1:
                    Number = Take(8) is { Length: 8 } eight ? BinaryPrimitives.ReadInt64LittleEndian(eight) : 0;
                    break;
                case 2:
                    Bytes = Take(Varint());
                    IsBytes = true;
                    break;
                case 5:
                    Number = Take(4) is { Length: 4 } four ? BinaryPrimitives.ReadInt32LittleEndian(four) : 0;
                    break;
                default:
                    IsDamaged = true;
                    break;
            }

            IsDamaged |= Field == 0;
            return !IsDamaged;
        }

        private ulong Varint()
        {
            ulong value = 0;
            for (var i = 0; i < _rest.Length && i < 10; i++)
            {
                value |= (ulong)(_rest[i] & 0x7f) << (7 * i);
                if (_rest[i] < 0x80)
                {
                    _rest = _rest[(i + 1)..];
                    return value;
                }
            }

            IsDamaged = true;
            return 0;
        }

        private ReadOnlySpan<byte> Take(ulong length)
        {
            if (length > (ulong)_rest.Length)
            {
                IsDamaged = true;
                return [];
            }

            var taken = _rest[..(int)length];
            _rest = _rest[(int)length..];
            return taken;
        }
    }
}
