using System.Text.Json.Nodes;
using static Veylo.Vault.Tests.TestCrypto;

namespace Veylo.Vault.Tests;

/// <summary>
/// Upstream <c>ImportFormatsTests</c>. KeePass is not ported: its two tests expect "not supported yet" instead. Also
/// upstream's sample files.
/// </summary>
public class ImportFormatsTests
{
    [Theory]
    [InlineData("")]
    [InlineData("\r\n")]
    public void The_last_csv_password_keeps_its_spaces(string ending)
    {
        var preview = ImportFiles.Preview("\uFEFFname,url,username,password\nMail,https://mail.test,alex,  sample  " + ending);
        Assert.Equal("  sample  ", (string?)ImportFiles.Login(Assert.Single(preview.Items))["password"]);
    }

    [Fact]
    public void A_browser_url_with_a_comma_is_one_address()
    {
        var preview = ImportFiles.Preview("name,url,username,password\nMail,\"https://mail.test/a,b\",alex,sample");
        var item = Assert.Single(preview.Items);
        Assert.Equal("https://mail.test/a,b", item.Website);
        Assert.Single(ImportFiles.Login(item)["uris"]!.AsArray());
    }

    [Fact]
    public void Bitwarden_csv_can_still_list_several_addresses()
    {
        var preview = ImportFiles.Preview("name,type,login_uri\nMail,login,\"https://a.test, https://b.test\"");
        var login = ImportFiles.Login(Assert.Single(preview.Items));
        Assert.Equal(["https://a.test", "https://b.test"], login["uris"]!.AsArray().Select(uri => (string?)uri!["uri"]));
    }

    [Fact]
    public void Damaged_files_are_refused_instead_of_changing_passwords()
    {
        const string start = "name,url,username,password\nMail,https://mail.test,alex,";
        Assert.Equal(ImportError.Unsupported, ImportFiles.Refusal([.. Utf8(start), 0xff]));
        Assert.Equal(ImportError.Unsupported, ImportFiles.Refusal(start + "\"unfinished\nOther,https://other.test,alex,sample"));
        Assert.Equal(ImportError.Unsupported, ImportFiles.Refusal(start + "a\"b\"c"));
        Assert.Equal(ImportError.Unsupported, ImportFiles.Refusal(start + "\"a\"b"));
    }

    [Fact]
    public void One_pux_keeps_concealed_fields_hidden_on_notes_and_other_categories()
    {
        var data = Utf8("""
            {"accounts":[{"vaults":[{"items":[
              {"categoryUuid":"003","details":{"notesPlain":"text","sections":[{"fields":[{"title":"PIN","value":{"concealed":"0420"}}]}]}},
              {"categoryUuid":"999","details":{"sections":[{"fields":[{"title":"PIN","value":{"concealed":"0420"}}]}]}},
              {"categoryUuid":"001","overview":{"urls":[{"url":"https://a.test/a,b"},{"url":"https://b.test"}]}}
            ]}]}]}
            """);
        var preview = VaultImport.Preview(ImportFiles.Zip(("export.data", data)));
        Assert.Equal(3, preview.Items.Count);
        foreach (var item in preview.Items.Take(2))
        {
            Assert.Equal(2, item.Type);
            Assert.DoesNotContain("0420", (string?)item.Json["notes"] ?? "");
            var field = Assert.Single(item.Json["fields"]!.AsArray());
            Assert.Equal(1, (int)field!["type"]!);
            Assert.Equal("0420", (string?)field["value"]);
        }

        var login = ImportFiles.Login(preview.Items[2]);
        Assert.Equal(["https://a.test/a,b", "https://b.test"], login["uris"]!.AsArray().Select(uri => (string?)uri!["uri"]));
    }

    /// <summary>A card, a date or an address in a file must not vanish without a word.</summary>
    [Fact]
    public void One_pux_keeps_fields_of_every_kind()
    {
        var data = Utf8("""
            {"accounts":[{"vaults":[{"items":[
              {"categoryUuid":"002","overview":{"title":"Card"},"details":{"sections":[{"fields":[
                {"title":"number","value":{"creditCardNumber":"4111111111111111"}},
                {"title":"expires","value":{"monthYear":202812}},
                {"title":"empty","value":{"monthYear":0}},
                {"title":"type","value":{"creditCardType":"visa"}},
                {"title":"born","value":{"date":1000000000}},
                {"title":"mail","value":{"email":{"email_address":"alex@mail.test","provider":null}}},
                {"title":"address","value":{"address":{"street":"1 Example St","city":"Sample","zip":""}}},
                {"title":"key","value":{"sshKey":{"privateKey":"made-up key"}}},
                {"title":"new kind","value":{"unheardOf":"kept"}},
                {"title":"other item","value":{"reference":"abc"}}
              ]}]}}
            ]}]}]}
            """);

        var item = Assert.Single(VaultImport.Preview(ImportFiles.Zip(("export.data", data))).Items);

        Assert.Equal(
            [
                ("number", "4111111111111111", 1), ("expires", "2028-12", 0), ("type", "visa", 0), ("born", "2001-09-09", 0),
                ("mail", "alex@mail.test", 0), ("address", "1 Example St, Sample", 0), ("key", "made-up key", 1), ("new kind", "kept", 0),
            ],
            item.Json["fields"]!.AsArray().Select(field =>
                ((string?)field!["name"] ?? "", (string?)field["value"] ?? "", (int)field["type"]!)));
    }

