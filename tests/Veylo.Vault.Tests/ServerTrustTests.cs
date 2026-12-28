using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Veylo.Vault.Tests;

/// <summary>
/// The check for a private certificate authority, on certificates made in memory. Nothing is added to a Windows
/// certificate store, and the only connection is to a listener of the test itself.
/// </summary>
public sealed class ServerTrustTests
{
    private const string ServerAuthentication = "1.3.6.1.5.5.7.3.1";
    private const string ClientAuthentication = "1.3.6.1.5.5.7.3.2";

    private static readonly DateTimeOffset s_now = DateTimeOffset.UtcNow;

    [Fact]
    public void A_leaf_of_an_added_authority_is_accepted()
    {
        using var root = Authority("Veylo test CA", null);
        using var leaf = Leaf(root, s_now.AddDays(-1), s_now.AddDays(30));
        var trust = new ServerTrust([Der(root)]);

        Assert.Equal(1, trust.CertificateCount);
        Assert.NotNull(trust.ValidationCallback);
        Assert.True(trust.Accepts(leaf, null, SslPolicyErrors.RemoteCertificateChainErrors));
    }

    [Fact]
    public void Pem_data_may_hold_more_than_one_certificate()
    {
        using var first = Authority("Veylo test CA 1", null);
        using var second = Authority("Veylo test CA 2", null);
        using var leaf = Leaf(second, s_now.AddDays(-1), s_now.AddDays(30));
        var pem = Encoding.ASCII.GetBytes(first.ExportCertificatePem() + "\n" + second.ExportCertificatePem());
        var trust = new ServerTrust([pem]);

        Assert.Equal(2, trust.CertificateCount);
        Assert.True(trust.Accepts(leaf, null, SslPolicyErrors.RemoteCertificateChainErrors));
    }

    [Fact]
    public void What_the_system_accepts_stays_accepted()
    {
        using var root = Authority("Veylo test CA", null);
        var trust = new ServerTrust([Der(root)]);

        Assert.True(trust.Accepts(null, null, SslPolicyErrors.None));
    }

    [Theory]
    [InlineData(SslPolicyErrors.RemoteCertificateNameMismatch)]
    [InlineData(SslPolicyErrors.RemoteCertificateNameMismatch | SslPolicyErrors.RemoteCertificateChainErrors)]
    [InlineData(SslPolicyErrors.RemoteCertificateNotAvailable)]
    public void Another_objection_than_the_chain_is_never_overruled(SslPolicyErrors errors)
    {
        using var root = Authority("Veylo test CA", null);
        using var leaf = Leaf(root, s_now.AddDays(-1), s_now.AddDays(30));
        var trust = new ServerTrust([Der(root)]);

        Assert.False(trust.Accepts(leaf, null, errors));
    }

    [Fact]
    public void A_leaf_of_another_authority_is_refused()
    {
        using var root = Authority("Veylo test CA", null);
        using var other = Authority("Unrelated CA", null);
        using var leaf = Leaf(other, s_now.AddDays(-1), s_now.AddDays(30));
        var trust = new ServerTrust([Der(root)]);

        Assert.False(trust.Accepts(leaf, null, SslPolicyErrors.RemoteCertificateChainErrors));
    }

    [Fact]
    public void An_expired_leaf_is_refused()
    {
        using var root = Authority("Veylo test CA", null);
        using var leaf = Leaf(root, s_now.AddDays(-30), s_now.AddDays(-1));
        var trust = new ServerTrust([Der(root)]);

        Assert.False(trust.Accepts(leaf, null, SslPolicyErrors.RemoteCertificateChainErrors));
    }

    [Fact]
    public void A_certificate_for_another_purpose_is_refused()
    {
        using var root = Authority("Veylo test CA", null);
        using var leaf = Leaf(root, s_now.AddDays(-1), s_now.AddDays(30), ClientAuthentication);
        var trust = new ServerTrust([Der(root)]);

        Assert.False(trust.Accepts(leaf, null, SslPolicyErrors.RemoteCertificateChainErrors));
    }

    [Fact]
    public void An_intermediate_the_server_sent_is_used()
    {
        using var root = Authority("Veylo test CA", null);
        using var intermediate = Authority("Veylo test intermediate", root);
        using var leaf = Leaf(intermediate, s_now.AddDays(-1), s_now.AddDays(30));
        var trust = new ServerTrust([Der(root)]);
        using var presented = new X509Chain();
        presented.ChainPolicy.ExtraStore.Add(intermediate);

        Assert.True(trust.Accepts(leaf, presented, SslPolicyErrors.RemoteCertificateChainErrors));
        Assert.False(trust.Accepts(leaf, null, SslPolicyErrors.RemoteCertificateChainErrors));
    }

