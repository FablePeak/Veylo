# Triwarden port: progress

Plan: [triwarden-port.md](triwarden-port.md). One section per phase.

## Phase 0: Foundation and technical gates

**Status (2026-12-26): G1, G2, G3, G5, G6 and G7 passed. G4 has not been run** (deferred by the user to Phase 8).

### Done

- Upstream cloned to `%USERPROFILE%\Downloads\triwarden-upstream` at `cbe3750ac4b1b4ee2fb28f27f56993a8fe053a61`.
- New projects, added to `Veylo.slnx`: `Veylo.Crypto`, `Veylo.Vault`, `Veylo.Bridge`, `Veylo.BrowserHost`, `Veylo.Crypto.Tests`, `Veylo.Vault.Tests`. `Veylo` now references `Veylo.Vault`.
- Data files copied byte for byte from upstream's git objects and embedded: `eff_large_wordlist.txt` (7,776 lines), `public_suffixes.txt` (10,133 rules), `VaultV2.json`. `.gitattributes` keeps their bytes (upstream stores them with CRLF).
- Three tests check that the embedded files are there and complete.
- `THIRD_PARTY_NOTICES.md`.
- `BouncyCastle.Cryptography` 2.7.0 (MIT) added to `Veylo.Crypto`.

### Project documents (user decision 2)

- **`AGENTS.md`: the user said not to write anything to it** (2026-12-26). It is unchanged, so it still says that Veylo stores no secrets, saves nothing to disk and makes no network call, that texts are in English, and its folder table does not list the new projects. These contradict the plan from Phase 3 on (secrets and network), Phase 5 (disk) and Phase 6 (Vietnamese). Do not edit it without a new request.
- **`README.md`: the user approved the new wording about secrets, disk, network and languages** (2026-12-26). Its lists are everything the finished port may connect to or write; anything else needs approval first.

### Gates

Each gate is a trial program published with Native AOT and run as the real exe, on Windows 10 build 19045. None reported an `IL` warning. The programs are outside the repository, in `%USERPROFILE%\Downloads\veylo-gates`.

| Gate | Result | Measured | Not run or not covered |
| --- | --- | --- | --- |
| G1 BouncyCastle | **Passed** | Argon2id vector from the plan matches; 64 MiB, t=3, p=4 took 315 to 344 ms in 5 runs (limit 2,000 ms). `VaultV2.json`: signing key opens, both ML-DSA-44 signatures verify, a changed one is refused, RSA keys match. Ed25519 (RFC 8032 test 1) and ChaCha20-Poly1305 (RFC 8439) match | HChaCha20 and the DataEnvelope vectors (Phase 2) |
| G2 Private CA | **Passed** | Right CA and host accepted. Refused: wrong CA, certificate of another host, request to a host the certificate does not name, expired, no server-authentication purpose | Intermediate CA only as a chain check, not over a connection (a Windows test server would have to add it to the certificate store) |
| G3 Clipboard | **Passed** | AwAUI's `SetDataAsync` writes `ExcludeClipboardContentFromMonitorProcessing` under that exact name. Another process can paste the text. After 30 s an unchanged clipboard is cleared, a newer text is left alone. Win+V, on screen and through `Clipboard.GetHistoryItemsAsync`: the normally copied control strings are listed, the two strings copied with the format are not, and Ctrl+V pastes the last of them | A text rewritten by another program loses the format (see Phase 8 below) |
| G4 Windows Hello | **Not run** | Windows Hello is not set up on this machine: `KeyCredentialManager.IsSupportedAsync` is false and `UserConsentVerifier` reports `DeviceNotPresent`. The WinRT interop works as far as that call and a buffer round trip | Creating a key, signing twice, the dialog's position. Deferred by the user (2026-12-26): run it before the Windows Hello work of Phase 8; it needs a Windows Hello PIN first |
| G5 SSO callback | **Passed** | Opened through Windows, and redirected by a local page in Microsoft Edge (the user pressed "Open"), the address reached the running instance through `UseSingleInstance` with its query unchanged (1,500-character code). The earlier registry state (no key) was restored. From Edge the app window did **not** come to the foreground (opened through Windows it did) | Other browsers; a real identity provider (no test server) |
| G6 Screen capture | **Passed** | `TryGetPlatformHandle` gives the `HWND`. With `WDA_EXCLUDEFROMCAPTURE` a screenshot shows 0 pixels of the window and of an open popup (drawn inside the window); both show again without it | Native tray and context menus; remote desktop tools |
| G7 QR | **Passed** | ZXing.Net 0.16.11 (Apache-2.0) with AwAUI's PNG decoder reads an `otpauth` code: small, inside a 4K image (243 ms), light on dark, turned, transparent background, `otpauth-migration` | Images were made by ZXing's own encoder; no code from another generator was tried |

