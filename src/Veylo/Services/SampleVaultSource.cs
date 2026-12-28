using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Veylo.Crypto;
using Veylo.Sessions;
using Veylo.Vault;

namespace Veylo.Services;

/// <summary>
/// Made-up vault contents for the demo mode. Nothing here is a real secret. The items are encrypted with a key made at
/// start and read back with the real decoder, and changes go through the real editor, so that the demo behaves as an
/// account does. Large files use encrypted temporary storage. There is no server or shared vault.
/// </summary>
public sealed class SampleVaultSource : IVaultSource
{
    static readonly string[] Sites =
        ["example.com", "example.net", "example.org", "mail.example.com", "shop.example.net", "intranet.example.org"];

    static readonly string[] Names =
        ["Mail", "Bank", "Payroll", "Forum", "VPN", "Cloud console", "Wiki", "Ticket system", "Shop", "Hộp thư công ty"];

    readonly TimeProvider _time;
    readonly SymmetricKeyPair _key = SymmetricKeyPair.FromCombined(RandomNumberGenerator.GetBytes(64));
    readonly List<JsonObject> _ciphers = [];
    readonly List<(string Id, string Name)> _folders = [];
    readonly Dictionary<string, byte[]> _files = [with(comparer: StringComparer.Ordinal)];
    readonly Dictionary<string, StagedFile> _staged = [with(StringComparer.Ordinal)];
    readonly List<JsonObject> _sends = [];
    int _next;

    public SampleVaultSource(TimeProvider time, int logins = 40)
    {
        _time = time;
        var now = time.GetUtcNow();
        Account = new SavedAccount
        {
            Id = "demo",
            Email = "alex@example.com",
            Environment = ServerEnvironment.Us,
            Kdf = new KdfConfig.Pbkdf2(600_000),
            ProtectedUserKey = "",
            AddedAt = now,
        };
        LastSynced = now;
        _folders.Add(("work", "Work"));
        _folders.Add(("work-servers", "Work/Servers"));

        for (var i = 0; i < logins; i++)
        {
            var name = i < Names.Length ? Names[i] : $"{Names[i % Names.Length]} {i / Names.Length + 1}";
            var host = Sites[i % Sites.Length];
            Seed($"login-{i}", CipherKind.Login, now.AddDays(-i), new CipherEdit
            {
                Name = name,
                Username = i % 2 == 0 ? "alex" : "alex.example",
                Password = $"made-up-password-{i}",
                Uris = [$"https://{host}/"],
                Totp = i % 4 == 0 ? "JBSWY3DPEHPK3PXP" : null,
                Favorite = i % 7 == 0,
                Folder = new FolderChoice(i % 3 == 0 ? "work" : i % 3 == 1 ? "work-servers" : null),
            });
        }

        Seed("note", CipherKind.SecureNote, now, new CipherEdit
        {
            Name = "Office door",
            Notes = "Ask the front desk for a visitor badge.",
        });
        Seed("card", CipherKind.Card, now, new CipherEdit
        {
            Name = "Company card",
            Properties = new Dictionary<string, string>
            {
                ["cardholderName"] = "Alex Example",
                ["brand"] = "Visa",
                ["number"] = "4111111111111111",
                ["expMonth"] = "8",
                ["expYear"] = "2030",
                ["code"] = "000",
            },
        });
        Seed("server", CipherKind.Login, now, new CipherEdit
        {
            Name = "Build server",
            Username = "deploy",
            Password = "made-up-password-server",
            Uris = ["ssh://deploy@build.example.org:2222"],
        });
        Seed("old", CipherKind.Login, now, new CipherEdit { Name = "Old portal" });
        Cipher("old")["deletedDate"] = Stamp(now.AddDays(-3));
        Attach("note", "visitor-map.txt", "Front desk, then the second door on the left.\n"u8.ToArray());
        _sends.Add(SendEntry("send-wifi", new SendDraft(
            "Guest Wi-Fi", new SendContent.TextSend("made-up-guest-network", Hidden: true), now.AddDays(7)).Seal(_key)));
        Load(changed: null);
    }

