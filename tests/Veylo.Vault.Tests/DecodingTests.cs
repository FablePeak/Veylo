using System.Text;

namespace Veylo.Vault.Tests;

/// <summary>Ported from upstream DecodingTests; the parts that need keys are in <c>KeyringTests</c>.</summary>
public class DecodingTests
{
    private static SyncResponse Sync(string json) => SyncResponse.Decode(Encoding.UTF8.GetBytes(json));

    private static T Read<T>(string json, Func<WireObject, T> read) => WireObject.Parse(Encoding.UTF8.GetBytes(json), read);

    [Theory]
    [InlineData("username")]
    [InlineData("Username")]
    [InlineData("\\u0075sername")]
    [InlineData("\\u0055sername")]
    public void Finds_a_common_name_however_it_is_written(string name) =>
        Assert.Equal("me", Read($$"""{"{{name}}":"me"}""", json => json.OptionalString("username")));

    [Theory]
    [InlineData("userName", "userName")]
    [InlineData("USERNAME", "uSERNAME")]
    [InlineData("User_name", "User_name")]
    [InlineData("Größe", "größe")]
    [InlineData("Ünique", "ünique")]
    [InlineData("", "")]
    [InlineData("ANameThatIsLongerThanAnyOfTheCommonOnes", "aNameThatIsLongerThanAnyOfTheCommonOnes")]
    public void Keeps_other_names_as_they_are(string name, string read)
    {
        var json = $$"""{"{{name}}":"me"}""";

        Assert.Equal("me", Read(json, value => value.OptionalString(read)));
        Assert.Null(Read(json, value => value.OptionalString("username")));
    }

    [Fact]
    public void The_first_of_two_spellings_wins() =>
        Assert.Equal("first", Read("""{"Name":"first","name":"second"}""", json => json.OptionalString("name")));

    [Fact]
    public void Decodes_PascalCase_sync()
    {
        var sync = Sync("""
            {"Profile":{"Id":"u1","Email":"usagi@example.com","Key":"2.a|b|c"},
             "Ciphers":[{"Id":"c1","Type":1,"OrganizationId":null,"Name":"2.x|y|z",
                         "Login":{"Username":"2.u|u|u","Password":null,"Totp":null,"Uris":[{"Uri":"2.q|q|q"}]},
                         "Favorite":true,"DeletedDate":null}]}
            """);

        Assert.Equal("usagi@example.com", sync.Profile.Email);
        Assert.Equal("2.q|q|q", sync.Ciphers[0].Login?.Uris?[0].Uri);
    }

    [Fact]
    public void A_long_list_of_items_is_read_in_order()
    {
        const int count = 500;
        var items = Enumerable.Range(0, count).Select(index => $$"""{"id":"c{{index}}","type":1,"name":"2.n{{index}}|y|z"}""");

        var sync = Sync($$"""{"profile":{"id":"u1","email":"u@example.com","key":""},"ciphers":[{{string.Join(',', items)}}]}""");

        Assert.Equal(Enumerable.Range(0, count).Select(index => ($"c{index}", $"2.n{index}|y|z")),
            sync.Ciphers.Select(cipher => (cipher.Id, cipher.Name)));
    }

    [Fact]
    public void The_first_item_of_another_shape_is_the_one_reported_for_a_long_list_too()
    {
        var items = Enumerable.Range(0, 500).Select(index => index switch
        {
            120 => """{"id":"c120","type":"login"}""",
            >= 121 => """{"type":1}""",
            _ => $$"""{"id":"c{{index}}","type":1}""",
        });

        var error = Assert.Throws<ApiException>(
            () => Sync($$"""{"profile":{"id":"u1","email":"u@example.com","key":""},"ciphers":[{{string.Join(',', items)}}]}"""));

        Assert.Equal(new ApiError.UnexpectedResponse(-1, "sync payload: 'type' is not a whole number"), error.Error);
    }

