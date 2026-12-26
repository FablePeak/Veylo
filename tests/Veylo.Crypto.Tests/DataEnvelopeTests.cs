using System.Security.Cryptography;

namespace Veylo.Crypto.Tests;

/// <summary>
/// Upstream DataEnvelopeTests.swift. The vectors are Bitwarden's own (sdk-internal, GPL-3.0): data_envelope.rs,
/// cipher/blob/sealed.rs and cipher/blob/v1.rs.
/// </summary>
public class DataEnvelopeTests
{
    private const string AesKey =
        "pQEEAlDLIx+izSLk9h9sVjHFzpKoAwMEgQQgWCDWM3iwTX2/LHTIaXS0cPIKCYFZethtKyD6Pucdt4fkGQQEBAQ=";
    private const string AesEnvelope =
        "g1hHpQEDA3gjYXBwbGljYXRpb24veC5iaXR3YXJkZW4uY2Jvci1wYWRkZWQEUMsjH6LNIuT2H2xWMcXOkqg6AAE4gQI6AAE4gCChBUyoF/oGEm+lJYrjjgdYUGIH5LnQjqFMWo2BJORVPYH2+hEWkxIn3tRgAMHNwIr0nTXMVD1EyVGZOsHSDMPqn2HaYrDeR5s+Rg0ezZ2WLh8n2FbdC44A/ExOms4IHcyT";
    private const string XChaChaKey =
        "pQEEAlB5RTKA0xXdA7C4iQE4QfVUAzoAARFvBIEEIFggQYqnsrAfeFFTaXGXB54YrksB6eQcctMpnaZ8rG6rMJ0B";
    private const string XChaChaEnvelope =
        "g1hLpQE6AAERbwN4I2FwcGxpY2F0aW9uL3guYml0d2FyZGVuLmNib3ItcGFkZGVkBFB5RTKA0xXdA7C4iQE4QfVUOgABOIECOgABOIAgoQVYGLfQrYHVWxRxO6A8m/yp5DPbBIn3h8nijlhQj4jFwDLWfFz7le1Oy8dTls5vdEFg/FjjsPvXicI2bdb5KDdJCz/YkEu0kqjpQwdCcALpJLVJwgQQeKIeU2klBHEPZjnlLpRRXeCUp5c5BYQ=";
    private const string WrongNamespaceKey =
        "pQEEAlDLIx+izSLk9h9sVjHFzpKoAwMEgQQgWCDWM3iwTX2/LHTIaXS0cPIKCYFZethtKyD6Pucdt4fkGQQEBAQ=";
    private const string WrongNamespaceEnvelope =
        "g1hHpQEDA3gjYXBwbGljYXRpb24veC5iaXR3YXJkZW4uY2Jvci1wYWRkZWQEUMsjH6LNIuT2H2xWMcXOkqg6AAE4gQI6AAE4gCChBUyoF/oGEm+lJYrjjgdYUGIH5LnQjqFMWo2BJORVPYH2+hEWkxIn3tRgAMHNwIr0nTXMVD1EyVGZOsHSDMPqn2HaYrDeR5s+Rg0ezZ2WLh8n2FbdC44A/ExOms4IHcyT";
    private const string BlobWrappingKey =
        "ytx2yTeNHMbFXIV0Et+PdH12TP6Od/SSJPryvQPqh3xacJI6Z1f3fyRjvNa5mhq/jncIN6KRkv+2j3EaS2D9cA==";
    private const string Blob =
        """
        {"format_version":1,"wrapped_cek":"2.lWM2PaWJINJGmKz4FMN8ew==|bZ5qtkbxjniS1098TVzm63IKQOUgffznGkPP9LqvT5i7Y9wLjlhpxAB2h3icZvgGGtlMBWv5I21GnlcNjG830EBFyC+VaaeJtJoslu0+zpo=|jy4zv45oVDgbBV9N+E38I1KKHgMbZ+agJvGgHH+82Ls=","envelope":"g1hHpQEDA3gjYXBwbGljYXRpb24veC5iaXR3YXJkZW4uY2Jvci1wYWRkZWQEUOsIztihvsPzeLfnHjp76pY6AAE4gQI6AAE4gAGhBUzhTmCubZnEmR36ZJtYcUPFbv7gfSbFKNpQVoO/LB0Rc+xusns6bnK5oX972HnKQ6JRX4lYGrHoXxQFU15WJFqEVFR9QJf3wb3UjdVQ9d0aIGZuPr3H+TGr8rNk0UrEDcPsPrLEoEMkPgXqCwpd9aevAJM/6UqnzsqEK4NSBBTT"}
        """;
    private const string LoginKey =
        "pQEEAlAPiJuk0g1gP+wJaLiQu5I8AwMEgQQgWCAj4jncSOTYNONjGNiV6dS5cI0dHd2CT+WZd+U4Ico24wQEBAQ=";
    private const string LoginEnvelope =
        "g1hHpQEDA3gjYXBwbGljYXRpb24veC5iaXR3YXJkZW4uY2Jvci1wYWRkZWQEUA+Im6TSDWA/7AlouJC7kjw6AAE4gQI6AAE4gAGhBUz9wJ+LiuSbPq/KWCdZAvXL/naP/T1Nwq6W5PifCb3wLwRX9GG3+q1E6LyKy4CXFUPTqo6H8zprGTa37Zi+Jim3/B2VUSwU2TWx/tks4w5uSD8kMlGFst3FDp6Z5kIYJqhdU/QTZ+7a7AqSPknMjCqvyQ5uOP+MfXm2K8atZrrudZExbprYD028P0zaJlSZYyshziyZvZ0PRNu3JI/4gAd+HmCL9/xCiraq+d43CSo8JLhcD5OY+2BB3wrjwLGGcmPrSMfMN4/OvYWZhm03bJUli3tLhJ9Q8GWydCyukg2pw7DuQu0BAAM6tMAOOfuRXw/X2cKoH9TWBlstsb8l9ILKJBqWQzn9dIWlphyCq/7bBsUyk9W828e6B7uYJIpkdTXRqmmyWdvgtZXFoDDYnoVBskngsefHtkI4G0CFSnNPO6T69aJHSSDAxwHGZpkoXXA8AYl5WmDcLmj9luODqEnc9GcqPvwHIPG5g8pkWZvO171yJKtj4tiSgjwOYa5b52XePsP6HZvu92Tx2Ttz50ic+NXvvLIhzRb9dGdUaiJtqK+apBl4DYyyU/2BMcDN5YTqCh3C3/dy8LXua52uMy6A8OkGpB/3vWtdIUYgkj7+AJ6iVTTW5fcveG7xk56icr0iBMf66W1EnHXov2/ElzumXoTWJSOl0+kr0FnxLv3JlhJ3cm3k5qQSIpYX19cUyMh+yGAvQ7bmemailRXEeXUbFSFQF78oWciqVOrLtIREaOMK27lM+jcWm9btjsIRxLuyFD5EJBoTgOlA+kZMn4pFWz2AEywVloyeXTBzNSnuUF7CiXorG5V3XGm9sPubbibQkqjMt4y0oFtngqHXKnKfvSUZ5+o6lhYOGYNK2TiBIJgAXMB8Sfo1J/45zWtKSKWsa2mdKGQ9tm8Kr+O/8I0zegdrWyUS7kYwDzKJj1TGxRQLVLwgzNYCK+oXvmpkC2KIQ/lPg+/zMVW7w9WpycDiC5EacgEedlXdSA5dtiA2RlHnBrK764JJ1PPAGFtUn3lwbsae";

