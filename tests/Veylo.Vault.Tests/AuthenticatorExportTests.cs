using System.Text;
using Veylo.Crypto;

namespace Veylo.Vault.Tests;

/// <summary>Google Authenticator exports. The messages are written here byte by byte; one is an example from elsewhere.</summary>
public class AuthenticatorExportTests
{
    static readonly byte[] Secret = "Hello!\u07ad"u8.ToArray();

    static byte[] Text(int field, string value) => Bytes(field, Encoding.UTF8.GetBytes(value));

    static byte[] Bytes(int field, byte[] value) => [(byte)(field << 3 | 2), .. Varint(value.Length), .. value];

    static byte[] Number(int field, int value) => [(byte)(field << 3), .. Varint(value)];

    static byte[] Varint(long value)
    {
        List<byte> bytes = [];
        var rest = (ulong)value;
        for (; rest >= 0x80; rest >>= 7) bytes.Add((byte)(rest | 0x80));
        return [.. bytes, (byte)rest];
    }

    static byte[] Account(string name, string issuer, int algorithm = 1, int digits = 1, int type = 2, byte[]? secret = null) =>
        Bytes(1, [.. Bytes(1, secret ?? Secret), .. Text(2, name), .. Text(3, issuer),
            .. Number(4, algorithm), .. Number(5, digits), .. Number(6, type), .. Text(8, "an id of a newer app")]);

    static byte[] Batch(int size, int index, int id) => [.. Number(2, 1), .. Number(3, size), .. Number(4, index), .. Number(5, id)];

    static string Address(params byte[][] parts) =>
        "otpauth-migration://offline?data=" + Uri.EscapeDataString(Convert.ToBase64String([.. parts.SelectMany(part => part)]));

    [Fact]
    public void A_code_that_was_not_made_here_is_read()
    {
        // The example that readers of this format cite: "Hello!" and DE AD BE EF, with neither algorithm nor digits.
        var part = AuthenticatorExport.Parse(
            "otpauth-migration://offline?data=CjEKCkhlbGxvId6tvu8SGEV4YW1wbGU6YWxpY2VAZ29vZ2xlLmNvbRoHRXhhbXBsZTAC");

        var account = Assert.Single(part!.Accounts);
        Assert.Equal(("Example", "alice@google.com"), (account.Issuer, account.Name));
        Assert.Contains("secret=JBSWY3DPEHPK3PXP&", account.Link);
        Assert.Equal((0, 0, 1), (part.BatchId, part.Index, part.Size));
    }

    [Fact]
    public void An_account_becomes_a_link_that_makes_the_same_codes()
    {
        var part = AuthenticatorExport.Parse(Address(Account("Example:alex@example.com", "Example"), Batch(1, 0, 77)));

        Assert.NotNull(part);
        Assert.Equal((77, 0, 1), (part.BatchId, part.Index, part.Size));
        var account = Assert.Single(part.Accounts);
        Assert.Equal(("Example", "alex@example.com"), (account.Issuer, account.Name));
        Assert.StartsWith("otpauth://totp/Example:alex%40example.com?secret=", account.Link);
        var totp = Totp.Parse(account.Link);
        Assert.NotNull(totp);
        Assert.Equal(Secret, totp.Secret);
        Assert.Equal((6, 30, TotpAlgorithm.Sha1), (totp.Digits, totp.Period, totp.Algorithm));
    }

    [Theory]
    [InlineData(2, 2, TotpAlgorithm.Sha256, 8)]
    [InlineData(3, 1, TotpAlgorithm.Sha512, 6)]
    [InlineData(0, 0, TotpAlgorithm.Sha1, 6)]
    public void The_algorithm_and_the_digits_are_kept(int algorithm, int digits, TotpAlgorithm expected, int count)
    {
        var part = AuthenticatorExport.Parse(Address(Account("alex", "Example", algorithm, digits)));

        var totp = Totp.Parse(Assert.Single(part!.Accounts).Link)!;
        Assert.Equal((expected, count), (totp.Algorithm, totp.Digits));
    }

    [Theory]
    [InlineData("alex", "", "", "alex", "alex")]
    [InlineData("Shop: alex", "", "Shop", "alex", "Shop")]
    [InlineData("Other:alex", "Shop", "Shop", "Other:alex", "Shop")]
    [InlineData("Đăng & Co:a?b#c", "Đăng & Co", "Đăng & Co", "a?b#c", "Đăng & Co")]
    public void The_site_and_the_account_are_told_apart(string name, string issuer, string site, string account, string title)
    {
        var read = Assert.Single(AuthenticatorExport.Parse(Address(Account(name, issuer)))!.Accounts);

        Assert.Equal((site, account, title), (read.Issuer, read.Name, read.Title));
        Assert.Equal(Secret, Totp.Parse(read.Link)!.Secret);
    }