    public SavedAccount Account { get; }

    public IReadOnlyList<VaultItem> Items { get; private set; } = [];

    public IReadOnlyList<Grouping> Folders { get; private set; } = [];

    public IReadOnlyList<Grouping> Organizations => [];

    public IReadOnlyList<SendItem> Sends { get; private set; } = [];

    public int HiddenCount => 0;

    public DateTimeOffset? LastSynced { get; private set; }

    /// <summary>For the demo of a wrong clock; a sync clears it.</summary>
    public ServerClock? Clock { get; set; }

    public bool IsSyncing => false;

    public SyncProblem Problem => SyncProblem.None;

    public bool CanWrite => true;

    public event Action? Changed;

    public Task RefreshAsync()
    {
        LastSynced = _time.GetUtcNow();
        Clock = null;
        Changed?.Invoke();
        return Task.CompletedTask;
    }

    public Task<string> CreateAsync(
        CipherKind kind, CipherEdit edit, string? organizationId = null, IReadOnlyList<string>? collectionIds = null)
    {
        if (organizationId is not null) return Task.FromException<string>(new SessionException(SessionError.NotAllowed));
        var id = NewId("item");
        Seed(id, kind, _time.GetUtcNow(), edit);
        // The sample data is made to look a month old; a new item is not.
        Cipher(id)["creationDate"] = Cipher(id)["revisionDate"]!.DeepClone();
        Apply(id);
        return Task.FromResult(id);
    }

    public Task UpdateAsync(string id, CipherEdit edit)
    {
        var index = Index(id);
        var updated = JsonNode.Parse(CipherEditor.UpdatedCipher(Bytes(_ciphers[index]), edit, _key, _time.GetUtcNow()))!.AsObject();
        updated.Remove("lastKnownRevisionDate");
        updated["revisionDate"] = Stamp(_time.GetUtcNow());
        _ciphers[index] = updated;
        return Apply(id);
    }

    public Task<string> CreateFolderAsync(string name)
    {
        var id = NewId("folder");
        _folders.Add((id, name));
        Apply();
        return Task.FromResult(id);
    }

    public Task RenameFoldersAsync(IReadOnlyDictionary<string, string> names)
    {
        for (var i = 0; i < _folders.Count; i++)
        {
            if (names.TryGetValue(_folders[i].Id, out var name)) _folders[i] = (_folders[i].Id, name);
        }

        return Apply();
    }

    public Task DeleteFolderAsync(string id)
    {
        _folders.RemoveAll(folder => folder.Id == id);
        var moved = _ciphers.Where(cipher => cipher["folderId"]?.GetValue<string>() == id).ToList();
        foreach (var cipher in moved) cipher["folderId"] = null;
        return Apply([.. moved.Select(Id)]);
    }

    public Task TrashAsync(string id) => Stamped([id], "deletedDate", _time.GetUtcNow());

    public Task RestoreAsync(string id) => Stamped([id], "deletedDate", null);

    public Task ArchiveAsync(string id) => Stamped([id], "archivedDate", _time.GetUtcNow());

    public Task UnarchiveAsync(string id) => Stamped([id], "archivedDate", null);

    public Task DeleteForeverAsync(string id) => DeleteForeverAsync([id]);

    public Task MoveAsync(IReadOnlyList<string> ids, string? folderId)
    {
        foreach (var id in ids) _ciphers[Index(id)]["folderId"] = folderId;
        return Apply([.. ids]);
    }

    public Task TrashAsync(IReadOnlyList<string> ids) => Stamped(ids, "deletedDate", _time.GetUtcNow());

    public Task RestoreAsync(IReadOnlyList<string> ids) => Stamped(ids, "deletedDate", null);

    public Task ArchiveAsync(IReadOnlyList<string> ids) => Stamped(ids, "archivedDate", _time.GetUtcNow());

