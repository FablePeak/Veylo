using System.Text;
using Veylo.Crypto;

namespace Veylo.Vault;

public static partial class VaultImport
{
    /// <summary>
    /// Says which items of a file the target vault likely holds already: the same type, name, username and website as
    /// an item of <paramref name="existing"/> that is not in the Trash. A login with passkeys is a duplicate only when
    /// one existing item holds all of them.
    /// </summary>
    public static Func<ImportedItem, bool> DuplicateOf(IEnumerable<VaultItem> existing)
    {
        HashSet<(int Type, string Name, string Username, string? Host)> named = [];
        List<HashSet<string>> passkeys = [];
        foreach (var item in existing)
        {
            if (item.IsDeleted)
            {
                continue;
            }

            var login = item.Kind == ItemKind.Login;
            named.Add((
                (int)item.Kind,
                item.Name.ToUpperInvariant(),
                login ? item.Username ?? "" : "",
                login && item.Websites is [var first, ..] ? Host(first) : null));
            if (item.Passkeys.Count > 0)
            {
                passkeys.Add([.. item.Passkeys.Select(passkey => CredentialKey(passkey.CredentialId))]);
            }
        }

        return item =>
        {
            var ids = item.PasskeyCredentialIds;
            if (ids.Count > 0)
            {
                return passkeys.Any(held => ids.All(id => held.Contains(CredentialKey(id))));
            }

            return named.Contains((
                item.Type,
                item.Name.ToUpperInvariant(),
                item.Username ?? "",
                item.Website is { } website ? Host(website) : null));
        };
    }

    /// <summary>A credential id as raw bytes: the same one may be stored as a GUID or as <c>b64.</c> text.</summary>
    private static string CredentialKey(string id) =>
        Convert.ToBase64String(Passkey.RawCredentialId(id) ?? Encoding.UTF8.GetBytes(id));
}