    [Fact]
    public void Accounts_whose_codes_cannot_be_made_are_named_instead()
    {
        var part = AuthenticatorExport.Parse(Address(
            Account("alex", "Counter", type: 1),
            Account("alex", "Old hash", algorithm: 4),
            Account("alex", "Later type", type: 9),
            Account("alex", "No secret", secret: []),
            Account("alex", "Good")));

        Assert.Equal("Good", Assert.Single(part!.Accounts).Issuer);
        Assert.Equal(
            [new("Counter", true), new("Old hash", false), new("Later type", false), new("No secret", false)],
            part.Unsupported);
    }

    [Fact]
    public void Long_names_do_not_make_the_link_too_long_for_the_server()
    {
        var issuer = "Đặng Thị Ánh " + new string('ỹ', 60);
        var part = AuthenticatorExport.Parse(Address(Account("ánh@example.com", issuer, algorithm: 2, digits: 2), Batch(1, 0, 77)));

        var account = Assert.Single(part!.Accounts);
        Assert.Equal((issuer, "ánh@example.com"), (account.Issuer, account.Name));
        var key = SymmetricKeyPair.FromCombined(new byte[64]);
        Assert.InRange(EncString.Encrypt(Encoding.UTF8.GetBytes(account.Link), key).ToString().Length, 1, 1000);
        Assert.InRange(EncString.Encrypt(new byte[AuthenticatorExport.LongestLink], key).ToString().Length, 1, 1000);
        Assert.InRange(EncString.Encrypt(new byte[AuthenticatorExport.LongestLink + 1], key).ToString().Length, 1001, 1100);
        var totp = Totp.Parse(account.Link);
        Assert.NotNull(totp);
        Assert.Equal(Secret, totp.Secret);
        Assert.Equal((8, 30, TotpAlgorithm.Sha256), (totp.Digits, totp.Period, totp.Algorithm));
    }

    [Fact]
    public void A_part_of_a_large_export_says_which_one_it_is()
    {
        var part = AuthenticatorExport.Parse(Address(Account("alex", "Example"), Batch(3, 2, -9)));

        Assert.NotNull(part);
        Assert.Equal((-9, 2, 3), (part.BatchId, part.Index, part.Size));
    }

    [Theory]
    [InlineData("otpauth://totp/Example?secret=JBSWY3DPEHPK3PXP")]
    [InlineData("otpauth-migration://offline")]
    [InlineData("otpauth-migration://offline?data=")]
    [InlineData("otpauth-migration://offline?data=AAAA")]
    [InlineData("otpauth-migration://offline?data=not*base64")]
    [InlineData("https://example.com/?data=AAAA")]
    public void Anything_else_is_not_an_export(string text) => Assert.Null(AuthenticatorExport.Parse(text));

    [Fact]
    public void A_damaged_export_is_refused_whole()
    {
        byte[] good = [.. Account("alex", "Example"), .. Batch(1, 0, 1)];
        Assert.NotNull(AuthenticatorExport.Parse(Address(good)));

        Assert.Null(AuthenticatorExport.Parse(Address(good[..12])));
        Assert.Null(AuthenticatorExport.Parse(Address(Account("alex", "Example"), Batch(2, 2, 1))));
        Assert.Null(AuthenticatorExport.Parse(Address([0x0a, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff])));
        for (var length = 0; length < good.Length; length++) _ = AuthenticatorExport.Parse(Address(good[..length]));
    }

    [Fact]
    public void A_plus_sign_that_became_a_space_is_read()
    {
        // FB EF BE is "++++" in Base64. The secret starts at the fifth byte: two more bring it to a multiple of three.
        byte[] secret = [1, 2, 0xfb, 0xef, 0xbe, 0xfb, 0xef, 0xbe];
        var address = Uri.UnescapeDataString(Address(Account("alex", "Example", secret: secret)));

        Assert.Contains('+', address);
        Assert.Equal(secret, Totp.Parse(Assert.Single(AuthenticatorExport.Parse(address.Replace('+', ' '))!.Accounts).Link)!.Secret);
    }

    [Fact]
    public void Neither_an_account_nor_a_part_prints_a_secret()
    {
        var part = AuthenticatorExport.Parse(Address(Account("alex", "Example")))!;

        Assert.DoesNotContain("secret", part.ToString() + part.Accounts[0], StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_new_login_holds_the_site_the_account_and_the_link()
    {
        var account = AuthenticatorExport.Parse(Address(Account("alex", "Example")))!.Accounts[0];

        var item = VaultImport.FromAuthenticator(account);

        Assert.Equal(("Example", "alex"), (item.Name, item.Username));
        Assert.Equal(account.Link, (string?)ImportFiles.Login(item)["totp"]);
    }
}
