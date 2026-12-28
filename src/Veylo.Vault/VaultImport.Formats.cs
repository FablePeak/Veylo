using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Veylo.Vault;

/// <summary>CSV files and other password managers' exports, mapped as Bitwarden's own importers map them.</summary>
public static partial class VaultImport
{
    /// <summary>The largest list of items that is unpacked from a <c>.1pux</c>.</summary>
    internal const int MaxUnpackedBytes = 64 * 1024 * 1024;

    /// <summary>A new login that holds nothing but the account's name and its one-time codes.</summary>
    public static ImportedItem FromAuthenticator(AuthenticatorAccount account) =>
        new(LoginItem(account.Title, [], account.Name, password: "", totp: account.Link));

    private static JsonObject LoginItem(
        string name, IReadOnlyList<string> addresses, string username, string password, string totp = "", string notes = "",
        bool favorite = false, IReadOnlyList<(string Name, string Value, bool Hidden)>? fields = null)
    {
        var login = new JsonObject { ["username"] = username, ["password"] = password };
        if (totp.Length > 0)
        {
            login["totp"] = totp;
        }

        var uris = addresses.Select(site => site.Trim()).Where(site => site.Length > 0).ToArray();
        if (uris.Length > 0)
        {
            login["uris"] = new JsonArray([.. uris.Select(site => (JsonNode)new JsonObject { ["uri"] = site, ["match"] = null })]);
        }

        var item = new JsonObject
        {
            ["type"] = (int)CipherKind.Login,
            ["name"] = name.Length == 0 ? Host(uris.FirstOrDefault() ?? "") ?? "--" : name,
            ["login"] = login,
            ["favorite"] = favorite,
            ["reprompt"] = 0,
        };
        if (notes.Length > 0)
        {
            item["notes"] = notes;
        }

        if (fields is { Count: > 0 })
        {
            item["fields"] = new JsonArray([.. fields.Select(field => (JsonNode)Field(field.Name, field.Value, field.Hidden))]);
        }

        return item;
    }

    private static JsonObject Field(string name, string value, bool hidden) => new()
    {
        ["name"] = name,
        ["value"] = value,
        ["type"] = (int)(hidden ? CustomFieldKind.Hidden : CustomFieldKind.Text),
        ["linkedId"] = null,
    };

    private static JsonObject NoteItem(string name, string notes, bool favorite = false) => new()
    {
        ["type"] = (int)CipherKind.SecureNote,
        ["name"] = name.Length == 0 ? "--" : name,
        ["notes"] = notes,
        ["secureNote"] = new JsonObject { ["type"] = 0 },
        ["favorite"] = favorite,
        ["reprompt"] = 0,
    };

    /// <summary>The folders of a file, in the order they come up.</summary>
    private sealed class FolderNames
    {
        private readonly Dictionary<string, int> _known = [with(StringComparer.Ordinal)];

        public List<string> Names { get; } = [];

        /// <summary>The folder with this name, added when it is new; null for no name.</summary>
        public int? Find(string name)
        {
            name = name.Trim();
            if (name.Length == 0)
            {
                return null;
            }

            if (_known.TryAdd(name, Names.Count))
            {
                Names.Add(name);
            }

            return _known[name];
        }
    }

    /// <summary>A row with its number in the file: the header is row 1.</summary>
    private readonly record struct Row(int Number, IReadOnlyList<string> Cells);

    /// <summary>A CSV file, known by its header. The rows are read once, one after the other.</summary>
    private sealed record Table(IReadOnlyList<string> Header, IEnumerable<Row> Rows)
    {
        public bool Has(params ReadOnlySpan<string> names)
        {
            foreach (var name in names)
            {
                if (!Header.Contains(name))
                {
                    return false;
                }
            }

            return true;
        }

        public string Value(Row row, string name)
        {
            for (var i = 0; i < Header.Count; i++)
            {
                if (Header[i] == name)
                {
                    return i < row.Cells.Count ? row.Cells[i] : "";
                }
            }

            return "";
        }
    }