    [Fact]
    public void Decodes_token_and_two_factor_challenge()
    {
        var token = Read("""{"access_token":"a","refresh_token":"r","expires_in":7200,"Key":"2.k|k|k"}""", TokenResponse.Read);
        Assert.Equal("2.k|k|k", token.Key);

        var challenge = Read(
            """{"error":"invalid_grant","error_description":"Two factor required.","TwoFactorProviders":[0]}""",
            TokenErrorResponse.Read);
        Assert.Equal(["0"], challenge.TwoFactorProviders!);

        var stale = Read("""{"error":"invalid_client_version"}""", TokenErrorResponse.Read);
        Assert.Equal("invalid_client_version", stale.Error);
        Assert.Null(stale.TwoFactorProviders);
    }

    [Fact]
    public void Sync_decodes_domains_and_sends_tolerantly_in_one_pass()
    {
        var sync = Sync("""
            {"Profile":{"Id":"u1","Email":"u@example.com","Key":""},"Ciphers":[],
             "Domains":{"EquivalentDomains":[["Apple.com","icloud.com"]],
                        "GlobalEquivalentDomains":[{"Type":0,"Domains":["Google.com","YouTube.com"],"Excluded":false}]},
             "Sends":[{"Id":"s1","AccessId":"a1","Type":0,"Name":"2.a|b|c","Key":"2.k|k|k"}]}
            """);

        Assert.Equal(["s1"], sync.Sends!.Select(send => send.Id));
        // As sent; lower-casing them belongs to the domain rules of a later phase.
        Assert.Equal(["Apple.com", "icloud.com"], sync.Domains!.EquivalentDomains![0]);
        var global = sync.Domains.GlobalEquivalentDomains![0];
        Assert.Equal((0, false), (global.Type, global.Excluded));
        Assert.Equal(["Google.com", "YouTube.com"], global.Domains!);

        // Malformed sends or domains must not break vault decoding.
        var fallback = Sync("""
            {"profile":{"id":"u1","email":"u@example.com","key":""},"ciphers":[],
             "domains":"unexpected","sends":[{"id":123}]}
            """);
        Assert.Equal("u1", fallback.Profile.Id);
        Assert.Null(fallback.Domains);
        Assert.Null(fallback.Sends);
    }

    [Theory]
    [InlineData("""{"id":"s1","type":0,"authType":1,"password":"hash"}""", 1)]
    [InlineData("""{"Id":"s1","Type":0,"AuthType":0}""", 0)]
    [InlineData("""{"id":"s1","type":0,"password":"hash"}""", null)]
    public void Send_response_reads_auth_type_from_either_spelling(string json, int? authType)
    {
        Assert.Equal(authType, Read(json, SendResponse.Read).AuthType);
    }

    [Fact]
    public void Sizes_arrive_as_numbers_or_strings_and_old_data_objects_are_ignored()
    {
        var sync = Sync("""
            {"profile":{"id":"u","email":"u@example.com","key":""},"ciphers":[
              {"id":"a","type":1,"name":"2.n","data":{"Name":"old server"},
               "attachments":[{"id":"1","size":12},{"id":"2","size":"34"}]}]}
            """);

        var cipher = Assert.Single(sync.Ciphers);
        Assert.Null(cipher.Data);
        Assert.False(cipher.IsSealedBlob);
        Assert.Equal(["12", "34"], cipher.Attachments!.Select(attachment => attachment.Size!));
    }

    [Fact]
    public void Unknown_and_nameless_items_stay_unread()
    {
        var sync = Sync("""
            {"profile":{"id":"u","email":"u@example.com","key":""},"ciphers":[
              {"id":"future","type":99,"name":"2.f","login":"a new shape","fields":7,"attachments":{}},
              {"id":"restricted","type":1,"login":{"password":"x"}},
              {"id":"blob","type":1,"data":"{\"format_version\":1,\"wrapped_cek\":\"7.x\",\"envelope\":\"y\"}","attachments":[{"id":"1"}]}]}
            """);

        Assert.All(sync.Ciphers, cipher => Assert.Null(cipher.Login));
        Assert.Null(sync.Ciphers[0].Attachments);
        Assert.False(sync.Ciphers[1].HasFieldData);
        Assert.True(sync.Ciphers[2].IsSealedBlob);
        Assert.True(sync.Ciphers[2].HasFieldData);
        Assert.Single(sync.Ciphers[2].Attachments!);
    }