    /// <summary>A server that makes its authority anew keeps the name, and the old certificate stays in the list.</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void An_authority_made_anew_under_the_same_name_is_accepted(bool oldFirst, bool keyIds)
    {
        using var old = Authority("Veylo test CA", null, keyIds);
        using var current = Authority("Veylo test CA", null, keyIds);
        using var leaf = Leaf(current, s_now.AddDays(-1), s_now.AddDays(30), keyIds: keyIds);
        var trust = new ServerTrust(oldFirst ? [Der(old), Der(current)] : [Der(current), Der(old)]);

        Assert.True(trust.Accepts(leaf, null, SslPolicyErrors.RemoteCertificateChainErrors));
        Assert.False(new ServerTrust([Der(old)]).Accepts(leaf, null, SslPolicyErrors.RemoteCertificateChainErrors));
    }

    [Fact]
    public void A_certificate_the_server_signed_itself_is_accepted_when_it_was_added()
    {
        using var root = Authority("Veylo test CA", null);
        using var own = SelfSigned();

        Assert.True(new ServerTrust([Der(own)]).Accepts(own, null, SslPolicyErrors.RemoteCertificateChainErrors));
        Assert.False(new ServerTrust([Der(root)]).Accepts(own, null, SslPolicyErrors.RemoteCertificateChainErrors));
    }

    [Theory]
    [InlineData("localhost", false, CertificateProblem.NotTrusted)]
    [InlineData("127.0.0.1", true, CertificateProblem.OtherServer)]
    [InlineData("localhost", true, null)]
    public async Task The_client_tells_why_it_refused_the_server(string host, bool added, CertificateProblem? expected)
    {
        using var own = SelfSigned();
        // Windows does not serve with a key that is only in memory.
        using var site = X509CertificateLoader.LoadPkcs12(own.Export(X509ContentType.Pkcs12), null);
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var received = AnswerAsync(listener, site);
        var environment = new ServerEnvironment.SelfHosted(new Uri($"https://{host}:{((IPEndPoint)listener.LocalEndpoint).Port}/"));
        using var client = Connection.MakeClient(environment, "device", null, added ? [Der(own)] : null);

        if (expected is null)
        {
            Assert.Equal("1700000000000", await client.RevisionDateAsync());
            Assert.StartsWith("GET /api/accounts/revision-date", await received, StringComparison.Ordinal);
            return;
        }

        var error = (await Assert.ThrowsAsync<ApiException>(() => client.RevisionDateAsync())).Error;
        var http = Assert.IsType<ApiError.Http>(error);
        Assert.Equal((-1, expected), (http.Status, http.Certificate));
        Assert.Equal("", await received);
    }

    /// <summary>Takes one connection and gives back the request that came over it; empty when none did.</summary>
    private static async Task<string> AnswerAsync(TcpListener listener, X509Certificate2 site)
    {
        using var connection = await listener.AcceptTcpClientAsync();
        await using var stream = new SslStream(connection.GetStream());
        try
        {
            await stream.AuthenticateAsServerAsync(site);
            var buffer = new byte[4096];
            var request = Encoding.ASCII.GetString(buffer, 0, await stream.ReadAsync(buffer));
            if (request.Length > 0) await stream.WriteAsync("HTTP/1.1 200 OK\r\nContent-Length: 13\r\n\r\n1700000000000"u8.ToArray());
            return request;
        }
        catch (Exception error) when (error is IOException or System.Security.Authentication.AuthenticationException)
        {
            return "";
        }
    }

    [Fact]
    public void Data_that_is_no_certificate_is_ignored()
    {
        var trust = new ServerTrust([[1, 2, 3], "-----BEGIN CERTIFICATE-----\nnot base64\n"u8.ToArray(), []]);

        Assert.Equal(0, trust.CertificateCount);
        Assert.Null(trust.ValidationCallback);
    }

    private static byte[] Der(X509Certificate2 certificate) => certificate.RawData;

    private static X509Certificate2 Authority(string name, X509Certificate2? issuer, bool keyIds = true)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(
            new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        if (keyIds) request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        if (issuer is null)
        {
            return request.CreateSelfSigned(s_now.AddDays(-60), s_now.AddDays(365));
        }

        request.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(issuer, true, false));
        using var signed = request.Create(issuer, s_now.AddDays(-50), s_now.AddDays(300), RandomNumberGenerator.GetBytes(12));
        return signed.CopyWithPrivateKey(key);
    }

    private static X509Certificate2 Leaf(
        X509Certificate2 issuer, DateTimeOffset from, DateTimeOffset to, string purpose = ServerAuthentication, bool keyIds = true)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(purpose)], false));
        if (keyIds) request.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(issuer, true, false));
        return request.Create(issuer, from, to, RandomNumberGenerator.GetBytes(12));
    }

    private static X509Certificate2 SelfSigned()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        request.CertificateExtensions.Add(names.Build());
        return request.CreateSelfSigned(s_now.AddDays(-1), s_now.AddDays(30));
    }
}