    private static ImportPreview FromCsv(string text)
    {
        var header = Csv.Rows(text).Take(2).ToList();
        if (header.Count <= 1)
        {
            throw new ImportException(ImportError.Empty);
        }

        var table = new Table(
            [.. header[0].Select(name => name.Trim().ToLowerInvariant())],
            Csv.Rows(text).Index().Skip(1).Where(row => !row.Item.All(string.IsNullOrWhiteSpace))
                .Select(row => new Row(row.Index + 1, row.Item)));

        // Other password managers first: some of their headers also contain the browsers' columns.
        if (!table.Has("login_uri") && OtherCsv(table) is { } other)
        {
            return other.Items.Count > 0 ? other : throw new ImportException(ImportError.Empty);
        }

        var folders = new FolderNames();
        List<ImportedItem> items = [];
        List<ImportProblem> problems = [];
        ImportFormat format;
        if (table.Has("login_uri", "type", "name"))
        {
            format = ImportFormat.BitwardenCsv;
            foreach (var row in table.Rows)
            {
                string Value(string name) => table.Value(row, name);
                var type = Value("type").ToLowerInvariant();
                JsonObject item;
                switch (type)
                {
                    case "login" or "":
                        item = LoginItem(
                            Value("name"), Value("login_uri").Split(','), Value("login_username"), Value("login_password"),
                            Value("login_totp"), Value("notes"));
                        break;
                    case "note":
                        item = NoteItem(Value("name"), Value("notes"));
                        break;
                    default:
                        problems.Add(new ImportProblem.UnsupportedRow(row.Number, type));
                        continue;
                }

                item["favorite"] = Value("favorite") == "1";
                item["reprompt"] = Whole(Value("reprompt"));
                var fields = new JsonArray();
                foreach (var line in Value("fields").Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (line.IndexOf(':', StringComparison.Ordinal) is var colon and >= 0)
                    {
                        fields.Add((JsonNode)Field(line[..colon].Trim(), line[(colon + 1)..].Trim(), hidden: false));
                    }
                    else if (fields is [.., JsonObject last])
                    {
                        // The next line of a value that has several.
                        last["value"] = $"{last["value"].Text()}\n{line.Trim()}";
                    }
                }

                if (fields.Count > 0)
                {
                    item["fields"] = fields;
                }

                // Organization files have "collections", a list of names; the first one groups the item.
                var folder = table.Has("folder")
                    ? Value("folder")
                    : Value("collections").Split(',', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
                items.Add(new ImportedItem(item, folders.Find(folder)));
            }
        }
        else if (table.Has("title", "url", "username", "password"))
        {
            format = ImportFormat.SafariCsv; // Apple Passwords and Safari: Title,URL,Username,Password,Notes,OTPAuth
            items.AddRange(table.Rows.Select(row => new ImportedItem(LoginItem(
                table.Value(row, "title"), [table.Value(row, "url")], table.Value(row, "username"),
                table.Value(row, "password"), table.Value(row, "otpauth"), table.Value(row, "notes")))));
        }
        else if ((table.Has("httprealm") || table.Has("formactionorigin")) && table.Has("url"))
        {
            format = ImportFormat.FirefoxCsv; // url,username,password,httpRealm,formActionOrigin,guid,…
            foreach (var row in table.Rows)
            {
                var url = table.Value(row, "url");
                // Firefox's own entries.
                if (!url.StartsWith("chrome://", StringComparison.Ordinal))
                {
                    items.Add(new ImportedItem(LoginItem(
                        Host(url) ?? url, [url], table.Value(row, "username"), table.Value(row, "password"))));
                }
            }
        }
        else if (table.Has("name", "url", "username", "password"))
        {
            format = ImportFormat.ChromeCsv; // Chrome, Edge, Brave, Opera, Vivaldi: name,url,username,password,note
            foreach (var row in table.Rows)
            {
                var note = table.Value(row, "note");
                items.Add(new ImportedItem(LoginItem(
                    table.Value(row, "name"), [table.Value(row, "url")], table.Value(row, "username"),
                    table.Value(row, "password"), notes: note.Length == 0 ? table.Value(row, "notes") : note)));
            }
        }
        else
        {
            throw new ImportException(ImportError.Unsupported);
        }

        if (items.Count == 0)
        {
            throw new ImportException(problems.Count == 0 ? ImportError.Empty : ImportError.Unsupported);
        }

        return new ImportPreview(format, folders.Names, items, problems);
    }

    /// <summary>The formats of other password managers; null when the header is not one of them.</summary>
    private static ImportPreview? OtherCsv(Table table)
    {
        var folders = new FolderNames();
        List<ImportedItem> items = [];
        ImportFormat format;
        if (table.Has("url", "username", "password", "extra", "name", "grouping"))
        {
            format = ImportFormat.LastPassCsv; // url,username,password,totp,extra,name,grouping,fav
            foreach (var row in table.Rows)
            {
                string Value(string name) => table.Value(row, name);
                var folder = folders.Find(Value("grouping"));
                var item = Value("url") == "http://sn"
                    ? NoteItem(Value("name"), Value("extra"), Value("fav") == "1")
                    : LoginItem(
                        Value("name"), [Value("url")], Value("username"), Value("password"), Value("totp"), Value("extra"),
                        Value("fav") == "1");
                items.Add(new ImportedItem(item, folder));
            }
        }
        else if (table.Has("group", "title", "username", "password", "url", "notes"))
        {
            // KeePassXC, which is not supported yet.
            throw new ImportException(ImportError.KeePass);
        }
        else if (table.Has("type", "name", "url", "email", "username", "password", "note", "totp", "vault"))
        {
            format = ImportFormat.ProtonPassCsv; // type,name,url,email,username,password,note,totp,createTime,modifyTime,vault
            foreach (var row in table.Rows)
            {
                string Value(string name) => table.Value(row, name);
                var folder = folders.Find(Value("vault"));
                if (Value("type").ToLowerInvariant() == "note")
                {
                    items.Add(new ImportedItem(NoteItem(Value("name"), Value("note")), folder));
                    continue;
                }

                var (username, email) = (Value("username"), Value("email"));
                List<(string, string, bool)> extra = [];
                if (username.Length > 0 && email.Length > 0)
                {
                    extra.Add(("Email", email, false));
                }

                items.Add(new ImportedItem(
                    LoginItem(
                        Value("name"), [Value("url")], username.Length > 0 ? username : email, Value("password"),
                        Value("totp"), Value("note"), fields: extra),
                    folder));
            }
        }
        else if (table.Has("username", "username2", "title", "password", "note", "url", "category"))
        {
            format = ImportFormat.DashlaneCsv; // username,username2,username3,title,password,note,url,category,otpSecret
            foreach (var row in table.Rows)
            {
                string Value(string name) => table.Value(row, name);
                List<(string, string, bool)> extra = [];
                foreach (var other in (ReadOnlySpan<string>)["username2", "username3"])
                {
                    if (Value(other).Length > 0)
                    {
                        extra.Add(("Username", Value(other), false));
                    }
                }

                items.Add(new ImportedItem(
                    LoginItem(
                        Value("title"), [Value("url")], Value("username"), Value("password"), Value("otpsecret"),
                        Value("note"), fields: extra),
                    folders.Find(Value("category"))));
            }
        }
        else if (table.Has("title", "url", "username", "password") && (table.Has("archived") || table.Has("tags")))
        {
            format = ImportFormat.OnePasswordCsv; // Title,Url,Username,Password,OTPAuth,Favorite,Archived,Tags,Notes
            items.AddRange(table.Rows.Where(row => !IsFlag(table.Value(row, "archived"))).Select(row => new ImportedItem(LoginItem(
                table.Value(row, "title"), [table.Value(row, "url")], table.Value(row, "username"),
                table.Value(row, "password"), table.Value(row, "otpauth"), table.Value(row, "notes"),
                IsFlag(table.Value(row, "favorite"))))));
        }
        else
        {
            return null;
        }

        return new ImportPreview(format, folders.Names, items, []);
    }

    // 1Password .1pux: a zip file with the items in export.data

    private static ImportPreview OnePux(byte[] data)
    {
        var json = Unpacked(data);
        try
        {
            using var document = WireJson.ParseDocument(json) ?? throw new ImportException(ImportError.Unsupported);
            return OnePux(document.RootElement);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(json);
        }
    }

    private static ImportPreview OnePux(JsonElement root)
    {
        var folders = new FolderNames();
        List<ImportedItem> items = [];
        List<ImportProblem> problems = [];
        var index = 0;
        foreach (var account in root.Entries("accounts"))
        {
            foreach (var vault in account.Entries("vaults"))
            {
                var vaultName = vault.Field("attrs")?.Field("name").Text() ?? "";
                foreach (var raw in vault.Entries("items").Select(WireJson.Object))
                {
                    index++;
                    if (raw["state"].Text() == "archived")
                    {
                        continue;
                    }

                    if (OnePuxItem(raw) is not { } item)
                    {
                        problems.Add(new ImportProblem.UnknownType(index));
                        continue;
                    }

                    items.Add(new ImportedItem(item, folders.Find(vaultName)));
                }
            }
        }

        if (items.Count == 0)
        {
            throw new ImportException(problems.Count == 0 ? ImportError.Empty : ImportError.Unsupported);
        }

        // One vault (the usual "Personal") needs no folder.
        if (folders.Names.Count == 1)
        {
            foreach (var item in items)
            {
                item.Folder = null;
            }

            return new ImportPreview(ImportFormat.OnePassword1Pux, [], items, problems);
        }

        return new ImportPreview(ImportFormat.OnePassword1Pux, folders.Names, items, problems);
    }

    /// <summary>Null for an item of another category that has nothing to keep.</summary>
    private static JsonObject? OnePuxItem(JsonObject raw)
    {
        var overview = raw["overview"] as JsonObject ?? [];
        var details = raw["details"] as JsonObject ?? [];
        var title = overview["title"].Text() ?? "";
        var notes = details["notesPlain"].Text() ?? "";
        var favorite = (raw["favIndex"].Number() ?? 0) > 0;
        var (username, password, totp) = ("", "", "");
        foreach (var field in details["loginFields"].Objects())
        {
            switch (field["designation"].Text())
            {
                case "username":
                    username = field["value"].Text() ?? "";
                    break;
                case "password":
                    password = field["value"].Text() ?? "";
                    break;
            }
        }

        List<(string Name, string Value, bool Hidden)> extra = [];
        foreach (var section in details["sections"].Objects())
        {
            foreach (var field in section["fields"].Objects())
            {
                var value = field["value"] as JsonObject ?? [];
                if (value["totp"].Text() is { Length: > 0 } code)
                {
                    if (totp.Length == 0) totp = code;
                    else extra.Add((field["title"].Text() ?? "One-time password", code, true));
                    continue;
                }

                foreach (var (kind, found) in value)
                {
                    if (OnePuxValue(kind, found) is { Length: > 0 } text)
                    {
                        extra.Add((field["title"].Text() ?? "", text, kind is "concealed" or "creditCardNumber" or "sshKey"));
                        break;
                    }
                }
            }
        }

        // Items of the Password category.
        if (password.Length == 0 && details["password"].Text() is { } only)
        {
            password = only;
        }

        var urls = overview["urls"].Objects().Select(url => url["url"].Text()).OfType<string>().ToList();
        switch (raw["categoryUuid"].Text())
        {
            case "001" or "005": // Login, Password
                if (urls.Count == 0) urls.Add(overview["url"].Text() ?? "");
                return LoginItem(title, urls, username, password, totp, notes, favorite, extra);
            case "003": // Secure Note
                break;
            default:
                if (extra.Count == 0 && notes.Length == 0 && totp.Length == 0 && password.Length == 0)
                {
                    return null;
                }

                break;
        }

        // Keep concealed values in hidden fields, even for categories that become secure notes.
        if (password.Length > 0) extra.Add(("Password", password, true));
        if (totp.Length > 0) extra.Add(("One-time password", totp, true));
        var note = NoteItem(title, notes, favorite);
        if (extra.Count > 0)
        {
            note["fields"] = new JsonArray([.. extra.Select(field => (JsonNode)Field(field.Name, field.Value, field.Hidden))]);
        }

        return note;
    }

    /// <summary>The value of a field as text. A kind that is not known is kept when it has any.</summary>
    private static string? OnePuxValue(string kind, JsonNode? value) => (kind, value) switch
    {
        // Seconds since 1970, at noon or midnight UTC of the day.
        ("date", _) when value.Number() is { } seconds =>
            DateTimeOffset.FromUnixTimeSeconds(seconds).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        // 202812 is December 2028.
        ("monthYear", _) => value.Number() is { } month and > 0
            ? FormattableString.Invariant($"{month / 100:0000}-{month % 100:00}")
            : null,
        // They only name another item or an attached document.
        ("file" or "reference", _) => null,
        ("email", JsonObject email) => email["email_address"].Text(),
        ("sshKey", JsonObject ssh) => ssh["privateKey"].Text(),
        (_, JsonObject parts) => string.Join(", ", parts.Select(part => part.Value.Text()).Where(part => !string.IsNullOrWhiteSpace(part))),
        (_, JsonValue) => value.Text() ?? value.ToJsonString(),
        _ => null,
    };

    /// <summary><c>export.data</c> of the zip file, held in memory. Nothing is written to disk.</summary>
    private static byte[] Unpacked(byte[] data)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(data, writable: false), ZipArchiveMode.Read);
            var entry = zip.GetEntry("export.data") ?? throw new ImportException(ImportError.Unsupported);
            if (entry.Length > MaxUnpackedBytes)
            {
                throw new ImportException(ImportError.TooLarge);
            }

            // The size the file declares is not trusted: no more than that is read, and it must be all of it.
            var result = new byte[entry.Length];
            using var stream = entry.Open();
            var read = stream.ReadAtLeast(result, result.Length, throwOnEndOfStream: false);
            return read == result.Length && stream.ReadByte() < 0 ? result : throw new ImportException(ImportError.Unsupported);
        }
        catch (InvalidDataException)
        {
            throw new ImportException(ImportError.Unsupported);
        }
    }
}