    [Fact]
    public void Document_properties_are_read_by_camelCase_name_and_skip_other_values()
    {
        var sync = Sync("""
            {"profile":{"id":"u","email":"u@example.com","key":""},"ciphers":[
              {"id":"p","type":8,"name":"2.n","passport":{"PassportNumber":"2.p","sex":"2.s","pages":32,"note":null}}]}
            """);

        var document = sync.Ciphers[0].Document!;
        Assert.Equal(["passportNumber", "sex"], document.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("2.p", document["passportNumber"]);
    }

    [Theory]
    [InlineData("""{"ciphers":[]}""")]
    [InlineData("""{"profile":{"id":"u","email":"u@example.com"},"ciphers":[]}""")]
    [InlineData("""{"profile":{"id":"u","email":"u@example.com","key":""},"ciphers":[{"id":"c","type":"login"}]}""")]
    [InlineData("not json")]
    public void An_unreadable_payload_fails_without_quoting_it(string json)
    {
        var error = Assert.Throws<ApiException>(() => Sync(json));

        var response = Assert.IsType<ApiError.UnexpectedResponse>(error.Error);
        Assert.DoesNotContain("example.com", response.Detail);
    }

    [Fact]
    public void Server_config_reads_one_flag()
    {
        var config = Read(
            """{"Version":"2025.1.0","Server":{"Name":"Vaultwarden"},"featureStates":{"pm-27060-password-prelogin-from-sdk":true,"other":42}}""",
            ServerConfig.Read);

        Assert.Equal(("2025.1.0", "Vaultwarden", true), (config.Version, config.ProductName, config.PasswordPreloginFromSdk));
        Assert.Null(Read("""{"featureStates":"none"}""", ServerConfig.Read).PasswordPreloginFromSdk);
        Assert.Equal("Bitwarden", Read("{}", ServerConfig.Read).ProductName);
    }

    [Fact]
    public void A_single_item_is_extracted_losslessly()
    {
        var data = Encoding.UTF8.GetBytes("""
            {"Profile":{"Id":"u1","Email":"u@example.com","Key":""},
             "Ciphers":[
               {"Id":"c1","Type":1,"Name":"2.a|b|c","Login":{"Username":"2.u|u|u"}},
               {"Id":"future","Type":99,"Name":"2.f|f|f","CustomNested":{"KeepCase":true}}
             ]}
            """);

        var items = CipherEditor.RawCiphers(data);
        Assert.Equal(["c1", "future"], items.Keys.Order(StringComparer.Ordinal));
        var known = TestCrypto.Json(items["c1"]);
        Assert.Equal("c1", (string?)known["id"]);
        Assert.Equal("2.u|u|u", (string?)known["login"]!["username"]);

        // An item of an unknown type keeps its own casing: nothing may be rewritten in what is not understood.
        var unknown = TestCrypto.Json(items["future"]);
        Assert.True((bool)unknown["CustomNested"]!["KeepCase"]!);
    }

    [Fact]
    public void Tokens_do_not_print_their_secrets()
    {
        var token = Read("""{"access_token":"ACCESS","refresh_token":"REFRESH","expires_in":1,"key":"KEY"}""", TokenResponse.Read);

        Assert.DoesNotContain("ACCESS", token.ToString());
        Assert.DoesNotContain("REFRESH", token.ToString());
        Assert.DoesNotContain("secret", new CustomHeader("CF-Access-Client-Secret", "s3cr3t-value").ToString()
            .Replace("CF-Access-Client-Secret", ""), StringComparison.OrdinalIgnoreCase);
    }
}
