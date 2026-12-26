using System.Text.Json.Nodes;
using Veylo.Crypto;
using static Veylo.Vault.Tests.TestCrypto;

namespace Veylo.Vault.Tests;

/// <summary>Upstream SendSealTests (in DecodingTests.swift) and SyncBatchTests.</summary>
public class SendSealTests
{
    private static readonly byte[] s_existingKey = [.. Enumerable.Repeat((byte)7, 16)];

    private static SendDraft Draft() =>
        new("Wi-Fi", new SendContent.TextSend("pochi-net", true), Now.AddDays(1));

    private static SendDraft FileDraft() =>
        new("config", new SendContent.FileSend("config.txt", "a"u8.ToArray()), Now.AddDays(1));

    private static JsonObject Body(SendDraft draft, byte[]? keyMaterial, int? existingAuthType = null)
    {
        using var userKey = TestCrypto.Key();
        return Json(draft.Seal(userKey, keyMaterial, existingAuthType).Body);
    }

    private static int AuthType(JsonObject body) => (int)body["authType"]!;

    [Fact]
    public void A_send_is_disabled_only_when_asked()
    {
        Assert.False((bool)Body(Draft(), null)["disabled"]!);
        Assert.True((bool)Body(Draft() with { Disabled = true }, s_existingKey, SendAuthType.None)["disabled"]!);
    }

    /// <summary>
    /// Editing with the field left blank must not touch the server's hash: sending null would wipe the password and
    /// leave the link open to anyone holding it. Vaultwarden 1.38 would also drop the hash if <c>authType</c> were none.
    /// </summary>
    [Fact]
    public void Editing_without_typing_a_password_leaves_the_hash_alone()
    {
        var body = Body(Draft(), s_existingKey, SendAuthType.Password);

        Assert.False(body.ContainsKey("password"));
        Assert.Equal(SendAuthType.Password, AuthType(body));
    }

    [Fact]
    public void A_new_send_without_a_password_says_so()
    {
        var body = Body(Draft(), null);

        Assert.True(body.ContainsKey("password"));
        Assert.Null(body["password"]);
        Assert.Equal(SendAuthType.None, AuthType(body));
    }

    [Fact]
    public void Typing_a_password_hashes_it()
    {
        foreach (var material in new[] { null, s_existingKey })
        {
            var body = Body(Draft() with { Password = "open sesame" }, material, material is null ? null : SendAuthType.None);

            var stored = (string)body["password"]!;
            Assert.NotEqual("open sesame", stored);
            Assert.Equal(SendAuthType.Password, AuthType(body));
            // Editing hashes against the Send's own key material, so the server's hash still matches.
            if (material is not null)
            {
                Assert.Equal(SendCrypto.PasswordHash("open sesame", material), stored);
            }
        }
    }

    /// <summary>File Sends use the same create body as text Sends; 1.38 refuses either without <c>authType</c>.</summary>
    [Fact]
    public void A_new_file_send_names_its_restriction()
    {
        var open = Body(FileDraft(), null);
        Assert.Equal(SendAuthType.None, AuthType(open));
        Assert.Equal(1, (int)open["type"]!);
        Assert.Equal(SendAuthType.Password, AuthType(Body(FileDraft() with { Password = "open sesame" }, null)));
    }

    [Fact]
    public void Editing_a_send_without_a_restriction_stays_open()
    {
        var body = Body(Draft(), s_existingKey, SendAuthType.None);

        Assert.Equal(SendAuthType.None, AuthType(body));
        Assert.False(body.ContainsKey("password"));
    }

    [Theory]
    [InlineData(SendAuthType.Email, false)]
    [InlineData(3, false)]
    [InlineData(SendAuthType.Email, true)]
    public void An_edit_does_not_downgrade_email_or_unknown_restrictions(int existing, bool withPassword)
    {
        var draft = withPassword ? Draft() with { Password = "open sesame" } : Draft();

        var error = Assert.Throws<CompatibilityException>(() => Body(draft, s_existingKey, existing));

        Assert.Equal(new CompatibilityError.ProtectedRestriction(existing), error.Error);
    }

    [Fact]
    public void Old_servers_without_auth_type_keep_it_from_the_password_hash()
    {
        Assert.Equal(SendAuthType.Password, SendAuthType.Stored(null, true));
        Assert.Equal(SendAuthType.None, SendAuthType.Stored(null, false));
        Assert.Equal(SendAuthType.Email, SendAuthType.Stored(SendAuthType.Email, false));
        Assert.Equal(3, SendAuthType.Stored(3, true));
    }

    [Fact]
    public void A_sealed_send_opens_with_its_own_key_and_the_user_key()
    {
        using var userKey = TestCrypto.Key();

        var sealedSend = (Draft() with { Notes = "note" }).Seal(userKey);

        var body = Json(sealedSend.Body);
        Assert.Equal(sealedSend.KeyMaterial, EncString.Parse((string)body["key"]!).Decrypt(userKey));
        using var sendKey = SendCrypto.Key(sealedSend.KeyMaterial);
        Assert.Equal("Wi-Fi", Dec(body["name"], sendKey));
        Assert.Equal("note", Dec(body["notes"], sendKey));
        Assert.Equal("pochi-net", Dec(body["text"]!["text"], sendKey));
        Assert.Equal("2026-12-27T12:30:15.250Z", (string?)body["deletionDate"]);
        Assert.Null(sealedSend.EncryptedFile);
    }

    [Fact]
    public void The_link_carries_the_key_in_its_fragment()
    {
        byte[] material = [.. Enumerable.Range(0, 16).Select(index => (byte)index)];
        var key = Base64Text.EncodeUrl(material);

        Assert.Equal($"https://send.bitwarden.com/#abc/{key}", ServerEnvironment.Us.SendLink("abc", material)!.AbsoluteUri);
        Assert.Equal($"https://vault.bitwarden.eu/#/send/abc/{key}", ServerEnvironment.Eu.SendLink("abc", material)!.AbsoluteUri);
        Assert.Equal(
            $"https://vault.example.com/warden/#/send/abc/{key}",
            new ServerEnvironment.SelfHosted(new Uri("https://vault.example.com/warden")).SendLink("abc", material)!.AbsoluteUri);
    }
}

public class SyncBatchTests
{
    [Fact]
    public async Task Every_account_is_tried_and_the_first_failure_is_kept()
    {
        var attempted = new List<int>();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => SyncBatch.RunAsync([1, 2, 3], account =>
        {
            attempted.Add(account);
            return account switch
            {
                1 => throw new InvalidOperationException("expired"),
                2 => Task.FromException(new TimeoutException("offline")),
                _ => Task.CompletedTask,
            };
        }));

        Assert.Equal("expired", error.Message);
        Assert.Equal([1, 2, 3], attempted);
    }

    [Fact]
    public async Task A_good_run_completes_every_account()
    {
        var attempted = new List<int>();

        await SyncBatch.RunAsync([1, 2], account =>
        {
            attempted.Add(account);
            return Task.CompletedTask;
        });

        Assert.Equal([1, 2], attempted);
    }
}