### Deliberate differences from the plan

- **G2 / Phase 3**: the plan names `CertificateChainPolicy` with `CustomRootTrust`. That works, but it drops the system roots (a public certificate is then refused), while upstream `ServerTrust.swift` keeps them. Use a `RemoteCertificateValidationCallback` instead: accept when there is no policy error; when the only error is the chain, build a second chain with `CustomRootTrust`, the added CA, the server-authentication purpose and the intermediates the server sent; never accept a name mismatch. Both ways passed the same refusal tests. `ClientWebSocket` (LiveSync) needs the same callback.

### Findings for later phases

- **Phases 1 and 2**: Argon2id in BouncyCastle took 1.25 s at 256 MiB, t=3, p=4 and 3.2 s at 512 MiB, t=4, p=4. The largest settings the plan allows would take much longer: derive keys off the UI thread and show progress.
- **Phase 3**: Windows delivers the SSO callback as `bitwarden://sso-callback/?…`, with a `/` added. Read it with `Uri` (upstream reads the query items), never compare a string prefix. `IAppActivationService.Activated` receives it too. After a redirect from the browser the app window stayed behind, although `UseSingleInstance` activates the main window by default: bring it forward or tell the user to return to it (a possible fix, not tried: the second instance calls `AllowSetForegroundWindow` before it hands the address over).
- **Phases 6 and later**: AwAUI 0.3.24 warns `AW1010` when a `[State]` backing field is read or written directly, and warnings are errors here. Use the generated property (`_menuOpen` gives `MenuOpen`).
- **Phase 8, clipboard**: no P/Invoke is needed to set the text; `GetClipboardSequenceNumber` is needed for "clear only if unchanged" (upstream uses `changeCount`). Observed on this machine: a remote desktop client (`remoting_desktop.exe`) rewrote the clipboard during a test. A remote desktop session can therefore carry a copied secret to the other device despite the exclusion format, and then the unchanged test keeps the app from clearing it. The clipboard history also held one test string of an earlier run that had only ever been copied with the exclusion format (recorded at 03:36:48, during the runs that `remoting_desktop` disturbed): most likely a rewrite without the format, though the history does not name the writer. Say so in `docs/SECURITY.md`, and decide whether to also clear when the text is still ours.
- **Phase 8, screen capture**: hiding a window from capture is expected to hide it from remote desktop tools as well (not tested). It stays off by default.
- **Phase 8, Windows Hello**: the WinRT calls can be made with `[GeneratedComInterface]` (IDs and method order from the Windows SDK headers), without a Windows target framework or another package.
- **Phase 9**: composite a transparent image over white before reading a QR code. Add ZXing.Net and its Apache-2.0 license text to `THIRD_PARTY_NOTICES.md` when the package is added.
- **Phase 14**: `extension/` is not created yet, and the app does not reference `Veylo.Bridge` yet.
- **Upstream clone**: this machine has `core.autocrlf=true`, so checked-out text files may differ in line endings. Use `git show <commit>:<path>` where exact bytes matter.

### Swift file → C# file

None: Phase 0 ports no feature.

### Tests

The 20 tests that existed still pass. 3 new tests for the embedded files. No upstream test is ported yet.