    [Fact]
    public void A_bitwarden_csv_field_may_have_several_lines()
    {
        var item = Assert.Single(ImportFiles.Preview(
            "folder,favorite,type,name,notes,fields,reprompt,login_uri,login_username,login_password,login_totp\n"
            + ",,login,Mail,,\"Codes: one\ntwo\nPIN: 42\",0,,alex,sample,").Items);

        Assert.Equal(["one\ntwo", "42"], item.Json["fields"]!.AsArray().Select(field => (string?)field!["value"]));
    }

    [Fact]
    public void LastPass()
    {
        var preview = ImportFiles.Preview("""
            url,username,password,totp,extra,name,grouping,fav
            https://github.com/login,usagi,pw1,JBSW,a note,GitHub,Work,1
            http://sn,,,,"secret, text",Wi-Fi,,0
            """);

        Assert.Equal(ImportFormat.LastPassCsv, preview.Format);
        Assert.Equal(["Work"], preview.Folders);
        var first = preview.Items[0];
        Assert.Equal(("GitHub", 0, true), (first.Name, first.Folder, (bool)first.Json["favorite"]!));
        Assert.Equal(("JBSW", "a note"), ((string?)ImportFiles.Login(first)["totp"], (string?)first.Json["notes"]));
        Assert.Equal((2, "secret, text"), (preview.Items[1].Type, (string?)preview.Items[1].Json["notes"]));
    }

    [Fact]
    public void A_keepassxc_csv_is_not_supported_yet() =>
        Assert.Equal(ImportError.KeePass, ImportFiles.Refusal("""
            "Group","Title","Username","Password","URL","Notes","TOTP","Icon","Last Modified","Created"
            "Root/Work/Servers","NAS","admin","pw","https://nas.home.arpa","","otpauth://totp/x?secret=ABC","0","",""
            """));

    [Fact]
    public void Proton_Pass_and_Dashlane()
    {
        var proton = ImportFiles.Preview("""
            type,name,url,email,username,password,note,totp,createTime,modifyTime,vault
            login,GitHub,https://github.com,u@x.com,,pw,,,1,2,Personal
            note,Recovery,,,,,codes here,,1,2,Personal
            """);
        Assert.Equal((ImportFormat.ProtonPassCsv, 2), (proton.Format, proton.Items.Count));
        Assert.Equal(("u@x.com", 2), (proton.Items[0].Username, proton.Items[1].Type));

        var dashlane = ImportFiles.Preview("""
            username,username2,username3,title,password,note,url,category,otpSecret
            usagi,alt,,GitHub,pw,,https://github.com,Dev,JBSW
            """);
        Assert.Equal(ImportFormat.DashlaneCsv, dashlane.Format);
        Assert.Equal(["Dev"], dashlane.Folders);
        Assert.Equal("alt", (string?)dashlane.Items[0].Json["fields"]![0]!["value"]);
    }

    [Fact]
    public void A_1Password_csv_skips_archived_items()
    {
        var preview = ImportFiles.Preview("""
            Title,Url,Username,Password,OTPAuth,Favorite,Archived,Tags,Notes
            GitHub,https://github.com,usagi,pw,,true,false,,n
            Old,https://old.example,u,p,,false,true,,
            """);

        Assert.Equal(ImportFormat.OnePasswordCsv, preview.Format);
        Assert.Equal(["GitHub"], preview.Items.Select(item => item.Name));
        Assert.True((bool)preview.Items[0].Json["favorite"]!);
    }

    [Theory]
    [InlineData("""<?xml version="1.0"?><KeePassFile><Root><Group><Name>Database</Name></Group></Root></KeePassFile>""")]
    public void A_keepass_xml_file_is_not_supported_yet(string xml) => Assert.Equal(ImportError.KeePass, ImportFiles.Refusal(xml));

    [Fact]
    public void A_keepass_database_is_not_supported_yet() =>
        Assert.Equal(ImportError.KeePass, ImportFiles.Refusal([0x03, 0xD9, 0xA2, 0x9A, 0x67, 0xFB, 0x4B, 0xB5, 0x00, 0x00]));