    [Fact]
    public void Unseals_the_official_aes_gcm_vector()
    {
        using var key = Key(AesKey);
        Assert.Equal(DataEnvelopeAlgorithm.Aes256Gcm, key.Algorithm);

        var value = DataEnvelope.Unseal(AesEnvelope, key, expectedContentNamespace: -1);

        Assert.Equal("1", value.Get("version").AsText());
        Assert.Equal(123, value.Get("content").Get("field").AsInt());
    }

    [Fact]
    public void Unseals_the_official_legacy_xchacha20_vector()
    {
        using var key = Key(XChaChaKey);
        Assert.Equal(DataEnvelopeAlgorithm.XChaCha20Poly1305, key.Algorithm);

        var value = DataEnvelope.Unseal(XChaChaEnvelope, key, expectedContentNamespace: -1);

        Assert.Equal("1", value.Get("version").AsText());
        Assert.Equal(123, value.Get("content").Get("field").AsInt());
    }

    [Fact]
    public void Another_namespace_is_refused()
    {
        using var key = Key(WrongNamespaceKey);

        TestData.AssertFails<CryptoError.MalformedEncString>(
            () => DataEnvelope.Unseal(WrongNamespaceEnvelope, key, DataEnvelope.VaultItemNamespace));
    }

    [Fact]
    public void Unseals_the_official_sealed_cipher_blob_vector()
    {
        using var wrappingKey = SymmetricKeyPair.FromCombined(Convert.FromBase64String(BlobWrappingKey));

        var value = DataEnvelope.UnsealBlob(Blob, wrappingKey);

        Assert.Equal("1", value.Get("version").AsText());
        var content = value.Get("content");
        Assert.Equal("Test Cipher", content.Get("name").AsText());
        Assert.Equal("Some notes", content.Get("notes").AsText());
        Assert.Equal("secureNote", content.Get("typeData").Get("type").AsText());
        Assert.Equal(0, content.Get("typeData").Get("secureNoteType").AsInt());
    }