Checks on 2026-12-26: `dotnet build` 0 warnings, 0 errors; `dotnet test` 23 passed; `dotnet awaui check src/Veylo` clean; publishing `Veylo.Desktop` gives only the expected `IL2104` for the DataGrid, and the published exe opened its window and closed with exit code 0; publishing `Veylo.BrowserHost` gives no warning.

### Test server

Pending (user, 2026-12-26). Needed to finish Phase 3 (see there).

## Phase 1: V1 cryptography

**Status (2026-12-26): done.** When it was finished, `dotnet test tests/Veylo.Crypto.Tests` gave 106 passed (104 new), 0 warnings. Every vector in the plan matches.

"Done when": every ported vector passes; one flipped bit anywhere in the IV, the ciphertext or the MAC is refused (every bit is tried); a test checks that no exception contains the plaintext.

### Swift file → C# file

Upstream paths are under `Packages/VaultCore/Sources`; the C# files are in `src/Veylo.Crypto`.

| Swift | C# |
| --- | --- |
| `TriCrypto/CryptoError` | `CryptoError.cs` |
| `TriCrypto/KDF` | `KdfConfig.cs`, `Kdf.cs` |
| `TriCrypto/SymmetricKeys` | `SymmetricKeyPair.cs` |
| `TriCrypto/EncString` (with `EncArrayBuffer`) | `EncString.cs`, `EncArrayBuffer.cs` |
| `TriCrypto/RSA`, `PublicKey` | `Rsa.cs`, `Fingerprint.cs` |
| `TriCrypto/SendCrypto` | `SendCrypto.cs` |
| `TriCrypto/TOTP` | `Totp.cs` |
| `TriCrypto/PasswordGenerator` | `PasswordGenerator.cs`, `PassphraseGenerator.cs`, `UsernameGenerator.cs`, `PinGenerator.cs`, `GeneratorJsonContext.cs` |
| `TriCrypto/Passkey` | `Passkey.cs`, `CborValue.cs` (encoder), `Base64Text.cs` |
| `TriCrypto/SSHKeyGenerator` | `SshKeyPair.cs` |
| `SSHAgent/SSHPrivateKey`, `SSHWire` | `SshPrivateKey.cs`, `SshWire.cs` |
| `SSHAgent/BigMod` | Not ported: only signing needed it |

### Tests

| Upstream file | Ported | Left out |
| --- | --- | --- |
| `CryptoVectorTests` | 14 of 14 | |
| `GeneratorTests` | 8 of 8 | |
| `PasskeyTests` | 7 of 7 | |
| `PublicKeyTests` | 3 of 3 | |
| `SSHAgentTests` (key reading) | 2 of 8 | `bigMod`: `BigMod` is not ported. The other 5 test the SSH agent, which is dropped |

