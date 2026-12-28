using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Veylo.Crypto.Tests;

/// <summary>
/// Upstream SSHKeyTests (in CryptoVectorTests.swift) and the key-reading part of SSHAgentTests.swift. Both
/// compare against ssh-keygen itself, here the OpenSSH client that Windows ships.
/// </summary>
public sealed class SshKeyTests : IDisposable
{
    private static readonly string s_sshKeygen = Path.Combine(Environment.SystemDirectory, "OpenSSH", "ssh-keygen.exe");

    private readonly string _directory = CreateKeyDirectory();

    private static string CreateKeyDirectory()
    {
        if (!OperatingSystem.IsWindows()) return Directory.CreateTempSubdirectory("veylo-ssh-").FullName;

        // OpenSSH rejects private keys that inherit read access for other users from TEMP.
        using var identity = WindowsIdentity.GetCurrent();
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(identity.User!, FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        var directory = new DirectoryInfo(Path.Combine(Path.GetTempPath(), $"veylo-ssh-{Guid.NewGuid():N}"));
        directory.Create(security);
        return directory.FullName;
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    /// <summary>The generated key must be accepted by OpenSSH: ssh-keygen derives the same public key and fingerprint.</summary>
    [Fact]
    public void Ed25519_round_trips_through_ssh_keygen()
    {
        var pair = SshKeyPair.GenerateEd25519("test@veylo");
        var path = Path.Combine(_directory, "id_ed25519");
        File.WriteAllText(path, pair.PrivateKey);

        var derived = Run("-y", "-f", path).Trim();
        var publicPrefix = string.Join(' ', pair.PublicKey.Split(' ').Take(2));
        Assert.StartsWith(publicPrefix, derived, StringComparison.Ordinal);

        Assert.Contains(pair.Fingerprint, Run("-l", "-E", "sha256", "-f", path), StringComparison.Ordinal);
    }

    /// <summary>Changing the comment (the Generator page's field) keeps the same key.</summary>
    [Fact]
    public void Ed25519_seed_keeps_the_key_across_comments()
    {
        var seed = SshKeyPair.NewEd25519Seed();
        Assert.Equal(32, seed.Length);

        var a = SshKeyPair.Ed25519(seed, "laptop");
        var b = SshKeyPair.Ed25519(seed, "");

        Assert.Equal(a.Fingerprint, b.Fingerprint);
        Assert.Equal(a.PublicKey, b.PublicKey + " laptop");
        Assert.NotEqual(a.Fingerprint, SshKeyPair.GenerateEd25519().Fingerprint);
    }

    [Fact]
    public void A_generated_key_is_read_back()
    {
        var pair = SshKeyPair.GenerateEd25519("me@host");

        var key = SshPrivateKey.Parse(pair.PrivateKey);

        Assert.Equal("ssh-ed25519", key.Type);
        Assert.Equal("me@host", key.Comment);
        Assert.Equal(pair.PublicKey, key.AuthorizedKey);
        Assert.Equal(pair.Fingerprint, key.Fingerprint);
        Assert.DoesNotContain(pair.PrivateKey, pair.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ed25519")]
    [InlineData("ecdsa", "256")]
    [InlineData("ecdsa", "384")]
    [InlineData("ecdsa", "521")]
    [InlineData("rsa", "2048")]
    [InlineData("rsa", "3072")]
    public void Parses_every_key_type(string type, string? bits = null)
    {
        var (pem, publicKey, _) = MakeKey(type, bits);

        var key = SshPrivateKey.Parse(pem);

        Assert.Equal(publicKey, key.AuthorizedKey);
        // The same file with Windows line endings reads the same.
        Assert.Equal(publicKey, SshPrivateKey.Parse(pem.ReplaceLineEndings("\r\n")).AuthorizedKey);
    }

    [Fact]
    public void Rejects_encrypted_keys()
    {
        var (_, _, path) = MakeKey("ed25519", null);
        Run("-p", "-q", "-N", "secret", "-P", "", "-f", path);

        var error = Assert.Throws<SshKeyException>(() => SshPrivateKey.Parse(File.ReadAllText(path)));

        Assert.IsType<SshKeyError.Encrypted>(error.Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("ssh-ed25519 AAAA")]
    [InlineData("-----BEGIN OPENSSH PRIVATE KEY-----\nAAAA\n-----END OPENSSH PRIVATE KEY-----\n")]
    [InlineData("-----BEGIN OPENSSH PRIVATE KEY-----\n!!!\n-----END OPENSSH PRIVATE KEY-----\n")]
    public void Other_text_is_not_a_key(string pem)
    {
        var error = Assert.Throws<SshKeyException>(() => SshPrivateKey.Parse(pem));

        Assert.IsType<SshKeyError.NotOpenSsh>(error.Error);
    }

    [Fact]
    public void A_truncated_key_is_malformed_at_every_length()
    {
        var pem = SshKeyPair.GenerateEd25519("x").PrivateKey;
        var body = string.Concat(pem.Split('\n').Where(line => !line.StartsWith('-')));
        var blob = Convert.FromBase64String(body);

        // Everything after the comment is padding, so stop before it.
        for (var length = "openssh-key-v1\0".Length; length < blob.Length - 16; length++)
        {
            var cut = "-----BEGIN OPENSSH PRIVATE KEY-----\n" + Convert.ToBase64String(blob, 0, length)
                + "\n-----END OPENSSH PRIVATE KEY-----\n";

            var error = Assert.Throws<SshKeyException>(() => SshPrivateKey.Parse(cut));
            Assert.IsType<SshKeyError.Malformed>(error.Error);
        }
    }

    private (string Pem, string PublicKey, string Path) MakeKey(string type, string? bits)
    {
        var name = $"{type}{bits}";
        var path = Path.Combine(_directory, name);
        string[] arguments = ["-t", type, "-q", "-N", "", "-C", $"{name}@test", "-f", path];
        Run(bits is null ? arguments : [.. arguments, "-b", bits]);
        return (File.ReadAllText(path), File.ReadAllText(path + ".pub").Trim(), path);
    }

    private static string Run(params string[] arguments)
    {
        Assert.True(File.Exists(s_sshKeygen), $"These tests need the Windows OpenSSH client: {s_sshKeygen}");
        var start = new ProcessStartInfo(s_sshKeygen, arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
        };
        using var process = Process.Start(start) ?? throw new InvalidOperationException("ssh-keygen did not start");
        process.StandardInput.Close();
        var errors = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"ssh-keygen {string.Join(' ', arguments)}: {errors.Result}");
        return output;
    }
}
