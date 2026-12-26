using System.Globalization;
using System.Security.Cryptography;
using Veylo.Crypto;

namespace Veylo.Vault;

public sealed partial record PreloginResponse
{
    /// <summary>The settings as the key derivation takes them; it also checks their limits.</summary>
    public KdfConfig Config() => Kdf switch
    {
        0 => new KdfConfig.Pbkdf2(KdfIterations),
        1 => new KdfConfig.Argon2Id(KdfIterations, KdfMemory ?? 0, KdfParallelism ?? 0),
        _ => throw new ApiException(new ApiError.UnsupportedKdf(Kdf)),
    };
}

public sealed partial record SyncResponse
{
    public sealed partial record ProfileData
    {
        /// <summary>
        /// A V2 account has to prove its keys before a sync is taken or saved. A legacy account has nothing to check.
        /// </summary>
        public void Validate(SymmetricKeyPair userKey)
        {
            if (!userKey.IsV2)
            {
                return;
            }

            if (AccountKeys is null)
            {
                throw new ApiException(new ApiError.AccountVerificationFailed());
            }

            try
            {
                AccountKeys.Validate(userKey, PrivateKey);
            }
            catch (CryptoException error)
            {
                throw new ApiException(new ApiError.AccountVerificationFailed(), error);
            }
        }
    }

    public sealed partial record Attachment
    {
        /// <summary>
        /// The key of the file: its own, or for old attachments the item key, which is then returned as it is. A key of
        /// its own is the caller's to dispose.
        /// </summary>
        public SymmetricKeyPair FileKey(SymmetricKeyPair itemKey)
        {
            if (Key is null)
            {
                return itemKey;
            }

            var raw = EncString.Parse(Key).Decrypt(itemKey);
            try
            {
                return SymmetricKeyPair.FromCombined(raw);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(raw);
            }
        }
    }

    public sealed partial record Fido2Credential
    {
        /// <summary>The passkey in the clear, or null when it is not one that can sign here (ES256 on P-256).</summary>
        public PasskeyCredential? Decrypted(SymmetricKeyPair key)
        {
            string? Open(string? value)
            {
                if (value is null)
                {
                    return null;
                }

                try
                {
                    var text = EncString.Parse(value).DecryptString(key);
                    return text.Length == 0 ? null : text;
                }
                catch (CryptoException)
                {
                    return null;
                }
            }

            if (Open(CredentialId) is not { } credentialId
                || Open(KeyValue) is not { } keyValue
                || Open(RpId) is not { } rpId
                || (Open(KeyAlgorithm) ?? "ECDSA") != "ECDSA"
                || (Open(KeyCurve) ?? "P-256") != "P-256")
            {
                return null;
            }

            return new PasskeyCredential
            {
                CredentialId = credentialId,
                KeyValue = keyValue,
                RpId = rpId,
                RpName = Open(RpName),
                UserHandle = Open(UserHandle),
                UserName = Open(UserName),
                UserDisplayName = Open(UserDisplayName),
                Counter = int.TryParse(Open(Counter), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var counter)
                    ? counter
                    : 0,
                Discoverable = Open(Discoverable) != "false",
                CreationDate = DateTimeOffset.TryParse(
                    CreationDate, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var created)
                    ? created
                    : DateTimeOffset.MinValue,
            };
        }
    }
}