    private static readonly string Export = new JsonObject
    {
        ["accounts"] = new JsonArray(new JsonObject
        {
            ["vaults"] = new JsonArray(new JsonObject
            {
                ["attrs"] = new JsonObject { ["name"] = "Personal" },
                ["items"] = JsonNode.Parse("""
                    [{"categoryUuid":"001","favIndex":1,
                      "overview":{"title":"GitHub","urls":[{"url":"https://github.com"}]},
                      "details":{"loginFields":[{"designation":"username","value":"usagi"},{"designation":"password","value":"pw"}],
                        "notesPlain":"n",
                        "sections":[{"fields":[{"title":"one-time password","value":{"totp":"otpauth://totp/x?secret=ABC"}},
                                               {"title":"PIN","value":{"concealed":"0420"}}]}]}},
                     {"categoryUuid":"003","overview":{"title":"Wi-Fi"},"details":{"notesPlain":"pochi-net"}},
                     {"categoryUuid":"001","state":"archived","overview":{"title":"Old"},"details":{}}]
                    """),
            }),
        }),
    }.ToJsonString();

    /// <summary>A real compressed <c>.1pux</c>.</summary>
    [Fact]
    public void A_1Password_1pux()
    {
        var preview = VaultImport.Preview(ImportFiles.Zip(
            ("export.attributes", [.. Enumerable.Repeat((byte)0x41, 4096)]), ("export.data", Utf8(Export))));

        Assert.Equal(ImportFormat.OnePassword1Pux, preview.Format);
        Assert.Equal(["GitHub", "Wi-Fi"], preview.Items.Select(item => item.Name)); // Archived items are skipped.
        Assert.Empty(preview.Folders); // A single vault needs no folder.
        var login = ImportFiles.Login(preview.Items[0]);
        Assert.Equal(("otpauth://totp/x?secret=ABC", "pw"), ((string?)login["totp"], (string?)login["password"]));
        Assert.Equal(1, (int)preview.Items[0].Json["fields"]![0]!["type"]!);
        Assert.Equal((2, "pochi-net"), (preview.Items[1].Type, (string?)preview.Items[1].Json["notes"]));
    }

    [Fact]
    public void A_zip_file_without_the_data_or_with_too_much_of_it_is_refused()
    {
        Assert.Equal(ImportError.Unsupported, ImportFiles.Refusal(ImportFiles.Zip(("other.txt", [1, 2, 3]))));
        Assert.Equal(ImportError.Unsupported, ImportFiles.Refusal([(byte)'P', (byte)'K', 3, 4, 0, 0, 0]));
        // Highly compressible: small on disk, over the limit unpacked.
        var huge = ImportFiles.Zip(("export.data", new byte[VaultImport.MaxUnpackedBytes + 1]));
        Assert.True(huge.Length < 1024 * 1024);
        Assert.Equal(ImportError.TooLarge, ImportFiles.Refusal(huge));
    }

    [Fact]
    public void Plain_browser_files_are_still_read_as_browser_files()
    {
        Assert.Equal(ImportFormat.ChromeCsv, ImportFiles.Preview("name,url,username,password,note\na,https://a.com,u,p,\n").Format);
        Assert.Equal(ImportFormat.SafariCsv, ImportFiles.Preview("Title,URL,Username,Password,Notes,OTPAuth\na,https://a.com,u,p,,\n").Format);
    }

    [Theory]
    [InlineData("bitwarden.json", ImportFormat.BitwardenJson)]
    [InlineData("bitwarden.csv", ImportFormat.BitwardenCsv)]
    [InlineData("chrome.csv", ImportFormat.ChromeCsv)]
    [InlineData("safari.csv", ImportFormat.SafariCsv)]
    [InlineData("firefox.csv", ImportFormat.FirefoxCsv)]
    [InlineData("lastpass.csv", ImportFormat.LastPassCsv)]
    [InlineData("1password.csv", ImportFormat.OnePasswordCsv)]
    [InlineData("1password.1pux", ImportFormat.OnePassword1Pux)]
    [InlineData("protonpass.csv", ImportFormat.ProtonPassCsv)]
    [InlineData("dashlane.csv", ImportFormat.DashlaneCsv)]
    public void Upstream_sample_files_are_read(string file, ImportFormat format)
    {
        var preview = VaultImport.Preview(ImportFiles.Sample(file));

        Assert.Equal(format, preview.Format);
        Assert.NotEmpty(preview.Items);
        Assert.Empty(preview.Problems);
    }

    [Theory]
    [InlineData("keepass.xml")]
    [InlineData("keepassxc.csv")]
    public void Upstream_keepass_samples_are_not_supported_yet(string file) =>
        Assert.Equal(ImportError.KeePass, ImportFiles.Refusal(ImportFiles.Sample(file)));
}