    public Task DeleteForeverAsync(IReadOnlyList<string> ids)
    {
        foreach (var id in ids)
        {
            if (Cipher(id)["attachments"] is JsonArray files)
            {
                foreach (var attachment in files)
                {
                    if (attachment?["id"]?.GetValue<string>() is not { } fileId) continue;
                    _files.Remove(fileId);
                    if (_staged.Remove(fileId, out var file)) file.Dispose();
                }
            }
            _ciphers.RemoveAt(Index(id));
        }
        return Apply([.. ids]);
    }

    public Task ShareAsync(string id, string organizationId, IReadOnlyList<string> collectionIds) =>
        Task.FromException(new SessionException(SessionError.NotAllowed));

    public Task SetCollectionsAsync(string id, IReadOnlyList<string> collectionIds) =>
        Task.FromException(new SessionException(SessionError.NotAllowed));

    public Task LeaveOrganizationAsync(string id) => Task.FromException(new SessionException(SessionError.NotAllowed));

    public async Task<Stream> OpenAttachmentAsync(string itemId, VaultAttachment attachment)
    {
        if (_staged.TryGetValue(attachment.Id, out var file)) return await file.OpenAsync();
        return _files.TryGetValue(attachment.Id, out var contents)
            ? new MemoryStream(contents, writable: false)
            : throw new SessionException(SessionError.NotAllowed);
    }

    public Task AddStagedAttachmentAsync(string itemId, string name, StagedFile file)
    {
        Attach(itemId, name, [], file);
        return Apply(itemId);
    }

    public Task AddAttachmentAsync(string itemId, string name, byte[] contents)
    {
        Attach(itemId, name, contents);
        return Apply(itemId);
    }

    public Task DeleteAttachmentAsync(string itemId, string attachmentId)
    {
        var cipher = Cipher(itemId);
        if (cipher["attachments"] is JsonArray attachments)
        {
            foreach (var entry in attachments.Where(entry => entry?["id"]?.GetValue<string>() == attachmentId).ToList())
            {
                attachments.Remove(entry);
            }
        }

        _files.Remove(attachmentId);
        if (_staged.Remove(attachmentId, out var staged)) staged.Dispose();
        cipher["revisionDate"] = Stamp(_time.GetUtcNow());
        return Apply(itemId);
    }

    public Task<ExportFile> ExportAsync(ExportFormat format, string? filePassword = null, string? organizationId = null) =>
        organizationId is not null
            ? Task.FromException<ExportFile>(new SessionException(SessionError.NotAllowed))
            : Task.FromResult(VaultExport.File(Payload(), _key, format, filePassword));

    public Task<ImportPreview> PreviewImportAsync(byte[] data, string? password = null)
    {
        try
        {
            return Task.FromResult(VaultImport.Preview(data, password, _key));
        }
        catch (ImportException error)
        {
            return Task.FromException<ImportPreview>(error);
        }
    }

    // The requests of the real import are made and then read back, as the server would.
    public async Task<bool> ImportAsync(
        IReadOnlyList<ImportedItem> items, IReadOnlyList<string> folders, string? organizationId = null)
    {
        if (organizationId is not null) throw new SessionException(SessionError.NotAllowed);
        var at = _time.GetUtcNow();
        foreach (var (body, _) in VaultImport.Bodies(items, folders, _key, existing: Folders))
        {
            var request = JsonNode.Parse(body)!.AsObject();
            List<string> ids = [];
            foreach (var folder in request["folders"]!.AsArray())
            {
                if (folder!["id"]?.GetValue<string>() is { } existing)
                {
                    ids.Add(existing);
                    continue;
                }

                ids.Add(NewId("folder"));
                _folders.Add((ids[^1], EncString.Parse(folder["name"]!.GetValue<string>()).DecryptString(_key)));
            }

            var ciphers = request["ciphers"]!.AsArray().Select(cipher => cipher!.DeepClone().AsObject()).ToList();
            foreach (var placed in request["folderRelationships"]!.AsArray())
            {
                ciphers[placed!["key"]!.GetValue<int>()]["folderId"] = ids[placed["value"]!.GetValue<int>()];
            }

            foreach (var cipher in ciphers)
            {
                cipher["id"] = NewId("item");
                cipher["revisionDate"] = Stamp(at);
                cipher["creationDate"] = Stamp(at);
                _ciphers.Add(cipher);
            }
        }

        await Apply([.. _ciphers.Select(Id).Except(Items.Select(item => item.Id))]);
        return true;
    }

