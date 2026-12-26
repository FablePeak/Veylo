using System.Text.Json.Nodes;
using static Veylo.Vault.Tests.TestCrypto;

namespace Veylo.Vault.Tests;

/// <summary>
/// Upstream DocumentTypesTests. Left out: the export and import round trip (Phase 13), the KeePass test (dropped) and
/// the search tokens (Phase 9).
/// </summary>
public class DocumentTypesTests
{
    [Fact]
    public void Kinds_use_Bitwardens_object_names()
    {
        Assert.Equal((CipherKind.BankAccount, "bankAccount"), ((CipherKind)6, CipherKind.BankAccount.PropertyObject()));
        Assert.Equal((CipherKind.DriversLicense, "driversLicense"), ((CipherKind)7, CipherKind.DriversLicense.PropertyObject()));
        Assert.Equal((CipherKind.Passport, "passport"), ((CipherKind)8, CipherKind.Passport.PropertyObject()));
        Assert.False(Enum.IsDefined((CipherKind)9));
        Assert.Equal(
            ["bankName", "nameOnAccount", "accountType", "accountNumber", "routingNumber", "branchNumber", "pin", "swiftCode",
                "iban", "bankContactPhone"],
            DocumentField.BankAccount.Select(field => field.Key));
        Assert.Equal(
            ["passportNumber", "nationalIdentificationNumber"],
            DocumentField.Passport.Where(field => field.Secret).Select(field => field.Key));
    }

    [Fact]
    public void Sync_decodes_each_document_and_skips_odd_shapes()
    {
        using var key = TestCrypto.Key();
        var payload = Utf8($$$"""
            {"profile":{"id":"u","email":"synthetic@example.com","key":""},"ciphers":[
              {"id":"b","type":6,"name":"n","bankAccount":{"bankName":"{{{Enc("Acorn Bank", key)}}}","iban":null,"futureList":[1,2]}},
              {"Id":"d","Type":7,"Name":"n","DriversLicense":{"LicenseNumber":"{{{Enc("D123", key)}}}"}},
              {"id":"p","type":8,"name":"n","passport":{"passportNumber":"{{{Enc("X9", key)}}}"},"bankAccount":{"bankName":"ignored"}}]}
            """);

        var ciphers = SyncResponse.Decode(payload).Ciphers;

        Assert.Equal("Acorn Bank", Dec(JsonValue.Create(ciphers[0].Document!["bankName"]), key));
        Assert.False(ciphers[0].Document!.ContainsKey("iban"));
        Assert.False(ciphers[0].Document!.ContainsKey("futureList"));
        Assert.Equal("D123", Dec(JsonValue.Create(ciphers[1].Document!["licenseNumber"]), key)); // Older PascalCase.
        Assert.Equal("X9", Dec(JsonValue.Create(ciphers[2].Document!["passportNumber"]), key));
    }

    [Theory]
    [InlineData(CipherKind.BankAccount)]
    [InlineData(CipherKind.DriversLicense)]
    [InlineData(CipherKind.Passport)]
    public void A_new_document_has_its_object(CipherKind kind)
    {
        using var key = TestCrypto.Key();
        var secret = DocumentField.For(kind).First(field => field.Secret);
        var edit = new CipherEdit { Name = "Mine", Properties = new Dictionary<string, string> { [secret.Key] = "S3CRET" } };

        var body = Json(CipherEditor.NewCipher(kind, edit, key, Now));

        Assert.Equal((int)kind, (int)body["type"]!);
        Assert.Equal("S3CRET", Dec(body[kind.PropertyObject()!]![secret.Key], key));
        Assert.False(body.ContainsKey("login"));
        Assert.False(body.ContainsKey("identity"));
    }

    [Fact]
    public void Editing_keeps_the_item_key_unknown_properties_and_revision()
    {
        using var key = TestCrypto.Key();
        var raw = Utf8($$$"""
            {"id":"b","type":6,"key":"2.item|key|wrapped","revisionDate":"2026-11-01T00:00:00Z","name":"{{{Enc("Bank", key)}}}",
             "bankAccount":{"bankName":"{{{Enc("Acorn", key)}}}","accountNumber":"{{{Enc("111", key)}}}","overdraftLimit":"2.opaque|x|y"},
             "passwordHistory":[{"password":"2.old|x|y","lastUsedDate":"2026-01-01T00:00:00Z"}],"future":{"keep":true}}
            """);
        var edit = new CipherEdit { Properties = new Dictionary<string, string> { ["accountNumber"] = "222", ["bankName"] = "" } };

        var patched = Json(CipherEditor.UpdatedCipher(raw, edit, key, Now));

        var account = patched["bankAccount"]!.AsObject();
        Assert.Equal("222", Dec(account["accountNumber"], key));
        Assert.True(account.ContainsKey("bankName"));
        Assert.Null(account["bankName"]); // An emptied field is cleared.
        Assert.Equal("2.opaque|x|y", (string?)account["overdraftLimit"]);
        Assert.Equal("2.item|key|wrapped", (string?)patched["key"]);
        Assert.Equal("2026-11-01T00:00:00Z", (string?)patched["lastKnownRevisionDate"]);
        Assert.Single(patched["passwordHistory"]!.AsArray());
        Assert.True((bool)patched["future"]!["keep"]!);
    }

    [Fact]
    public void Moving_to_an_organization_encrypts_the_document_again()
    {
        using var key = TestCrypto.Key();
        using var organizationKey = TestCrypto.OrganizationKey();
        var raw = new JsonObject
        {
            ["id"] = "p", ["type"] = 8, ["name"] = Enc("Passport", key), ["revisionDate"] = "2026-11-01T00:00:00Z",
            ["passport"] = new JsonObject { ["passportNumber"] = Enc("X9", key), ["visaPages"] = Enc("48", key) },
        };

        var shared = CipherEditor.SharedCipher(Utf8(raw.ToJsonString()), key, organizationKey, "o1");

        Assert.Equal("X9", Dec(shared["passport"]!["passportNumber"], organizationKey));
        Assert.Equal("48", Dec(shared["passport"]!["visaPages"], organizationKey)); // A property this client does not know.
        Assert.Equal("2026-11-01T00:00:00Z", (string?)shared["lastKnownRevisionDate"]);
    }

    [Fact]
    public void Subtitles_follow_the_official_clients()
    {
        static Func<string, string?> Values(params (string Name, string Value)[] pairs) =>
            name => pairs.FirstOrDefault(pair => pair.Name == name).Value;

        Assert.Equal("Acorn Bank", DocumentField.Subtitle(CipherKind.BankAccount, Values(("bankName", "Acorn Bank"))));
        Assert.Equal("U Sagi, CA", DocumentField.Subtitle(
            CipherKind.DriversLicense, Values(("firstName", "U"), ("lastName", "Sagi"), ("issuingState", "CA"))));
        Assert.Equal("U Sagi, JP", DocumentField.Subtitle(
            CipherKind.Passport, Values(("givenName", "U"), ("surname", "Sagi"), ("issuingCountry", "JP"))));
        Assert.Null(DocumentField.Subtitle(CipherKind.Passport, Values()));
    }
}
