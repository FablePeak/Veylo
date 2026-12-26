using System.Text;

namespace Veylo.Vault;

/// <summary>Maps an error body to an error kind; login challenges arrive as 400s with distinctive fields.</summary>
internal static class ApiErrors
{
    public static ApiError From(int status, ReadOnlyMemory<byte> body)
    {
        TokenErrorResponse? error = null;
        try
        {
            error = WireObject.Parse(body, TokenErrorResponse.Read);
        }
        catch (WireFormatException)
        {
            // Not an error object; the status speaks for itself.
        }

        if (error?.TwoFactorProviders is { Count: > 0 } providers)
        {
            return new ApiError.TwoFactorRequired(providers);
        }

        var text = Encoding.UTF8.GetString(body.Span);
        if (Has(text, "new device verification required") || Has(text, "device_error"))
        {
            return new ApiError.NewDeviceVerificationRequired();
        }

        if (Has(text, "hcaptcha_sitekey") || Has(text, "captcha required"))
        {
            return new ApiError.CaptchaRequired();
        }

        if (string.Equals(error?.Error, "invalid_client_version", StringComparison.OrdinalIgnoreCase))
        {
            return new ApiError.InvalidClientVersion();
        }

        var description = new[] { error?.ErrorDescription, error?.Message, error?.Error }.FirstOrDefault(field => !string.IsNullOrEmpty(field));
        return new ApiError.Http(status, description);

        static bool Has(string text, string part) => text.Contains(part, StringComparison.OrdinalIgnoreCase);
    }
}
