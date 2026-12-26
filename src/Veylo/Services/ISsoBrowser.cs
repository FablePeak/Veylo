namespace Veylo.Services;

/// <summary>Opens the single sign-on page in the user's browser and waits for it to come back to the app.</summary>
public interface ISsoBrowser
{
    /// <returns>The <c>bitwarden://sso-callback</c> address the identity server redirected to.</returns>
    Task<Uri> AuthorizeAsync(Uri authorizeUrl, CancellationToken cancel);
}
