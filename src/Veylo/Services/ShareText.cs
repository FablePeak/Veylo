using Veylo.Text;
using Veylo.Vault;

namespace Veylo.Services;

/// <summary>
/// An item's fields as the body of a text Send, for sharing it by link. The one-time code is left out on purpose: its
/// secret in a link would be a standing way past two-step login for whoever keeps it. Empty values are skipped.
/// </summary>
public static class ShareText
{
    public static string Of(VaultItem item, AppText text)
    {
        List<(string Label, string Value)> rows = [];
        // Only a login's user name is one; the other kinds keep their list subtitle there.
        if (item.Kind == ItemKind.Login && item.Username is { Length: > 0 } username)
        {
            rows.Add((text.Label(FieldLabel.Username), username));
        }

        if (item.Password is { Length: > 0 } password) rows.Add((text.Label(FieldLabel.Password), password));
        if (item.Websites is { Count: > 0 } sites)
        {
            rows.Add((text.Label(FieldLabel.Website), string.Join("\n", sites)));
        }

        // Cards, identities and keys have no user name: their labelled rows go instead.
        if (item.Kind != ItemKind.Login)
        {
            rows.AddRange(item.Fields
                .Where(field => field.Value.Length > 0)
                .Select(field => (text.Field(field.Name), field.IsBoolean ? field.Value == "true" ? text.Yes : text.No : field.Value)));
        }

        if (item.Notes is { Length: > 0 } notes) rows.Add((text.Notes, notes));
        return string.Join("\n", rows.Select(row => $"{row.Label}: {row.Value}"));
    }
}