The SSH tests run the Windows OpenSSH client (`%SystemRoot%\System32\OpenSSH\ssh-keygen.exe`) and make their keys at test time, as upstream does. Added: tests for the KDF limits and salt rules, the tamper and no-plaintext conditions, RSA types 3 to 6, Send keys and the fingerprint phrase (reference values computed with Node's crypto module).

### Deliberate differences

- `SshPrivateKey` reads the public half and does not sign (the agent is dropped). It still refuses a broken private half: Ed25519 length, ECDSA scalar range, RSA import by Windows.
- Random picks use `RandomNumberGenerator.GetInt32` and `Shuffle`, which already reject, instead of a hand-written loop.
- `CryptoError.CipherFailure` replaces `commonCrypto(status)`.
- RSA keys are read by .NET, which also checks the algorithm identifier that upstream's DER walk skips.
- `CborValue` only encodes, which is all passkeys need. Phase 2 adds the reading (`CborDecoder.cs`).
- The V2 parts of the constants above (type 7, the `[7]` file buffer, a V2 key refusing type 2) were added by Phase 2.
- A passkey's time comes from `TimeProvider`, its id from `RandomNumberGenerator`, and a stored key that is not P-256 is refused.
- `SymmetricKeyPair` is disposable: disposing clears the key, and later use throws.

### Not verified

- No relying party and no other Bitwarden client has read a passkey or an SSH key made here.
- This code has not run under Native AOT. The app publishes (only the known `IL2104`) and starts, but nothing in it calls `Veylo.Crypto` yet, so that shows only that the build analyzers have nothing to report.

## Phase 2: V2 cryptography

**Status (2026-12-26): done.**

- `VaultV2.json` and the official envelope vectors pass.
- There is a test for each failing condition of `AccountKeys.Validate`.
- Hostile CBOR (huge declared lengths, deep nesting) is refused before anything large is allocated.
- No expected value was changed and no test is skipped.

### Changes to Phase 1 files

The V2 branches are those of upstream `SymmetricKeys.swift` and `EncString.swift`. V1 behaviour, the existing public signatures and the Phase 1 tests are unchanged.

| File | Members changed or added |
| --- | --- |
| `EncString.cs` | `Decrypt` (opens type 7; a V2 key is refused for type 2 before any MAC is computed), `Encrypt`, `EncryptBytes`, `Wrap`, `WrapCoseKey` (seal as text, binary, legacy key, COSE key), class comment |
| `EncArrayBuffer.cs` | `Encrypt` and `Decrypt` (`[7]` and a COSE message for a V2 key; type 2 refused for it), class comment |
| `SymmetricKeyPair.cs` | declared `partial`; `FromCombined` (another length than 64 is read as a COSE key), `Combined`, `Equals` (compares the key id), class comment. `Dispose` is unchanged and clears the V2 secret, which is the encryption key |
| `SymmetricKeyPair.V2.cs` (new) | `_keyId`, a private constructor, `IsV2` (public), `KeyId`, `FromCoseKey`, `OpenCose`, `SealCose` (internal) |

### Swift file → C# file

| Swift | C# (`src/Veylo.Crypto`) |
| --- | --- |
| `TriCrypto/CBOR.swift` | `CborValue.cs` (Phase 1's type), `CborDecoder.cs` |
| `TriCrypto/VaultV2.swift` | `VaultV2.cs`, `SymmetricKeyPair.V2.cs`, `ChaCha20.cs` (HChaCha20 and XChaCha20-Poly1305) |
| `TriCrypto/DataEnvelope.swift` | `DataEnvelope.cs` |
| `TriCrypto/AccountKeys.swift` | `AccountKeys.cs` |

### Tests

| File | Tests | Source |
| --- | --- | --- |
| `VaultV2Tests` | 27 | All 3 upstream tests, as several methods, plus refusals |
| `DataEnvelopeTests` | 18 | All 6 upstream tests (vectors copied byte for byte), plus refusals |
| `AccountKeysTests` | 18 | New: one per failing condition, with a proof built in the test |
| `CborDecoderTests` | 29 | New (upstream has none): values and hostile input |
| `CipherPrimitiveTests` | 4 | New: C2SP XAES-256-GCM vectors, draft-irtf-cfrg-xchacha HChaCha20 2.2.1 and A.3.1 |

None left out.

### Deliberate differences

- The CBOR decoder does not reserve capacity from a declared count; collections grow as items are really read.
- XChaCha20-Poly1305 uses BouncyCastle's ChaCha20-Poly1305, which .NET does not offer on Windows 10.

### Not verified

- Data written by a real V2 account: only upstream's fixtures and our own round trips. Nothing written by Veylo has been opened by Bitwarden.

## Phase 3: Reading data and signing in

**Status (2026-12-26): ported tests pass; the test-server condition is not met**, because no test server is chosen yet. Nothing here has talked to a real server.

### Swift file → C# file

| Swift | C# (`src/Veylo.Vault`) |
| --- | --- |
| `VaultwardenAPI/Models.swift` | `Models.cs`, `ModelCrypto.cs`, `SyncResponse.cs`, `SendResponse.cs`, `ServerConfig.cs`, `SealedBlobFormat.cs`, `WireObject.cs`; errors in `ApiError.cs`, `ApiErrors.cs` |
| `VaultwardenAPI/ServerEnvironment.swift` | `ServerEnvironment.cs`, `ServerAddress.cs` |
| `VaultwardenAPI/ServerTrust.swift` | `ServerTrust.cs` |
| `VaultwardenAPI/VaultClient.swift` | `VaultClient.cs`, `VaultClient.Login.cs`, `VaultClient.Sso.cs`, `VaultRequest.cs`, `Tokens.cs`: prelogin, sign-in, SSO, password hint, refresh, config, sync |
| `VaultwardenAPI/VaultClient+More.swift` | `VaultClient.TwoStep.cs`: two-step setup only |
| `VaultwardenAPI/SyncPayload.swift` | `SyncPayload.cs` |
| `VaultwardenAPI/Keyring.swift` | `Keyring.cs` |
| `Shared/Connection.swift` | `Connection.cs` (values only; keeping them on disk is Phase 5) |

The writing calls of the two client files (items, folders, attachments, Sends, account changes) belong to later phases.

### Tests

| File | Tests | Source |
| --- | --- | --- |
| `CloudLoginTests` | 22 | 4 of 5 upstream tests, and the unlock half of `passwordChangeKeepsAccountSalt` |
| `DecodingTests`, `KeyringTests` | 15, 13 | 7 of the 15 tests of `DecodingTests.swift`, plus new ones for keys, attachments, passkeys and tolerant reading |
| `TwoFactorTests` | 12 | All 7 upstream tests |
| `EnvironmentTests` | 12 | 5 of 8 upstream tests |
| `LoginTests` | 16 | New: whole sign-in (legacy and V2), its failures, hint, SSO against a fake server |
| `ClientTests` | 36 | New: headers, redirects, plain HTTP, form encoding, PKCE, refresh |
| `ServerTrustTests`, `SyncPayloadTests` | 11, 8 | New (upstream has none), certificates made in memory |

Left out, with the reason:

- `DecodingTests.rawCipherExtractsSingleItemLosslessly`: needs `CipherEditor` (Phase 4).
- The 7 tests of `SendSealTests`: they need `SendDraft` (Phase 4).
- `CloudLoginTests`, the password change itself: a later phase.
- `EnvironmentTests.messagePackFraming` (LiveSync, Phase 5); `parsesAndIgnoresPadding` and `knownBreachedPassword` (PwnedPasswords, Phase 4).
- `SSOTests` (2): they need the upstream identity provider stack and a server. `LoginTests` covers the same steps with a fake server.
- `APIErrorLocalizedDescriptionTests` (7): they check English sentences. `Veylo.Vault` returns error kinds; the wording is UI work (Phase 6).

Checks on 2026-12-26, with Phases 1, 2 and 3 together: `dotnet build` 0 warnings, 0 errors; `dotnet test` 368 passed (20 app, 202 crypto, 146 vault). A trial program outside the repository, published with Native AOT (`win-x64`) with no `IL` warning, ran a V2 sign-in with Argon2id and account keys, a sync, `Keyring`, a sealed blob and a payload edit, against a fake handler.

### Deliberate differences

- Errors are kinds (`ApiError`, `CryptoError`), not sentences.
- The client says it is `veylo` at cloud prelogin and `desktop` elsewhere, with `deviceType` 6 and `deviceName` `veylo`.
- Keys are derived off the calling thread.
- `Keyring` keeps item keys it has opened and clears them, and the organization keys, when disposed.
- Every public IPv6 literal counts as a public address for the plain-HTTP rule.
- The trusted CA file may hold several certificates.
- Private CAs are checked in a validation callback that keeps the system roots (see Phase 0).
- `SyncPayload.ReplacingCiphers` keeps array elements that are not objects.

### Not verified

- **Test server: not chosen.** Sign-in with PBKDF2, Argon2id, a wrong password, TOTP and token refresh on Vaultwarden 1.37.5 and 1.30.5 has not been tried.
- Bitwarden cloud: prelogin with the client name `veylo` has not been tried.
- SSO with a real identity provider; the browser step and the callback are not wired to the app.
- A private CA over a real TLS connection: tried in Phase 0 (G2) with its own program, not with this code; the tests here check chains only.