    [Fact]
    public void Unseals_the_official_login_vector()
    {
        using var key = Key(LoginKey);

        var content = DataEnvelope.Unseal(LoginEnvelope, key).Get("content");

        Assert.Equal("Test Login", content.Get("name").AsText());
        var typeData = content.Get("typeData");
        Assert.Equal("login", typeData.Get("type").AsText());
        Assert.Equal("testuser@example.com", typeData.Get("username").AsText());
        Assert.Equal("p@ssw0rd123", typeData.Get("password").AsText());
        Assert.Equal("2024-01-15T12:00:00Z", typeData.Get("passwordRevisionDate").AsText());
        var uri = typeData.Get("uris").AsList()![0];
        Assert.Equal("https://example.com/login", uri.Get("uri").AsText());
        Assert.Equal(0, uri.Get("match").AsInt());
        var passkey = typeData.Get("fido2Credentials").AsList()![0];
        Assert.Equal(42, passkey.Get("counter").AsInt());
        Assert.True(passkey.Get("discoverable").AsBool());
        var field = content.Get("fields").AsList()![0];
        Assert.Equal(3, field.Get("type").AsInt());
        Assert.Equal(100, field.Get("linkedId").AsInt());
        Assert.Equal("old-password-1", content.Get("passwordHistory").AsList()![0].Get("password").AsText());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_sealed_blob_opens_again(bool v2)
    {
        using var key = v2 ? V2Key() : SymmetricKeyPair.FromCombined(TestData.Ascending(0, 64));
        var payload = CborValue.Map(
            (CborValue.Text("version"), CborValue.Text("1")),
            (CborValue.Text("content"), CborValue.Map(
                (CborValue.Text("name"), CborValue.Text("Round Trip")),
                (CborValue.Text("notes"), CborValue.Null))));

        var blob = DataEnvelope.SealBlob(payload, key);

        Assert.Equal(payload, DataEnvelope.UnsealBlob(blob, key));
    }

    [Fact]
    public void A_changed_envelope_or_another_key_is_refused()
    {
        var (envelope, key) = DataEnvelope.Seal(CborValue.Text("secret"));
        using (key)
        {
            var changed = Convert.FromBase64String(envelope);
            changed[^1] ^= 1;
            TestData.AssertFails<CryptoError.MacMismatch>(
                () => DataEnvelope.Unseal(Convert.ToBase64String(changed), key));

            using var sameId = new ContentEncryptionKey(key.Algorithm, key.KeyId, RandomNumberGenerator.GetBytes(32));
            TestData.AssertFails<CryptoError.MacMismatch>(() => DataEnvelope.Unseal(envelope, sameId));

            using var otherId = new ContentEncryptionKey(key.Algorithm, RandomNumberGenerator.GetBytes(16), key.Key);
            TestData.AssertFails<CryptoError.MalformedEncString>(() => DataEnvelope.Unseal(envelope, otherId));

            using var otherAlgorithm = new ContentEncryptionKey(DataEnvelopeAlgorithm.Xaes256Gcm, key.KeyId, key.Key);
            TestData.AssertFails<CryptoError.MalformedEncString>(() => DataEnvelope.Unseal(envelope, otherAlgorithm));
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("not base64")]
    [InlineData("gA==")]
    [InlineData("g0CgQA==")]
    public void A_malformed_envelope_is_refused(string envelope)
    {
        using var key = Key(AesKey);

        TestData.AssertFails<CryptoError.MalformedEncString>(() => DataEnvelope.Unseal(envelope, key));
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"format_version":2,"wrapped_cek":"2.a|b|c","envelope":""}""")]
    [InlineData("""{"format_version":"1","wrapped_cek":"2.a|b|c","envelope":""}""")]
    [InlineData("""{"format_version":1,"wrapped_cek":7,"envelope":""}""")]
    public void A_malformed_blob_is_refused(string blob)
    {
        using var key = SymmetricKeyPair.FromCombined(TestData.Ascending(0, 64));

        TestData.AssertFails<CryptoError.MalformedEncString>(() => DataEnvelope.UnsealBlob(blob, key));
    }

    private static ContentEncryptionKey Key(string encoded) =>
        ContentEncryptionKey.Parse(Convert.FromBase64String(encoded));

    private static SymmetricKeyPair V2Key() => SymmetricKeyPair.FromCombined(
        VaultV2.EncodeKey(RandomNumberGenerator.GetBytes(16), RandomNumberGenerator.GetBytes(32)));
}