    public Uri? SendLink(SendItem send) => Account.Environment.SendLink(send.AccessId, send.KeyMaterial);

    public async Task<Uri?> CreateSendAsync(SendDraft draft)
    {
        var id = NewId("send");
        _sends.Add(SendEntry(id, draft.Seal(_key)));
        await Apply();
        return SendLink(Sends.First(send => send.Id == id));
    }

    public Task UpdateSendAsync(SendItem send, SendDraft draft, bool removePassword)
    {
        var index = SendIndex(send.Id);
        var old = _sends[index];
        var changed = JsonNode.Parse(draft.Seal(_key, send.KeyMaterial, send.AuthType).Body)!.AsObject();
        changed["id"] = send.Id;
        changed["accessId"] = send.AccessId;
        changed["accessCount"] = old["accessCount"]!.DeepClone();
        // As the server does: the file stays, and so does a password that was not typed again.
        if (old["file"] is { } file) changed["file"] = file.DeepClone();
        if (!changed.ContainsKey("password")) changed["password"] = old["password"]?.DeepClone();
        if (removePassword)
        {
            changed["password"] = null;
            changed["authType"] = SendAuthType.None;
        }

        _sends[index] = changed;
        return Apply();
    }

    public Task DeleteSendAsync(string id)
    {
        if (_sends[SendIndex(id)]["file"]?["id"]?.GetValue<string>() is { } fileId)
        {
            if (_staged.Remove(fileId, out var file)) file.Dispose();
            _files.Remove(fileId);
        }
        _sends.RemoveAt(SendIndex(id));
        return Apply();
    }

    public async Task<Stream> OpenSendFileAsync(SendItem send, string? password)
    {
        var entry = _sends[SendIndex(send.Id)];
        var hash = password is null ? null : SendCrypto.PasswordHash(password, send.KeyMaterial);
        if (entry["password"]?.GetValue<string>() != hash || send.FileId is not { } fileId
            || (!_files.ContainsKey(fileId) && !_staged.ContainsKey(fileId)))
        {
            throw new SessionException(SessionError.NotAllowed);
        }

        entry["accessCount"] = entry["accessCount"]!.GetValue<int>() + 1;
        using var key = SendCrypto.Key(send.KeyMaterial);
        await Apply();
        return _staged.TryGetValue(fileId, out var staged) ? await staged.OpenAsync()
            : new MemoryStream(EncArrayBuffer.Decrypt(_files[fileId], key), writable: false);
    }

    public ValueTask DisposeAsync()
    {
        foreach (var file in _staged.Values) file.Dispose();
        _staged.Clear();
        _key.Dispose();
        Items = [];
        Sends = [];
        return ValueTask.CompletedTask;
    }

    static string Id(JsonObject cipher) => cipher["id"]!.GetValue<string>();

    static byte[] Bytes(JsonObject cipher) => Encoding.UTF8.GetBytes(cipher.ToJsonString());

    static string Stamp(DateTimeOffset time) =>
        time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    string NewId(string kind) => string.Create(CultureInfo.InvariantCulture, $"new-{kind}-{_next++}");

    /// <summary>A sealed Send as the server would list it.</summary>
    JsonObject SendEntry(string id, SealedSend sealedSend)
    {
        var entry = JsonNode.Parse(sealedSend.Body)!.AsObject();
        entry["id"] = id;
        entry["accessId"] = id + "-access";
        entry["accessCount"] = 0;
        if (sealedSend.EncryptedFile is not null || sealedSend.Staged is not null)
        {
            var fileId = NewId("file");
            var length = entry["fileLength"]!.GetValue<long>();
            if (sealedSend.Staged is { } staged)
            {
                _staged[fileId] = staged.Move();
            }
            else
            {
                _files[fileId] = sealedSend.EncryptedFile!;
            }
            entry["file"] = new JsonObject
            {
                ["id"] = fileId,
                ["fileName"] = entry["file"]!["fileName"]!.DeepClone(),
                ["size"] = length.ToString(CultureInfo.InvariantCulture),
                ["sizeName"] = string.Create(CultureInfo.InvariantCulture, $"{length} bytes"),
            };
        }

        return entry;
    }

