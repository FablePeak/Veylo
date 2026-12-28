using Veylo.Crypto;

namespace Veylo.Vault;

/// <summary>
/// Why a call to the server failed. These are kinds, not sentences: the app's two-language text table turns them into
/// what a person reads. The messages some cases carry come from the server or the operating system.
/// </summary>
public closed record ApiError
{
    /// <summary>The server address is not a usable http or https URL.</summary>
    public sealed record InvalidServerUrl : ApiError;

    /// <summary>Plain HTTP to a host that is not on the local network. Nothing was sent.</summary>
    public sealed record InsecureServerUrl : ApiError;

    /// <summary>
    /// The server answered with an error, or with <paramref name="Status"/> -1 there was no answer at all and
    /// <paramref name="Message"/> is the system's reason.
    /// </summary>
    public sealed record Http(int Status, string? Message) : ApiError
    {
        /// <summary>Set when there was no answer because the server's certificate was refused.</summary>
        public CertificateProblem? Certificate { get; init; }
    }

    /// <summary>A two-step login code is needed. The providers are Bitwarden's ids ("0" is the authenticator app).</summary>
    public sealed record TwoFactorRequired(IReadOnlyList<string> Providers) : ApiError
    {
        public bool Equals(TwoFactorRequired? other) => other is not null && Providers.SequenceEqual(other.Providers);

        public override int GetHashCode()
        {
            var hash = new HashCode();
            foreach (var provider in Providers)
            {
                hash.Add(provider);
            }

            return hash.ToHashCode();
        }

        public override string ToString() => $"{nameof(TwoFactorRequired)} [{string.Join(", ", Providers)}]";
    }

    /// <summary>Official cloud: a code was emailed; sign in again with it.</summary>
    public sealed record NewDeviceVerificationRequired : ApiError;

    /// <summary>Official cloud asked for a captcha, which this client cannot answer.</summary>
    public sealed record CaptchaRequired : ApiError;

    /// <summary>The server refused this client version: the account's encryption needs a newer one.</summary>
    public sealed record InvalidClientVersion : ApiError;

    /// <summary>The account's V2 keys did not prove themselves. There is no way around this.</summary>
    public sealed record AccountVerificationFailed : ApiError;

    /// <summary>The server uses a key-derivation type this client does not have.</summary>
    public sealed record UnsupportedKdf(int Kdf) : ApiError;

    /// <summary>Data from the server could not be read with these keys, or its key settings are not acceptable.</summary>
    public sealed record Crypto(CryptoError Error) : ApiError;

    /// <summary>The server did not send the account's encrypted user key.</summary>
    public sealed record MissingUserKey : ApiError;

    /// <summary>The server's answer could not be read. <paramref name="Detail"/> names fields, never their values.</summary>
    public sealed record UnexpectedResponse(int Status, string Detail) : ApiError;

    /// <summary>The single sign-on callback does not belong to the sign-in that was started.</summary>
    public sealed record SsoStateMismatch : ApiError;

    /// <summary>Single sign-on ended without a code. <paramref name="Reason"/> is the server's, when it gave one.</summary>
    public sealed record SsoRejected(string? Reason) : ApiError;

    /// <summary>The single sign-on account has no master password yet.</summary>
    public sealed record NoMasterPassword : ApiError;

    /// <summary>The master password does not open the user key.</summary>
    public sealed record WrongMasterPassword : ApiError;

    /// <summary>
    /// The server refused a two-step login change because its short-lived verification token ran out. Vaultwarden has
    /// no code for this, only its message.
    /// </summary>
    public bool IsExpiredVerification =>
        this is Http { Message: { } message } && message.Contains("decode verification token", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The server refused an edit because the item changed since this client read it. There is no code for this, only
    /// the message: both Bitwarden's and Vaultwarden's say the copy is "out of date".
    /// </summary>
    public bool IsRevisionConflict =>
        this is Http { Status: 400, Message: { } message } && message.Contains("out of date", StringComparison.OrdinalIgnoreCase);
}

/// <summary>A failed call, carrying its <see cref="ApiError"/>.</summary>
public sealed class ApiException(ApiError error, Exception? inner = null) : Exception(Describe(error), inner)
{
    public ApiError Error { get; } = error;

    /// <summary>For logs only. Server text stays out of the message, so that it does not travel further than intended.</summary>
    private static string Describe(ApiError error) => error switch
    {
        ApiError.Http http => $"Http {http.Status}",
        ApiError.UnexpectedResponse response => $"UnexpectedResponse {response.Status}",
        ApiError.SsoRejected => nameof(ApiError.SsoRejected),
        ApiError.Crypto crypto => $"Crypto {crypto.Error.GetType().Name}",
        ApiError.InvalidServerUrl or ApiError.InsecureServerUrl or ApiError.TwoFactorRequired
            or ApiError.NewDeviceVerificationRequired or ApiError.CaptchaRequired or ApiError.InvalidClientVersion
            or ApiError.AccountVerificationFailed or ApiError.UnsupportedKdf or ApiError.MissingUserKey
            or ApiError.SsoStateMismatch or ApiError.NoMasterPassword or ApiError.WrongMasterPassword => error.GetType().Name,
    };
}
