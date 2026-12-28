using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Veylo.Vault;

/// <summary>Why the certificate of a server was refused.</summary>
public enum CertificateProblem
{
    /// <summary>It is for another address, or the server sent none.</summary>
    OtherServer,

    /// <summary>No trusted authority stands behind it, or it is not valid now.</summary>
    NotTrusted,
}

/// <summary>Ends a connection to a server whose certificate was refused, before anything is sent to it.</summary>
internal sealed class CertificateRefusedException(CertificateProblem problem)
    : AuthenticationException($"The certificate of the server was refused: {problem}.")
{
    public CertificateProblem Problem => problem;
}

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

    /// <summary>Whether this trusts every certificate of the other, which has at least one.</summary>
    public bool Includes(ServerTrust other) => other._anchors.Count > 0
        && other._anchors.All(theirs => _anchors.Any(mine => mine.RawDataMemory.Span.SequenceEqual(theirs.RawDataMemory.Span)));

    /// <summary>Who each certificate names, for the list the user sees.</summary>
    public IReadOnlyList<string> Subjects => [.. _anchors.Select(certificate => certificate.Subject)];

    /// <summary>The check for <see cref="SslClientAuthenticationOptions"/>, or null when no certificate was added.</summary>
    public RemoteCertificateValidationCallback? ValidationCallback => _anchors.Count == 0
        ? null
        : (_, certificate, chain, errors) => Accepts(certificate as X509Certificate2, chain, errors);

    /// <summary>As <see cref="ValidationCallback"/>, for a caller that wants to say why a certificate was refused.</summary>
    /// <exception cref="CertificateRefusedException">The certificate is not accepted.</exception>
    internal bool Require(X509Certificate? certificate, X509Chain? chain, SslPolicyErrors errors) =>
        Accepts(certificate as X509Certificate2, chain, errors) ? true : throw new CertificateRefusedException(
            errors == SslPolicyErrors.RemoteCertificateChainErrors ? CertificateProblem.NotTrusted : CertificateProblem.OtherServer);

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