    int SendIndex(string id)
    {
        var index = _sends.FindIndex(send => Id(send) == id);
        return index >= 0 ? index : throw new SessionException(SessionError.NotAllowed);
    }

    int Index(string id)
    {
        var index = _ciphers.FindIndex(cipher => Id(cipher) == id);
        return index >= 0 ? index : throw new SessionException(SessionError.NotAllowed);
    }

    JsonObject Cipher(string id) => _ciphers[Index(id)];

    void Seed(string id, CipherKind kind, DateTimeOffset at, CipherEdit edit)
    {
        var cipher = JsonNode.Parse(CipherEditor.NewCipher(kind, edit, _key, at))!.AsObject();
        cipher["id"] = id;
        cipher["revisionDate"] = Stamp(at);
        cipher["creationDate"] = Stamp(at.AddDays(-30));
        _ciphers.Add(cipher);
    }

    void Attach(string itemId, string name, byte[] contents, StagedFile? staged = null)
    {
        var sealedFile = SealedAttachment.Seal(name, contents, _key);
        var id = NewId("file");
        var cipher = Cipher(itemId);
        if (cipher["attachments"] is not JsonArray attachments) cipher["attachments"] = attachments = [];
        attachments.Add((JsonNode)new JsonObject
        {
            ["id"] = id,
            ["fileName"] = sealedFile.FileName,
            ["key"] = sealedFile.Key,
            ["size"] = (staged?.Length ?? contents.Length).ToString(CultureInfo.InvariantCulture),
        });
        if (staged is not null) _staged[id] = staged.Move();
        else _files[id] = contents.ToArray();
        cipher["revisionDate"] = Stamp(_time.GetUtcNow());
    }

    Task Stamped(IReadOnlyList<string> ids, string field, DateTimeOffset? at)
    {
        foreach (var id in ids)
        {
            var cipher = Cipher(id);
            cipher[field] = at is { } time ? Stamp(time) : null;
            cipher["revisionDate"] = Stamp(_time.GetUtcNow());
        }

        return Apply([.. ids]);
    }

    Task Apply(params string[] changed)
    {
        Load(changed);
        Changed?.Invoke();
        return Task.CompletedTask;
    }

    /// <param name="changed">The items to decrypt again, or null for all of them.</param>
    void Load(string[]? changed)
    {
        var unchanged = changed is null
            ? null
            : Items.Where(item => !changed.Contains(item.Id)).ToDictionary(item => item.Id, StringComparer.Ordinal);
        using var vault = VaultDecoder.Decode(Payload(), _key, Account.Id, unchanged);
        Items = vault.Items;
        Folders = vault.Folders;
        Sends = vault.Sends;
    }

    /// <summary>The vault as a server would send it.</summary>
    byte[] Payload() => Encoding.UTF8.GetBytes(new JsonObject
    {
        ["profile"] = new JsonObject { ["id"] = Account.Id, ["email"] = Account.Email, ["key"] = "2.a|b|c" },
        ["ciphers"] = new JsonArray([.. _ciphers.Select(cipher => cipher.DeepClone())]),
        ["folders"] = new JsonArray([.. _folders.Select(folder => (JsonNode)new JsonObject
        {
            ["id"] = folder.Id,
            ["name"] = EncString.Encrypt(Encoding.UTF8.GetBytes(folder.Name), _key).ToString(),
        })]),
        ["sends"] = new JsonArray([.. _sends.Select(send => send.DeepClone())]),
    }.ToJsonString());
}
