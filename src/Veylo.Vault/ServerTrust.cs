using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Veylo.Vault;

/// <summary>
/// Trusts the system roots plus extra CA certificates, for self-hosted servers behind a private CA. A certificate
/// that does not name the host is never accepted.
/// </summary>
public sealed class ServerTrust
{
    private const string ServerAuthentication = "1.3.6.1.5.5.7.3.1";

    private readonly X509Certificate2Collection _anchors = [];

    /// <param name="pemOrDer">CA certificates as PEM or DER data. Data that is neither is ignored.</param>
    public ServerTrust(IEnumerable<byte[]> pemOrDer)
    {
        foreach (var data in pemOrDer)
        {
            _anchors.AddRange(Load(data));
        }
    }

    public int CertificateCount => _anchors.Count;

    /// <summary>Who each certificate names, for the list the user sees.</summary>
    public IReadOnlyList<string> Subjects => [.. _anchors.Select(certificate => certificate.Subject)];

    /// <summary>The check for <see cref="SslClientAuthenticationOptions"/>, or null when no certificate was added.</summary>
    public RemoteCertificateValidationCallback? ValidationCallback => _anchors.Count == 0
        ? null
        : (_, certificate, chain, errors) => Accepts(certificate as X509Certificate2, chain, errors);

    /// <summary>
    /// Accepts what the system accepts. When the only objection is the chain, builds a second one that ends at an
    /// added certificate.
    /// </summary>
    internal bool Accepts(X509Certificate2? certificate, X509Chain? presented, SslPolicyErrors errors)
    {
        if (errors == SslPolicyErrors.None)
        {
            return true;
        }

        if (errors != SslPolicyErrors.RemoteCertificateChainErrors || certificate is null)
        {
            return false;
        }

        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.DisableCertificateDownloads = true;
        chain.ChainPolicy.ApplicationPolicy.Add(new Oid(ServerAuthentication));
        chain.ChainPolicy.CustomTrustStore.AddRange(_anchors);
        if (presented is not null)
        {
            // The intermediates the server sent.
            chain.ChainPolicy.ExtraStore.AddRange(presented.ChainPolicy.ExtraStore);
        }

        return chain.Build(certificate);
    }

    private static X509Certificate2Collection Load(byte[] data)
    {
        X509Certificate2Collection certificates = [];
        try
        {
            if (data.AsSpan().IndexOf("-----BEGIN"u8) >= 0)
            {
                certificates.ImportFromPem(Encoding.UTF8.GetString(data));
            }
            else
            {
                certificates.Add(X509CertificateLoader.LoadCertificate(data));
            }
        }
        catch (CryptographicException)
        {
            certificates.Clear();
        }

        return certificates;
    }
}
