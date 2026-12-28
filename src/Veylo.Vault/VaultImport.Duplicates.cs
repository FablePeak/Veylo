using System.Security.Cryptography;
using System.Text;
using Veylo.Crypto;

namespace Veylo.Vault;

public static partial class VaultImport
{
    /// <summary>
    /// Says what the target vault holds of an item in a file. It likely has the item already when one of
    /// <paramref name="existing"/> that is not in the Trash has the same type, name, username, website and password. A
    /// login with passkeys is there only when one existing item holds all of them. A file without a password for the
    /// login has nothing new to say about it.
    /// </summary>
    public static Func<ImportedItem, ImportMatch> MatchIn(IEnumerable<VaultItem> existing)
    {
        Dictionary<(int Type, string Name, string Username, string? Host), List<string>> named = [];
        List<(HashSet<string> Ids, string Password)> passkeys = [];
        foreach (var item in existing)
        {
            if (item.IsDeleted)
            {
                continue;
            }

            var login = item.Kind == ItemKind.Login;
            var password = item.Password ?? "";
            var key = (
                (int)item.Kind,
                item.Name.ToUpperInvariant(),
                login ? item.Username ?? "" : "",
                login && item.Websites is [var first, ..] ? Host(first) : null);
            if (named.TryGetValue(key, out var passwords))
            {
                passwords.Add(password);
            }
            else
            {
                named.Add(key, [password]);
            }

            if (item.Passkeys.Count > 0)
            {
                passkeys.Add(([.. item.Passkeys.Select(passkey => CredentialKey(passkey.CredentialId))], password));
            }
        }

        return item =>
        {
            var ids = item.PasskeyCredentialIds;
            if (ids.Count > 0)
            {
                return Compared(item, [.. passkeys
                    .Where(held => ids.All(id => held.Ids.Contains(CredentialKey(id))))
                    .Select(held => held.Password)]);
            }

            return Compared(item, named.GetValueOrDefault((
                item.Type,
                item.Name.ToUpperInvariant(),
                item.Username ?? "",
                item.Website is { } website ? Host(website) : null)) ?? []);
        };
    }

    /// <param name="passwords">Those of the existing items that are the same one but for the password.</param>
    private static ImportMatch Compared(ImportedItem item, IReadOnlyList<string> passwords) =>
        passwords.Count == 0 ? ImportMatch.New
        : item.Password is not { Length: > 0 } password || passwords.Contains(password) ? ImportMatch.Held
        : ImportMatch.OtherPassword;

    /// <summary>
    /// The items that say exactly what an earlier one of the same file says, folder included. Anything that differs,
    /// such as another password, is kept: only the user knows which one is right.
    /// </summary>
    public static IReadOnlyList<ImportedItem> Repeated(IReadOnlyList<ImportedItem> items, IReadOnlyList<string> folders)
    {
        // Hashes, so that no second copy of the passwords stays in memory.
        HashSet<(string? Folder, string Contents)> seen = [];
        List<ImportedItem> repeated = [];
        foreach (var item in items)
        {
            var contents = WireJson.Bytes(item.Json);
            var isNew = seen.Add((
                item.Folder is { } folder ? folders[folder] : null,
                Convert.ToHexString(SHA256.HashData(contents))));
            CryptographicOperations.ZeroMemory(contents);
            if (!isNew)
            {
                repeated.Add(item);
            }
        }

        return repeated;
    }

    /// <summary>A credential id as raw bytes: the same one may be stored as a GUID or as <c>b64.</c> text.</summary>
    private static string CredentialKey(string id) =>
        Convert.ToBase64String(Passkey.RawCredentialId(id) ?? Encoding.UTF8.GetBytes(id));
}
