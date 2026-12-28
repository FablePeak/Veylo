# Triwarden port: progress

Plan: [triwarden-port.md](triwarden-port.md). One section per phase.

## Verification update (2026-12-28)

The checklists below track verification separately from implementation. A checked box means the check passed in the named environment. Unchecked boxes still need verification. Older dated measurements describe the builds used at the time.

- [x] **Regression suite**. All 1,504 .NET tests passed (223 crypto, 595 vault, 686 app). The build reported zero warnings and errors. AwAUI checks passed. The four focused countdown and preview tests passed in three consecutive runs. The extension passed 116 tests, type checking and both browser package builds.
- [x] **Windows desktop**. The OTP list and detail advanced across a period boundary. Copy matched the displayed code in Native AOT. AwAUI reported revision 0 to 1 in the same window after a markup edit. The Windows x64 build passed the startup, host and QR checks. The portable executable was 23.4 MiB and the ZIP was 12 MiB. Inno Setup was unavailable for the installer.
- [x] **Extension keyboard handling and page changes**. Edge and Chromium each passed nine runs (three cases repeated three times). The built content script ran on a local form with a simulated background worker. Browser input chose the second login and accepted a generated password. Page-generated Enter and Escape neither filled fields nor closed either menu. Replacing the page body in one operation left a single overlay and two working field icons in the accessibility tree. Firefox 162.0.1 also passed the body replacement check with the packaged extension.

- **Bitwarden US** at `76e4b5b`. An isolated Windows test session covered sign-in, refresh, sync, secure note creation, editing, trash, restore and permanent deletion. A text Send was created, edited, read anonymously and deleted. The tester confirmed the expected text in Edge InPrivate. A subsequent sync confirmed removal of the synthetic records. The free account returned HTTP 400 with a Premium requirement for both attachment and file Send uploads. The later streaming changes were tested locally.
- **Windows demo**. Clipboard history exclusion, timed clearing, an independently generated QR image imported from the clipboard, and saving the resulting login worked. The development window with 1,001 logins reported zero dropped frames across 257 frames of scrolling, with a frame time p95 of 12.965 ms.
- **Native AOT probes**. SSH key export and reparse preserved the fingerprint. Loopback TLS accepted the configured CA and custom header, and rejected a wrong CA, wrong host and expired certificate. The public breach check returned a hit for a synthetic example. The two-factor directory returned 1,654 domains. Generated vaults took 33–73 ms for 1,000 items and 305–409 ms for 10,000 items over four decodes each before the allocation changes.
- [x] **Vaultwarden on Windows**. Separate SQLite servers running 1.30.5 and 1.37.5 on loopback accepted V1 test accounts. Both passed password and KDF changes, authenticator sign-in, personal note writes, attachment transfers, anonymous Send downloads, organization imports and updates from another client. The official Bitwarden CLI also verified a password-protected export and an SSH entry on 1.37.5.
- **Still open**. Paid Bitwarden cloud uploads, live V2 interoperability, SSO, parts of account administration, additional browser integrations and several hardware checks remain open. The phase checklists give the exact scope.

### Allocation and pause measurements

Run `dotnet publish eng/Veylo.GcProbe -c Release -r win-x64 -o artifacts/gc-probe` and then `./artifacts/gc-probe/Veylo.GcProbe.exe`. The probe warms up for 50 decodes, then replaces a 250-login synthetic vault 1,800 times, keeping the previous vault alive until the next is ready. It samples the last completed GC's nonzero pause durations after each decode. It does not force collections. Multiple collections between samples may be missed. This measures the decoder separately from window rendering and network latency.

Medians of five interleaved Windows x64 runs for each build, using the same Native AOT settings and workload.

| Metric | Before heap changes | After |
| --- | ---: | ---: |
| Allocated bytes per decode on the calling thread | 3,688,621 | 1,758,992 |
| Sampled GC pause p99 | 5.202 ms | 3.334 ms |
| Range of run p99 values | 4.135–6.179 ms | 2.833–5.664 ms |
| Sum of sampled pauses per run | 2,341.75 ms | 680.86 ms |
| Gen 0 / 1 / 2 collection counts | 1,042 / 970 / 285 | 505 / 505 / 0 |
| Elapsed time | 11.88 s | 8.01 s |

The decoder now avoids splitting each encrypted field into strings and copying Base64 results. It sizes JSON dictionaries once, reuses unchanged field names and skips empty collections and redundant login record copies. File transfer buffers are 64 KiB. Uploads above 8 MiB and unknown-length uploads use private, delete-on-close encrypted files. Downloads are authenticated before the output file is opened. A legacy attachment using the item's V2 key still needs a whole-buffer COSE operation. Preview decoding is serialized and capped at 4,194,304 pixels per image. Larger files still transfer with a file icon.

### Windows x64 transfer and packaging checks

| Run | Result |
| --- | --- |
| Native AOT loopback HTTP, 96 MiB managed heap limit | A 499 MiB multipart Send peaked at 20.7 MiB working set. A simulated blob PUT of 500 MiB peaked at 19.5 MiB. Both downloaded files matched their source SHA-256. Earlier IPv4 test connections intermittently reset. The final runs used an IPv6 loopback listener with no proxy. |
| Published demo, 499 MiB Send, Windows Open and Save As dialogs | 87.9 MiB working set after startup, 154.3 MiB peak through selection and 170.2 MiB peak through saving. Final working set 145.4 MiB. The saved file matched its source SHA-256. This includes the Windows shell dialogs and excludes a live account and network transfer. The earlier 2,009 MiB and 1,509 MiB peaks were standalone array tests. |
| Single executable | 24,540,160 bytes (23.40 MiB), down from 31,739,392 bytes for the streaming build before size tuning and 29,486,592 bytes for the 0.1.0 download. The compressed host round-trip, host protocol check, native QR checks and demo startup and shutdown passed. The package optimizes for size and disables managed stack traces in Release publishes. |

## Phase 0: Foundation and technical gates

**Status (2026-12-28)** G1–G7 passed, including a desktop unlock with Windows Hello.

### Done

- Upstream cloned to `%USERPROFILE%\Downloads\triwarden-upstream` at `cbe3750ac4b1b4ee2fb28f27f56993a8fe053a61`.
- New projects, added to `Veylo.slnx`: `Veylo.Crypto`, `Veylo.Vault`, `Veylo.Bridge`, `Veylo.BrowserHost`, `Veylo.Crypto.Tests`, `Veylo.Vault.Tests`. `Veylo` now references `Veylo.Vault`.
- Data files copied byte for byte from upstream's git objects and embedded: `eff_large_wordlist.txt` (7,776 lines), `public_suffixes.txt` (10,133 rules), `VaultV2.json`. `.gitattributes` keeps their bytes (upstream stores them with CRLF).
- Three tests check that the embedded files are there and complete.
- `THIRD_PARTY_NOTICES.md`.
- `BouncyCastle.Cryptography` 2.7.0 (MIT) added to `Veylo.Crypto`.

### Project documents (user decision 2)

- **`AGENTS.md`: the user said not to write anything to it** (2026-12-26). It is unchanged, so it still says that Veylo stores no secrets, saves nothing to disk and makes no network call, that texts are in English, and its folder table does not list the new projects. These contradict the plan from Phase 3 on (secrets and network), Phase 5 (disk) and Phase 6 (Vietnamese). Do not edit it without a new request.
- **`README.md`: the user approved the new wording about secrets, disk, network and languages** (2026-12-26). Its lists are everything the finished port may connect to or write; anything else needs approval first. The lists are in `docs/PRIVACY.md` since 2026-12-28.

### Gates

Each gate is a trial program published with Native AOT and run as the real exe, on Windows 10 build 19045. None reported an `IL` warning. The programs are outside the repository, in `%USERPROFILE%\Downloads\veylo-gates`.

| Gate | Result | Measured | Not run or not covered |
| --- | --- | --- | --- |
| G1 BouncyCastle | **Passed** | Argon2id vector from the plan matches; 64 MiB, t=3, p=4 took 315 to 344 ms in 5 runs (limit 2,000 ms). `VaultV2.json`: signing key opens, both ML-DSA-44 signatures verify, a changed one is refused, RSA keys match. Ed25519 (RFC 8032 test 1) and ChaCha20-Poly1305 (RFC 8439) match | HChaCha20 and the DataEnvelope vectors (Phase 2) |
| G2 Private CA | **Passed** | Right CA and host accepted. Refused: wrong CA, certificate of another host, request to a host the certificate does not name, expired, no server-authentication purpose | Intermediate CA only as a chain check, not over a connection (a Windows test server would have to add it to the certificate store) |
| G3 Clipboard | **Passed** | AwAUI's `SetDataAsync` writes `ExcludeClipboardContentFromMonitorProcessing` under that exact name. Another process can paste the text. After 30 s an unchanged clipboard is cleared, a newer text is left alone. Win+V, on screen and through `Clipboard.GetHistoryItemsAsync`: the normally copied control strings are listed, the two strings copied with the format are not, and Ctrl+V pastes the last of them | A text rewritten by another program loses the format (see Phase 8 below) |
| G4 Windows Hello | **Passed** (2026-12-28) | Native AOT created, used and removed a temporary credential. The desktop session reopened a disposable Vaultwarden account after Win+L. | The tester confirmed dialog placement. Enrollment was removed. |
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
- **Phase 8, Windows Hello** uses the Windows SDK projections in the desktop project targeting `net11.0-windows10.0.19041.0`.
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

### Verification checklist

- [x] Native AOT exercised real crypto paths in the SSH, vault decode and encrypted transfer probes. Windows OpenSSH also accepted the generated Ed25519 key in the test suite.
- [x] Read Veylo's Ed25519 entry using Bitwarden CLI 2026.11.2 on Vaultwarden 1.37.5. The public key matched, the private key had an OpenSSH header and the fingerprint field was present.
- [ ] Use a Veylo passkey with a relying party.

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

### Verification checklist

- [x] Verify V2 against upstream fixtures and local round trips.
- [ ] Read records from a live V2 account and open Veylo's V2 output in another Bitwarden client.

## Phase 3: Reading data and signing in

**Status (2026-12-28)** Bitwarden US and Vaultwarden sign-in passed. SSO still needs an identity provider.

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

### Verification checklist

- [x] Bitwarden US prelogin, sign-in and token refresh with the app's current client name, `desktop`. The old plan mentioned `veylo`, which the app does not send.
- [x] Exercise private CA validation over loopback TLS, including negative cases.
- [x] Sign in to Vaultwarden 1.37.5 and 1.30.5 with PBKDF2 and Argon2id, reject an incorrect test password, exchange a refresh token and sign in with a fresh authenticator code. See Phase 12 for KDF changes.
- [ ] Complete SSO with a real identity provider and callback.

## Phase 4: Writing data

**Status (2026-12-28)** Note and text Send writes passed on Bitwarden US and Vaultwarden. File transfers passed on Vaultwarden.

| Swift file | C# file |
| --- | --- |
| `VaultwardenAPI/CipherBlob.swift` | `CipherBlob.cs` |
| `VaultwardenAPI/CipherEditor.swift` | `CipherEditor.cs`, `CipherEdit.cs`, `CipherCompatibility.cs` |
| `VaultwardenAPI/VaultClient.swift` (writing calls) | `VaultClient.Writes.cs` |
| `VaultwardenAPI/VaultClient+More.swift` | `VaultClient.Account.cs`, `AccountModels.cs` |
| `VaultwardenAPI/Send.swift` | `Send.cs` |
| `VaultwardenAPI/DocumentFields.swift` | `DocumentFields.cs` |
| `VaultwardenAPI/DomainRules.swift` | `DomainRules.cs` |
| `VaultwardenAPI/PublicSuffix.swift` | `PublicSuffix.cs` |
| `VaultwardenAPI/URIMatch.swift` | `UriMatch.cs` |
| `VaultwardenAPI/PwnedPasswords.swift` | `PwnedPasswords.cs` |
| `VaultwardenAPI/SyncBatch.swift` | `SyncBatch.cs` |
| `VaultwardenAPI/ImportExport.swift` (the field walk only) | `CipherFields.cs`; import and export are Phase 13 |

`WireJson.cs` is new: the `JsonNode` helpers the writing code shares.

### Tests

| File | Source |
| --- | --- |
| `CipherBlobTests`, `CipherBlobVectors` | 6 of 7 upstream tests with the eight official vectors, and one new (unknown CBOR content survives an edit) |
| `CipherCompatibilityTests` (with `CipherWriteBodyTests`) | 12 of 13 upstream tests |
| `DocumentTypesTests` | 6 of 9 upstream tests |
| `DomainRulesTests` (with `PublicSuffixTests`), `SendSealTests` (with `SyncBatchTests`) | All upstream `DomainRules`, `PublicSuffix` and `SyncBatch` tests; the 7 `SendSealTests` Phase 3 left; new ones for sealing and Send links |
| `DecodingTests` | `rawCipherExtractsSingleItemLosslessly`, left by Phase 3 |
| `PwnedPasswordsTests` | `parsesAndIgnoresPadding`; `knownBreachedPassword` against a fake server instead of the live service; a refused request |
| `WriteClientTests` | New: the two "Done when" tests (all 8 types written back unchanged with their unknown fields; a batch with an unknown item makes no request), and the routes, attachments, download links and Send access |

Left out, with the reason:

- `importsAccountEncryptedJSONWithSealedBlobItems`, `unknownTypeCannotBecomeAPartialExport`, `exportAndImportRoundTripTheDocument`, and the export halves of `unsealsEditAndExportOnV2Argon2idBlobAccountVector` and `nullableCipherNameDoesNotBlockOtherItems`: import and export are Phase 13.
- `keePassKeepsEveryProperty`: KeePass is not ported.
- `searchTokensNameEachType`: search is Phase 9.

### Changes to Phase 3 code

- `VaultRequest` has a `Timeout` (60 seconds). `VaultClient` applies it to each request, and `HttpClient.Timeout` is now infinite, so that file transfers can take 10 minutes.
- `CallAsync` in `VaultClient.TwoStep.cs` accepts no body.

### Deliberate differences

- A bulk action takes a `CipherBatch`, which only exists after every item passed the check, so that a batch cannot be sent unchecked.
- Extra headers go to a download link only when scheme, host and port match the server (upstream compares the host).
- A file name or attachment key with a quote or a line break is refused before it reaches a multipart request.
- `DocumentFields` and `DeviceInfo` carry no English titles; the app words them.

### Verification checklist

- [x] Create, edit, trash, restore and permanently delete a synthetic secure note on Bitwarden US. Create, edit, read anonymously and delete a text Send.
- [x] Check the public breach API with synthetic data.
- [x] On Vaultwarden 1.30.5 and 1.37.5, create, edit, trash and restore a secure note. Read the restored contents in the 1.37.5 web vault. Verify the edited text Send anonymously, permanently delete the fixtures and sync both accounts back to zero items and zero Sends. The 1.37.5 web vault also showed an empty vault after cleanup.
- [ ] Complete a paid attachment and file Send round trip, including Azure upload and file access. The free plan rejected both uploads before transfer.

Checks on 2026-12-26: `dotnet build` 0 warnings, 0 errors; `dotnet test` 494 passed (20 app, 202 crypto, 272 vault).

## Phase 5: Storage, sessions, sync

**Status (2026-12-28)** Bitwarden US session and sync checks passed. Both Vaultwarden versions delivered live notifications.

| Swift file | C# file |
| --- | --- |
| `Shared/AccountStore.swift` | `Veylo.Vault`: `AccountStore.cs`, `SavedAccount.cs`, `AtomicFile.cs`, `SettingsStore.cs` (device id, trusted certificates, language, website icons); `Veylo`: `Services/PlatformSecretStore.cs` |
| `Shared/VaultDecoder.swift` | `VaultDecoder.cs` |
| `Shared/VaultModel.swift`, `Shared/DocumentLabels.swift` | `VaultModel.cs`, `WebAddress.cs` |
| `Shared/EquivalentDomains.swift` | `EquivalentDomains.cs` |
| `VaultwardenAPI/LiveSync.swift` | `LiveSync.cs`, `MessagePack.cs` |
| `VaultwardenAPI/Models.swift` (`SealedAttachment`, left by Phase 4) | `SealedAttachment.cs` |
| `App/Sources/AccountSession.swift` | `Veylo/Sessions/AccountSession.cs` |
| `App/Sources/SingleFlight.swift` | `Veylo/Sessions/SingleFlight.cs` |
| `App/Sources/FolderTree.swift` | `Veylo/Sessions/FolderTree.cs` |
| `App/Sources/AccountIdentity.swift` | `Veylo/Sessions/AccountIdentity.cs` |

### Tests

| File | Source |
| --- | --- |
| `Veylo.Vault.Tests/LiveSyncTests` | `oneItemChanges`, `everythingElseSyncs` and `EnvironmentTests.messagePackFraming`; new: broken frames, the handshake, pings, the second try without a proxy, on a fake socket |
| `Veylo.Vault.Tests/SyncPayloadTests` | The two payload tests of `LiveChangeTests` (written in Phase 3) |
| `Veylo.Vault.Tests/ModelTests` | All `ForegroundDomainTests`, `WebsiteHostTests`, `WebsiteSiteOnlyTests` and `ItemFieldDetailTests`, and a few new cases |
| `Veylo.Vault.Tests/VaultDecoderTests`, `AccountStoreTests` | New, with the "Done when" tests: the cache opens without a network, an interrupted write keeps the old file, the data folder holds no item name, item email or token in the clear |
| `Veylo.Tests/SessionPartsTests` | All `SingleFlightTests` and `FolderTreeTests`; new: cancelling, avatar letters and tints |
| `Veylo.Tests/AccountSessionTests` | New: offline open, resume, an expired account beside a working one, one-item reloads, the 800 ms and 300 s timers, one retry after a 401, a V2 account that does not prove its keys is not saved, writes |

`Veylo.Tests` compiles the fake server, fake socket, manual clock and sample data of `Veylo.Vault.Tests`.

### Left out

Parts of `AccountSession`, with the phase that brings them: import and export (13); PIN and Windows Hello (8); account security, two-step settings, sign-in requests, emergency access, event log and editing domain rules (12).

Showing a sync in the grid (`ReplaceAll`, keeping the selected row) and the list of accounts are part of the view models of Phase 6.

### Deliberate differences

- The live-update socket sends the account's extra headers, so that it works behind the same access proxy as the other requests.
- Attachment keys stay wrapped and are opened only when a file is downloaded.
- Field names are kinds (`FieldLabel`), not English strings; the app words them.
- A session keeps of each encrypted item only its type, organization and item key, not the decoded response.
- A change without a connection is refused with `SessionException` before anything is sent.

### Verification checklist

- [x] Sync and write through a live Bitwarden US session. A second sync confirmed removal of the test data.
- [x] Measure decoding with 1,000 and 10,000 generated items in Native AOT.
- [x] Run Windows settings save and reload cycles across four workers. Five of 600 writes failed before the fix. After adding bounded retries for Windows error 1175, four runs of 600 finished with 2,400 successful round trips and 18 transient replace errors recovered. Tests cover success, retry exhaustion and disk-full failure.
- [x] Vaultwarden 1.37.5 and 1.30.5 on loopback. A second client wrote a note and the first Veylo session received it through `notifications/hub` within 15 seconds without a manual sync. The polling interval was five minutes.
- [x] Run `dotnet run --project eng/Veylo.StorageCheck` on Windows. Read back 20,000 characters from a unique test entry, replace them with a short value and verify removal.
- [x] Inspect the isolated data folder after sign-in and sync on Vaultwarden 1.37.5 and 1.30.5. Neither account nor vault JSON contained the test password, note title, note content, Send text or file name in plaintext. Erasing the account removed its directory and the stored refresh token.

Checks on 2026-12-26: `dotnet build` 0 warnings, 0 errors; `dotnet test` 634 passed (50 app, 202 crypto, 382 vault), three runs in a row.

## Phase 6: Signing in and viewing the vault

**Status (2026-12-28)** Sign-in, sync, scrolling and one-time code rollover passed. See the verification checklist for remaining live checks.

### Swift to C#

| Swift | C# |
| --- | --- |
| `LoginView`, `ServerPicker`, `OTPViews` (code step), sign-in parts of `AppModel` | `Views/SignInView.awaui`, `ViewModels/SignInViewModel.cs` |
| `UnlockView` | `Views/UnlockView.awaui`, `ViewModels/UnlockViewModel.cs` |
| `WebAuthentication` | `Services/ISsoBrowser.cs`, `Veylo.Desktop/ProtocolSsoBrowser.cs` |
| `VaultView` (frame, sidebar, list) and `Sidebar*` | `Views/VaultView.awaui`, `VaultColumns.cs`, `ViewModels/VaultViewModel.cs`, `VaultFilter.cs` |
| `VaultView` (detail), `DetailCopyButton`, `WebsiteDetailRow` | `Views/DetailView.awaui`, `ViewModels/DetailViewModel.cs` |
| `IconStore` | `Icons/IconStore.cs`, `Icons/ImageSize.cs`, `Views/SiteIcon.awaui`, `Views/NameCell.awaui` |
| `AppModel` (phases, accounts, selection) | `State/AppModel.cs`, `AppPhase.cs`, `AppServices.cs` |
| `SettingsView` (General only) | `Views/SettingsView.awaui` |
| (new) | `Text/AppText.cs`, `Text/EnglishText.cs`, `Text/VietnameseText.cs` |

The sample page of Phase 0 (`MainPage`, `PageBindings`, `VaultEntry`) is gone. `SampleVaultSource` now makes made-up vault items for `--demo`.

### Tests

| File | Covers |
| --- | --- |
| `SignInPageTests` | sign-in, wrong password, two-step code, wrong master password at unlock, unlock then lock (icons leave memory) |
| `VietnamesePageTests` | sign-in steps, unlock, vault and item, settings, on a Vietnamese system; switching back to English |
| `VaultPageTests` | list order, search, selecting by a cell, reveal and hide, masking again, selection kept by id after a change, filtered rows, trash, 1,000 items drawn virtually |
| `IconStoreTests` | the six upstream cases except the one below, the server placeholder, icon addresses |
| `TextTests` | no empty text, a label for every document property, `APIErrorLocalizedDescriptionTests` wording |

Left out: `testObservingOneHostIgnoresOtherHosts` (SwiftUI observation; `IconStore.Changed` names the host instead).
The view model tests and UI tests of the sample page were removed with the page.

### Checks run

`dotnet build`: 0 warnings, 0 errors. `dotnet test`: 657 passed (73 app, 202 crypto, 382 vault). `dotnet awaui check src/Veylo`: clean. Native AOT publish: only `IL2104` of the DataGrid; with single warnings, all seven come from its string-binding and `AutoGenerateColumns` code. The published exe was started and looked at: demo list and detail in English and Vietnamese, each in the light and dark Windows theme, and the sign-in screen in English (light) and Vietnamese (dark). A real-mode run made the icon key in the Credential Manager. The Windows theme was put back, and the settings file and credential of these runs were removed.

### Deliberate differences

- The grid keeps its own selection (`IsSelectionControlled` is off). In controlled mode, AwAUI 0.3.24 marked no row as selected.
- Website icons do not follow redirects, so only the account's icon service is asked.
- Icons are cleared when they are turned off and when an account is logged out, and leave memory on lock.
- Upstream "this Mac" reads "this device" or "this computer".
- `Lock all` locks every account. There is no per-account lock button yet.

### Changes to earlier phases

`AccountSession` implements the new `IVaultSource`.

### Approved glossary

The user approved these terms on 2026-12-26.

| English | Vietnamese |
| --- | --- |
| vault | kho |
| item | mục |
| folder | thư mục |
| collection | bộ sưu tập |
| organization | tổ chức |
| unlock / lock | mở khoá / khoá |
| trash | thùng rác |
| archive | lưu trữ |
| favorite | yêu thích |
| login (item type) | thông tin đăng nhập |
| card | thẻ |
| identity | danh tính |
| secure note | ghi chú bảo mật |
| sign in (action) | đăng nhập |
| log out | đăng xuất |
| two-step login | đăng nhập hai bước |
| verification code | mã xác minh |
| attachment | tệp đính kèm |
| server | máy chủ |

Master password, passkey, Send and Watchtower are not translated.

The user also approved keeping the key of the encrypted icon cache in the Windows Credential Manager. The README lists it.

### Left for later in this phase

- The grid shows a short horizontal scroll bar at the default window size. (Looked at in Phase 7, see there.)

### Known gaps until later phases

- A copied password stays on the clipboard and can appear in clipboard history (Win+V). Clearing and hiding it is Phase 8. (Closed in Phase 8.)
- Attachments are listed by name only. (Closed in Phase 7.)
- There is no screen for extra server headers and private CA certificates yet (Phase 12). The storage and the connection already use them.

### Verification checklist

- [x] Sign in and sync on Bitwarden US. Exercise the Windows demo list, detail, settings, editor, code list, generator, Watchtower and Sends.
- [x] Scroll 1,001 logins in the running app. No frames dropped in the 257-frame sample.
- [x] Observe countdown updates and code changes in the running list and detail. Verify rollover and clipboard agreement in Native AOT.
- [x] Verify live notifications on a running Vaultwarden server in Phase 5.
- [x] Fetch the GitHub icon from Vaultwarden 1.30.5 through IconStore. The default icon for example.com was skipped.
- [x] Approve sign-in from a second, previously registered Veylo client on Vaultwarden 1.37.5. Both verification phrases matched. The approved client signed in, synced and decrypted the test note. A new device with no prior sign-in returned HTTP 400.
- [ ] Exercise SSO, protocol registration and restoration in `ProtocolSsoBrowser`.

## Phase 7: Editing

**Status (2026-12-28)** Personal notes passed on Bitwarden US. Shared imports and attachments passed on both Vaultwarden versions.

### Swift to C#

| Swift | C# |
| --- | --- |
| `EditItemSheet`, `FormKit` | `Views/EditorView.awaui`, `ViewModels/EditorViewModel.cs` |
| `ActionMenu`, `ItemContextMenu`, the write actions of `AppModel` and `VaultView` | `ViewModels/VaultActions.cs`, `Views/DetailView.awaui`, `Views/SelectionView.awaui`, `Views/DialogView.awaui` |
| `AttachmentFiles` | `Services/TempAttachments.cs` |
| `OrganizationViews` | `Views/DialogView.awaui` (move into an organization, collections), `Views/VaultView.awaui` (leave) |
| Sidebar drag and drop | `Views/DropRow.awaui`, `Views/DragArea.cs` |
| "Connect with SSH" | `Services/SshCommand.cs`, `Veylo.Desktop/SshLauncher.cs` |
| `BrowserLoginPrefill` | `Services/BrowserLoginPrefill.cs` (used from Phase 9) |
| `Shared/PasswordField` (strength), site-only websites | `Services/PasswordStrength.cs`, `Services/WebsiteSiteOnly.cs` |
| `DemoVault` | `Services/SampleVaultSource.cs` |

### Tests

| File | Covers |
| --- | --- |
| `EditingPageTests` | creating each of the 8 kinds, editing, cancelling with and without changes, deleting, undo, revision conflict, offline, favorite, clone, folders, drag and drop, overlays taking no room in the page |
| `BulkPageTests` | each bulk command with part of it failing: trash, restore, delete forever, archive, unarchive, move, move into an organization, undo |
| `EditorViewModelTests` | what is sent: only changed fields, site-only, organizations, attachment order, SSH keys, key files that are refused |
| `EditingServiceTests` | `BrowserLoginPrefillTests` and `WebsiteSiteOnlyTests` (all cases), SSH arguments, attachment names, which files are opened, strength |
| `SampleVaultTests` | the demo writes real encrypted items and reads them back; the detail of a decoded login |
| `SignInPageTests` | locking deletes the copies of opened attachments |

### Deliberate differences

- The editor and the dialogs lie over the page, as the sheets of upstream do. There is no right-click menu: the same commands are buttons of the item or of the selection.
- Only documents and pictures are opened (text, PDF, images); anything else can only be saved. The copy is marked as coming from the internet, lies in `%TEMP%\Veylo\Attachments`, and is deleted on lock, log out, exit and the next start.
- "Connect with SSH" starts the Windows OpenSSH client with a list of arguments made from the user, host and port of the link only. Its console closes at once when the connection fails.
- Undo goes back one step.
- The folder tree is open from the start, because folders are where rows are dragged to.

### Changes to earlier phases

- `AccountSession.CanWrite`, `ApiError.IsRevisionConflict`, `AppSettings.NewItemSiteOnly`.
- `VaultViewModel` keeps a selection of several items; the text classes are `partial`.
- `SampleVaultSource` now encrypts its items and changes them through `CipherEditor` and `VaultDecoder`.
- **Fixed from Phase 6:** the detail of a real login showed no user name, password or website. The decoded rows of a login hold only its custom fields; the sample data had filled them in by hand, which hid it.

### The horizontal scroll bar of the grid

AwAUI 0.3.24 shares the width of the star columns over the whole width of the grid, without taking off its vertical scroll bar, so the columns are wider than the room by that bar (12 px). `padding-right` and `scrollbar-gutter` on the grid do not change it. Fixed column widths would leave a gap on a wide window, so it is left as it is.

### New terms

The user approved these terms on 2026-12-26.

| English | Vietnamese |
| --- | --- |
| clone | nhân bản |
| undo | hoàn tác |
| move to trash / delete forever | chuyển vào thùng rác / xoá vĩnh viễn |
| restore / unarchive | khôi phục / bỏ lưu trữ |
| custom field | trường tuỳ chỉnh |
| match detection | cách so khớp |
| base domain / starts with / regular expression | tên miền gốc / bắt đầu bằng / biểu thức chính quy |
| site only | chỉ giữ tên trang |
| SSH key / private key | khoá SSH / khoá riêng |
| password strength: weak, fair, strong, very strong | yếu, trung bình, mạnh, rất mạnh |
| bank account / driver's license / passport | tài khoản ngân hàng / giấy phép lái xe / hộ chiếu |

### Verification checklist

- [x] Edit a synthetic secure note on Bitwarden US and sync after cleanup.
- [x] Use Veylo's SSH argument builder and launcher to start Windows OpenSSH on loopback. The local listener received the SSH client banner and closed before authentication.
- [x] Pick a PNG in a native Open dialog, see its preview in Send and remove it. Save the demo attachment `visitor-map.txt` through the Windows Save dialog in Native AOT and verify its contents.
- [x] Start SSH from the item action (2026-12-28): the right user, host and port reached a local port, and the window stays open with the reason when it cannot connect.
- [ ] Sign in to an SSH test server from the item action.
- [x] Upload, download, compare and delete an attachment on Vaultwarden 1.37.5 and 1.30.5.
- [x] Write to test organizations by importing shared items on both versions. See Phase 13.
- [x] Open an attachment in its associated program (demo data, Notepad, 2026-12-28). The copy was deleted on closing.
- [ ] Drag rows with a physical mouse.

## Phase 8: Local protection

**Status (2026-12-27)** Implementation complete. See the verification checklist for remaining manual checks. The screens are in English and Vietnamese.

**Windows Hello** is optional for each saved account. Settings → Accounts requires the master password to enable it. The lock screen offers a separate Hello button. The G4 probe used the real Windows provider with synthetic data. Headless page tests use a fake provider.

### Swift to C#

| Swift | C# |
| --- | --- |
| `AppModel`: Auto-lock, `guarded`, `copy` | `State/AppModel.Protection.cs`, `State/AppModel.cs`, `ViewModels/VaultActions.cs` |
| `AccountStore`: PIN; `SessionPINBridge` (only "for this session") | `Veylo.Vault/PinStore.cs`, `Veylo.Desktop/DpapiProtector.cs` |
| `CaptureShield`, and the Windows messages for activity, screen lock and sleep | `Veylo.Desktop/WindowGuard.cs` |
| `SettingsView` (Security), `SetPINSheet`, `RepromptSheet` | `Views/SettingsView.awaui`, `Views/DialogView.awaui`, `Views/UnlockView.awaui` |
| The pasteboard | `Services/ClipboardAccess.cs`, `Services/CopyingClipboard.cs` |

### Tests

The plan names no upstream test file for this phase; these are new. `ManualTime` stands for the clock and its timers.

| File | Covers |
| --- | --- |
| `PinStoreTests` | session and persistent PIN, another computer, the count written before each try, five wrong tries, a count that cannot be written, a changed account key |
| `ProtectionSettingsTests` | defaults, the settings file, the timeouts of one account |
| `ProtectionPageTests` | the 15 minutes, activity, Never, an account's own time, log out on timeout, sleep, nothing of the vault left on the page or in the view models after a lock, re-prompt with the real master password, the PIN from Settings to the lock screen |
| `CopyPageTests` | the 30 seconds, a newer text left alone, clear now, Never, clear on exit, the history exclusion format, Ctrl+C in a text box, re-prompt before copy, reveal, edit, clone and attachment, the 60 seconds |

After this phase: 815 tests pass (202 crypto, 398 vault, 215 app); build 0 warnings, 0 errors; `dotnet awaui check src/Veylo` clean.

### Checks run in the running app (a made-up account, removed afterwards)

- A posted `WM_WTSSESSION_CHANGE` (screen locked) and a posted `PBT_APMSUSPEND`, each to the app's own window, locked the vault. The machine itself was not locked or put to sleep.
- A PIN set in Settings was sealed with DPAPI into `pin.json`; the lock screen asked for it and it opened the vault.
- With hiding from capture on, `GetWindowDisplayAffinity` gave 0x11 and a screen copy of the window's area held 12 of 9,516 sampled points in the page colour; with it off, 3,940. Only those counts were read; no image of the screen was kept.
- One copy of a made-up user name: the real clipboard held text with `ExcludeClipboardContentFromMonitorProcessing`, and none 33 seconds later.

### Deliberate differences

- "Only if unchanged" compares the text (by a SHA-256 of it, with line ends made alike), not the clipboard's sequence number. A program that writes the same secret back, as a remote desktop client did in gate G3, therefore does not stop the clearing. This needs no P/Invoke.
- The clipboard is also cleared when the app exits.
- When another program holds the clipboard at that moment, clearing is tried again every second for 30 seconds, and once more when the app exits.
- Every copy is concealed and cleared, user names and website addresses too, and so are Ctrl+C and Ctrl+X in a text box (`CopyingClipboard`).
- Opening or saving an attachment of a protected item also asks for the master password; upstream does not ask there.
- The re-prompt sits in front of the editor, so every way into editing and cloning passes it.
- A PIN ends when the account's key changes (the master password was changed or the key rotated), and on log out.
- Activity, screen lock and sleep are read from the window's messages (`SetWindowSubclass`).

### Changes to earlier phases

- `AccountStore`, `SavedAccount`, `SettingsStore`: the new settings and each account's timeouts.
- `AccountSession.EnablePinAsync`; `AppServices.Clipboard`, `Pins`, `CheckMasterPassword`.
- `VaultViewModel` forgets the search text and the filter on lock.
- `Veylo.Desktop` allows unsafe code, for `[LibraryImport]` and `[UnmanagedCallersOnly]`.
- `SettingsView` has the Security section; `UnlockView` has the PIN field; copy, reveal and edit go through the re-prompt.

### Fixed after the review of Phases 7 to 9

- Logging out on timeout left the vault on screen when erasing the account failed or never ended. The account is now locked first and erased after; accounts that time out together no longer wait for each other.
- A copied secret stayed on the clipboard when the clipboard could not be read at the moment of clearing.
- Tests: `ProtectionPageTests` (2 cases) and `CopyPageTests` (3); 910 tests in total. The busy clipboard was tried with a fake, not with the real one.

### Changed later: DPAPI through Microsoft's package

At the user's request (2026-12-26), `DpapiProtector` calls `System.Security.Cryptography.ProtectedData` 11.0.1 (MIT) instead of its own P/Invoke into `crypt32.dll`. The format is the same: a throwaway program sealed a secret with the old code and opened it with the new, and the other way round, so a PIN that is already set keeps working. `DpapiProtectorTests` (2) run against Windows itself. BouncyCastle stays: the package has none of its algorithms.

### For later phases

- **Phase 9**: copies from the palette and the tray must go through `VaultActions.Guard` and `AppModel.CopyAsync`.
- **Phases 13 and 14**: export and fill must ask for the master password too.
- **Phase 15** (`docs/SECURITY.md`): a remote desktop session or a clipboard tool can still take a copy of a secret. The Settings text and the README say so.

### New terms

The user approved these terms on 2026-12-26.

| English | Vietnamese |
| --- | --- |
| security | bảo mật |
| lock after inactivity | khoá khi không dùng |
| when it times out | khi hết thời gian |
| sleep (computer) / screen lock | máy ngủ / khoá màn hình |
| clipboard | clipboard |
| screen sharing / screenshot | chia sẻ màn hình / ảnh chụp |
| confirm it's you | xác nhận là bạn |

### Verification checklist

- [x] Verify clipboard history exclusion and timed clearing with a copy from the running demo.
- [x] Enroll, reopen and delete a synthetic Windows Hello key in the Native AOT probe.
- [x] The user pressed Win+L. The isolated desktop session recorded zero open vaults at 01:31:18 and one after Hello at 01:31:57 on 2026-12-28. The restored vault contained the test note.
- [x] Enroll and unlock the live disposable Vaultwarden 1.30.5 account with Windows Hello. The user confirmed dialog placement. The test enrollment was turned off and its local file removed.
- [x] Verify inactivity locking in the minimized Windows desktop app with a disposable Vaultwarden 1.37.5 account. Temporarily set the test profile to 2 minutes at 08:06:35. It locked at 08:08:48 on the next 15-second check. The unlock screen retained the account. Unlock restored all four items with no sync error. Reset the profile to 15 minutes and verified the saved value. The default 15-minute interval is covered by a fixed-clock test.
- [ ] Check sleep, remote disconnect, secondary windows closing on lock and capture blocking over remote desktop.
- [ ] Inspect Win+V visually after copying from Veylo.

## Phase 9: Search, palette, tray, codes

**Status (2026-12-26): done.** The screens are in English and Vietnamese. See "Deliberate differences" and the verification checklist.

### Swift to C#

| Swift | C# |
| --- | --- |
| `SearchFilters` | `Veylo.Vault/SearchFilters.cs` |
| `VaultSearch`, the search field and its chips | `Search/VaultSearch.cs`, `Search/TextFold.cs`, `ViewModels/VaultViewModel.cs`, `Views/VaultView.awaui` |
| `PaletteSearch` | `Search/PaletteQuery.cs`, `Search/PaletteRank.cs`, `Search/PaletteGenerate.cs` |
| `CommandPalette`, `PaletteSettings` | `ViewModels/PaletteViewModel.cs`, `Views/PaletteView.awaui` |
| `QuickSearch` (the panel and the global shortcuts) | `Tray/QuickAccess.cs`, `Tray/HotKeyText.cs`, `Veylo.Desktop/ForegroundWindow.cs` |
| `MenuBarExtraView` | `ViewModels/TrayViewModel.cs`, `Views/TrayPanelView.awaui`, `Tray/TrayPicture.cs` |
| `CodesPane` | `Views/CodesView.awaui`, `Views/CodeRow.awaui` |
| `LargeType` | `Views/LargeTypeView.awaui` |
| `QRScanner` | `Services/QrScanner.cs`, `Veylo.Desktop/ScreenCapture.cs`, `Views/EditorView.awaui` |
| `ForegroundContext` (without `fill*`), `BrowserLoginPrefill` | `Services/OpenPage.cs`, `Veylo.Desktop/BrowserPageReader.cs` |
| `KeyboardShortcutsView` | the "System-wide shortcuts" and "Keyboard shortcuts" lists in `Views/SettingsView.awaui` |

`ZXing.Net` 0.16.11 was new here. ZXing-C++ has replaced it since, see "Changed later: ZXing-C++ reads the QR codes".

### Changed later: ZXing-C++ reads the QR codes

At the user's request (2026-12-26), ZXing-C++ 3.2.2 replaced ZXing.Net. It also reads light codes on a dark background, which ZXing.Net missed in `QrScanner`.

- `dotnet run` and the tests use the DLL of the NuGet package `ZXingCpp` 0.5.6. That DLL needs the Visual C++ runtime.
- A Native AOT publish links a static library instead (`eng/ZXing.targets`), so Veylo stays one file and needs no runtime. `eng/build-zxing.ps1` builds it from the release's source, whose SHA-256 is checked, with the QR reader only. The package and the source version belong together: change both.
- `eng/publish.ps1` now also fails when a file lies beside the program, when the program needs the Visual C++ runtime, or when `tests/Veylo.AotCheck` does not read its QR codes.
- The pictures in `QrPictures` were made with ZXing.Net, so the new reader is not tested against its own writer.
- Checked in the published program with `--demo`: "Scan QR code", "From the screen" filled a new login from a dark-on-light and from a light-on-dark code on the real screen.
- Published from scratch with `TrimmerSingleWarn=false`: 8 warnings, all `IL2026` in `AwAUI.Controls.DataGrid`. They cannot be fixed from here without hiding them; reported as <https://github.com/AwAUI/AwAUI/issues/263>.

After this and the change to `ProtectedData` (Phase 8): 1,087 tests pass (202 crypto, 487 vault, 398 app).

### Tests

| File | Covers |
| --- | --- |
| `SearchFiltersTests` | the upstream tests, the filters in the settings file, subfolders |
| `SearchPageTests` | new: every word in any order without case or accents, tokens to chips, folders that do not exist, filters after a restart, Backspace, Escape, the arrows and Tab on suggestions |
| `PaletteLogicTests` | new: scopes, scores, ties, generate requests, shortcut texts, QR pictures made with ZXing (also transparent), the address bar's text |
| `PaletteTests` | new: commands in both languages, keys, recents (ids only, 12), the master-password re-prompt, the keyboard alone, large type, the tray panel, the codes page, the shortcut recorder, the open page |

After this phase: 905 tests pass (202 crypto, 411 vault, 292 app); build 0 warnings, 0 errors; `dotnet awaui check src/Veylo` clean; Native AOT publish has only `IL2104` of the DataGrid (with single warnings, all from its string-binding and `AutoGenerateColumns` code).

Searching 5,000 made-up items took 6 to 40 ms per key in a Release test run (palette and vault list; the first key builds the search texts). The test was temporary and is not kept.

### Checks run in the published app

With `--demo`, and with a made-up account that was removed afterwards:

- `Ctrl+Shift+Space` with Notepad in front opened the palette; Escape gave the focus back to Notepad. "> settings" and Enter ran a command by keyboard alone.
- With the shortcut already taken by another process, Settings said that Windows did not accept it.
- The tray icon (in the notification area's overflow) opened the panel, also with the main window hidden by "Keep running in the notification area"; "Open Veylo" brought the window back; with the option off, closing the window ended the program.
- Lock screen, palette, tray panel and editor were looked at in English and Vietnamese, in the light theme.
- The dark theme was looked at in development builds, not in the published program, so that the Windows theme stayed as it was: the lock screen with `awaui debug theme`, the palette, tray panel and editor with a `FluentTheme.SetVariant` line that was removed again.

Found and fixed there: the palette offered "New login" for a vault that cannot be changed; the codes on the codes page did not line up; scrollbars were white in the dark theme (all scrolling panes now set `scrollbar-color`).

### Checks outside the app

- `BrowserPageReader`, compiled with Native AOT into a small console program, read the address of a page on `127.0.0.1` from an Edge and from a Chrome that the check started with profiles of their own. No other window was read.

### Deliberate differences

- No fill and no typing into other programs. Called from another program, Enter on a login copies its password.
- The palette and the tray panel are borderless windows of their own. They close when something else is clicked.
- A locked app's palette offers "Unlock Veylo", which opens the main window's lock screen.
- Settings found in the palette open the Settings page; upstream changes them inside the palette.
- The vault filter (`vault:`) is its own saved setting; upstream uses its vault switcher.
- `is:weak`, `is:reused` and `is:exposed` mean weak or reused. Exposed passwords come with Watchtower (Phase 11), as does its command.
- The QR code is read from the copied image, the screen or an image file, chosen from a menu. "The screen" is every monitor, taken after Veylo's window is out of the way; upstream lets the system's picker choose one window.
- The open page is read from Edge, Chrome, Brave and Vivaldi only (Chromium's address bar). Those leave the scheme out, so a plain `http` page counts as `https`: a website rule that is "Starts with" or "Exact" does not match it. The tray panel asks the first window behind the taskbar that Alt+Tab would show, as the tray click already took the focus.
- The codes page has no tabs of its own for vaults or recent codes; the account picker, the search and the filters narrow it.
- The shortcuts list has no search of its own. Ctrl+O for SSH is not in the palette; "Connect with SSH" is among an item's actions.
- The tray icon is drawn in code.

### Changes to earlier phases

- `AppSettings` and `SettingsStore`: filters, vault filter, recent item ids, keep in tray, open page, four shortcuts.
- `IVaultSource.Equivalents` (default: none); `AppServices.Screen`, `OpenPage`.
- `VaultFilter.Codes`; `VaultDialog.LargeType`; `EditorViewModel.Prefill`, `UseScanned`; a large-type button on secret fields.
- `RootPage` answers the palette's requests and Ctrl+K; the set-up of a window's theme and clipboard moved to `Tray/PageSetup.cs`.
- `PageHost` (tests) can show one component instead of the whole page.

### New terms

The user approved these terms on 2026-12-26.

| English | Vietnamese |
| --- | --- |
| search and commands (the palette) | tìm và lệnh |
| filters / clear filters | bộ lọc / xoá bộ lọc |
| suggestions / recent | gợi ý / gần đây |
| actions | thao tác |
| keyboard shortcuts / system-wide shortcuts | phím tắt / phím tắt toàn hệ thống |
| notification area | khay hệ thống |
| large type | cỡ chữ lớn |
| scan QR code | quét mã QR |

### Verification checklist

- [x] Import an independently generated QR image from the clipboard and save the login.
- [x] Copy the sample username through the palette in Native AOT and compare it with the clipboard.
- [x] Exercise the tray countdown with a controlled clock and no synchronization context in the headless UI.
- [x] Read a QR issued by a real service (2026-12-28): a Google Authenticator export, from a picture file. The codes matched the phone.
- [ ] Read one of a real service from the screen.
- [x] With page matching enabled, press Ctrl+Shift+Space over Edge on a local test page. The palette put the matching site section first.
- [x] Copy a demo username from the tray panel. Observe the tray countdown roll from 1 to 30 seconds and verify the copied code matches the new value.
- [x] Open the tray context menu with Shift+F10 and verify Search, Open Veylo, Copy a new password and Quit Veylo.
- [ ] Open the same menu with a physical right-click.
- [ ] Check open-page detection on Brave and Vivaldi. Firefox is unsupported for this feature.
- [x] Open the palette over a full-screen window and on a second monitor of the same scale (2026-12-28). It opens on the screen in use.
- [ ] Open the palette over an elevated window, on another virtual desktop and on a monitor of another scale.

### For later phases

- **Phase 10**: add "New Send" and "Go to Sends" to the palette.
- **Phase 11**: add the Watchtower command and count exposed passwords in `is:weak`.
- **Phase 13**: add the import and export commands.

## Phase 10: Generator and Send

**Status (2026-12-28)** Text Sends passed on Bitwarden US and Vaultwarden. File Sends passed on both Vaultwarden versions using local file storage.

### Swift to C#

| Swift | C# |
| --- | --- |
| `GeneratorView` | `ViewModels/GeneratorViewModel.cs`, `Views/GeneratorView.awaui` (a page, and a compact form inside the item form and the Send form) |
| `GeneratorHistory`, `SignUpEmails` | `Services/GeneratorHistory.cs`, `Services/SignUpEmails.cs`, `State/AppModel.Generator.cs` |
| `SendView` | `ViewModels/SendList.cs`, `ViewModels/SendEditorViewModel.cs`, `Views/SendsView.awaui`, `Views/SendDetail.awaui`, `Views/SendEditorView.awaui`, `Views/SendFiles.cs` |
| the sharing part of `AppModel` | `Services/ShareText.cs`, `ViewModels/VaultActions.cs`, `Sessions/AccountSession.cs` |
| the generator settings | `Veylo.Vault/SettingsStore.cs` (`GeneratorSettings`, ranges clamped on load) |

No package was added.

### Tests

| File | Covers |
| --- | --- |
| `GeneratorHistoryTests` | the upstream history and `SignUpEmails` tests |
| `GeneratorPageTests` | new: a copy is a secret copy and goes into the history, regenerating does not, the mode and options are kept, clearing asks first, plus-addressed email, an SSH key saved as an item, the form inside the item form |
| `GeneratorSettingsTests` | new: the settings are kept; a damaged file is clamped |
| `SendPageTests` | new: create, the options, a file Send, editing keeps the link and a blank password, removing the password, delete with confirmation, a failed save and a failed delete, sharing an item (no one-time code), the re-prompt, download with a password, a cancelled picker costs no view, search |
| `SendSessionTests` | new, against the fake server: the request of create (sealed), edit, remove password, delete and file download; a link is kept when the sync after it fails; a refused delete keeps the Send |
| `ProtectionPageTests`, `PaletteTests`, `SendSealTests` | a lock closes the Send form and empties the history; "New Send" and "Go to Sends"; a disabled Send |

After this phase: 955 tests pass (202 crypto, 414 vault, 339 app); build 0 warnings, 0 errors; `dotnet awaui check src/Veylo` clean.

### Checks run in the running app

A development build with `--demo`: the generator page, the Send list and detail, the Send form, the generator inside the Send form and the item form, in English and Vietnamese, the Send form also dark (`awaui debug theme`). Found and fixed there: AwAUI's `TimePicker` drew as two tall columns and squeezed the date beside it, so the expiry time is two number fields.

### Deliberate differences

- A Send can be disabled with a checkbox when it is edited. Upstream has no such control; the plan asks for it.
- A Send link is copied like a secret: left out of the clipboard history and cleared after the set time. Upstream copies it plainly. The link holds the key.
- The generator inside a form is a panel below the field, not a popover.
- A file is chosen with a button; it cannot be dropped onto the form.
- Sends and the generator are pages of the sidebar.
- Text shared from an item uses Veylo's own field names ("User name").
- `SignUpEmails` is ported with its tests; nothing uses it before Phase 14.

### Changes to earlier phases

- The palette and the tray panel generate with the saved generator settings.
- `VaultActions.CopyAsync` says whether the copy reached the clipboard.
- Creating, editing and deleting a Send no longer fail when only the sync after it fails, so a new link is never lost.
- The toast is drawn above the dialogs.

### New terms

The user approved these terms on 2026-12-26.

| English | Vietnamese |
| --- | --- |
| generator | trình tạo |
| passphrase | cụm mật khẩu |
| PIN | mã PIN |
| SSH key | khoá SSH |
| link / share by link | liên kết / chia sẻ bằng liên kết |
| expires / expired | hết hạn |
| views / view limit | lượt xem / giới hạn lượt xem |
| history | lịch sử |

### Verification checklist

- [x] Read a live text Send anonymously in Edge InPrivate and verify cleanup after deletion.
- [x] Verify large multipart and blob transfers on loopback and file preview selection and removal in the Windows demo.
- [x] Upload a file Send on each Vaultwarden version. Download through both the recipient flow and a separate anonymous API client. Compare the decrypted bytes to the source.
- [x] Open the copied file link in a fresh anonymous Edge session with the 1.37.5 web vault over HTTPS. The downloaded name and bytes matched. Initially the server advertised an HTTP download URL. Setting its public domain to the HTTPS proxy fixed the download.
- [x] On the desktop Send page, compare copied text and both copied links against the synthetic content and displayed links. The anonymous web vault also showed the edited text.
- [x] The Open link button launches the default browser (2026-12-28, Edge).

### For later phases

- **Phase 14**: rank the sign-up email addresses with `SignUpEmails`.

## Phase 11: Watchtower

**Status (2026-12-28)** Both public services and their Watchtower rows passed in a desktop session with a disposable Vaultwarden account.

### Swift to C#

| Swift | C# |
| --- | --- |
| `WatchtowerReport` and the `VaultItem` extensions in `Watchtower` | `Veylo.Vault/Watchtower.cs` |
| `TwoFactorDirectory` | `Veylo.Vault/TwoFactorDirectory.cs` |
| the views in `Watchtower` | `ViewModels/WatchtowerRows.cs`, `Views/WatchtowerView.awaui`, `Views/WatchtowerRowView.awaui` |
| the Watchtower part of `AppModel` | `State/AppModel.Watchtower.cs`, `ViewModels/VaultActions.cs` (`ChangeReused`) |

`PwnedPasswords` was ported with Phase 4. No package was added.

### Tests

| File | Covers |
| --- | --- |
| `WatchtowerTests` | new: each threshold on both sides of its limit (weak, insecure hosts and address ranges, 3 years, 60 days), reuse per account, copies as duplicates, the score, two-step login by domain, breach counts |
| `TwoFactorDirectoryTests` | new: the request sends nothing of the vault, one download a week, a bad answer keeps the kept copy and waits an hour, only web addresses as guides |
| `WatchtowerPageTests` | new: opening the page asks only for the 2FA list, the breach check runs on a click and sends only hash prefixes, a failed check says so, `is:weak` with exposed passwords, the reuse cleanup, trash asks first and never takes the kept login, the re-prompt, the archived mark, the item's finding, the palette |
| `ProtectionPageTests` | a saved account asks neither its server nor anything but the 2FA list; a lock forgets breach results and a check still running |

After this phase: 1022 tests pass (202 crypto, 466 vault, 354 app); build 0 warnings, 0 errors; `dotnet awaui check src/Veylo` clean.

### Checks run in the running app

A development build with `--demo`, with weak and reused passwords put into the sample data for the run and taken out again: the page in English and Vietnamese, picking a keeper, "New password" opening the item form with the generator, the finding on an item and the page narrowed to it (also dark). Found and fixed there: the rows did not fill the width of the list.

### Deliberate differences

- "Change on site" always opens `https://<host>/.well-known/change-password`. Upstream first asks the site whether it has that page and opens the site itself when not. Veylo makes no request of its own, so a site without it shows its own error page.
- Breach counts are kept by password, not by item id, so a login stays flagged until its password is one that was not found.
- No website icons on the page: loading them would be requests.
- After a failed download the 2FA list is asked for again only after an hour.
- A public IPv6 address with plain `http` counts as unsecured; upstream skips every IPv6 address.
- "Show in Watchtower" narrows the page to that issue; it does not scroll to and highlight the item.
- The actions of a row are buttons in the row, not a menu.
- Not ported: the Watchtower notices in the inbox, and the tag on a flagged password in the palette.
- `seed_watchtower.py` is not ported: it fills a development server, and there is none.

### Changes to earlier phases

- `is:weak` and the "weak" filter now use Watchtower's rules (weak, reused, unsecured, exposed) instead of the strength meter. The filter is called "Password needing attention".

### New terms

The user approved these terms on 2026-12-26.

| English | Vietnamese |
| --- | --- |
| data breach / check for breaches | vụ rò rỉ / kiểm tra lộ lọt |
| exposed password | mật khẩu đã lộ |
| reused password | mật khẩu dùng lại |
| weak password | mật khẩu yếu |
| unsecured website | website không an toàn |
| duplicate login | thông tin đăng nhập trùng lặp |

### Verification checklist

- [x] Check real responses from `api.pwnedpasswords.com` and `api.2fa.directory` with a standalone probe.
- [x] Check a single synthetic GitHub login on Windows with Vaultwarden 1.37.5. Watchtower showed one exposed password with a breach count and one available two-step login with setup and add-code actions.

## Phase 12: Accounts and administration

**Status (2026-12-28)** Live credential changes, authenticator setup, device approval and view-only emergency access passed on disposable accounts. See the remaining checks below.

### Swift to C#

| Swift | C# |
| --- | --- |
| `AccountSecurityView` | `ViewModels/AccountViewModel.cs` and `.Security.cs`, `Views/AccountView.awaui`, `Views/AccountSecurityView.awaui`, `Views/AccountDialogView.awaui` |
| `EmergencyAccessView` | `ViewModels/AccountViewModel.Emergency.cs`, `Views/EmergencyView.awaui`, `Views/TheirVaultList.awaui` |
| `EquivalentDomainsView` | `ViewModels/AccountViewModel.Domains.cs`, `Views/DomainsView.awaui` |
| `EventLogView` | `ViewModels/AccountViewModel.Events.cs`, `Views/EventLogView.awaui` |
| `SettingsView` (accounts, server) | `Views/SettingsView.awaui`, `Views/ServerSettingsView.awaui`, `Views/HeadersEditor.awaui` |
| the account and approval parts of `AccountSession` and `AppModel` | `Sessions/AccountSession.Security.cs`, `State/AppModel.Account.cs`, `Views/SignInPromptView.awaui` |

The requests of `VaultClient+More` were already in `Veylo.Vault`. No package was added.

### Tests

| File | Covers |
| --- | --- |
| `AccountRequestTests` | new: the method, path and body of the requests behind these screens |
| `AccountTests` | new: password and KDF change and sign out everywhere lock first; the cache is untouched when the change fails or gets no answer; signing in again fails; approve, deny, an old request, a locked account, one failing account; emergency confirm, view, take over, confirmations that name their target, the invite link; a locked account empties the page; two-step off; an expired authenticator setup; equivalent domains; certificate and header removal; headers go only to their own host |

After this phase: 1072 tests pass (202 crypto, 485 vault, 385 app); build 0 warnings, 0 errors; `dotnet awaui check src/Veylo` clean.

### Checks run in the running app

A development build against a made-up server on `localhost`, with a made-up account that was logged out and removed afterwards: signing in, the four parts of the account page, the sign-in approval prompt (denied), a master password change that the server refused (the vault locked first and the notice said that nothing was changed), and in Vietnamese the server settings, the account page, the contact confirmation with its fingerprint and the contact removal. Found and fixed there: the "Server" heading was drawn larger than the other headings, the account page was centred vertically and so moved between sections, two files spelled "khóa" where the app spells "khoá", and the removal dialogs mixed "Xoá" and "Gỡ".

### Checks run in the published app (Phases 10 to 12)

`eng/publish.ps1` passed with only the known `IL2104` of `AwAUI.Controls.DataGrid` (zip 10.3 MB). With `--demo`, the Sends page and a Send, the generator, the Watchtower page and Settings were opened through Windows UI Automation and drew as in the development build. The account pages of Phase 12 need a signed-in account and were not opened in the published program.

### Deliberate differences

- The account screens are one page inside Settings ("Manage account"), one account at a time.
- Changing the master password or KDF, and signing out everywhere, lock the vault before the request is sent. The outcome is shown in a notice at the bottom of the window.
- The approval prompt also has "Not now", which leaves the request unanswered and does not ask again.
- Extra headers belong to one account and its server, not to the whole app. They can be typed on the sign-in screen, are sent only to the host they were typed for, and never to the official cloud.
- In another person's vault (emergency access), an item that asks for the master password again asks for yours.
- The event log shows the newest 100 events and says how many there are.

### Changes to earlier phases

- `Keyring.PrivateKey` and `ServerTrust.Subjects` are public, for emergency access and the certificate list.
- The sign-in screen has "Extra headers" for a self-hosted server.
- The connection is made with the saved certificates and the headers of its account.

### New terms

The user approved these terms on 2026-12-26.

| English | Vietnamese |
| --- | --- |
| fingerprint phrase | cụm từ vân tay |
| two-step login | đăng nhập hai bước |
| authenticator app | ứng dụng xác thực |
| recovery code | mã khôi phục |
| emergency access | truy cập khẩn cấp |
| trusted contact | liên hệ tin cậy |
| take over | tiếp quản |
| event log | nhật ký sự kiện |
| trusted certificate | chứng chỉ tin cậy |
| extra headers | header bổ sung |
| sites that share sign-ins | trang dùng chung đăng nhập |
| sign out everywhere | đăng xuất mọi nơi |

### Verification checklist

- [x] Check a custom CA and additional header against a local HTTPS server using Veylo's connection code.
- [x] Use the Windows certificate picker to load a private test CA, save a custom header in the desktop editor and request server configuration through an HTTPS reverse proxy on loopback. The proxy required the header and logged its acceptance. The test CA was scoped to Veylo's isolated settings.
- [x] Change PBKDF2 to Argon2id and change the master password on a disposable Vaultwarden 1.37.5 account. Sign in again with the updated settings.
- [x] Enable the authenticator, retrieve a recovery code, sign in with TOTP and disable the authenticator on disposable accounts on both Vaultwarden versions.
- [x] Fix the rejected KDF update on 1.30.5 by also sending the KDF parameters at the root of the request. Both versions accepted the change and a subsequent Argon2id sign-in. The password-only endpoint retains its original request shape.
- [x] After changing the KDF and master password on 1.37.5, the immediate retry was rate limited (HTTP 429). Bitwarden CLI 2026.11.2 subsequently signed in with the new password, synced and logged out.
- [x] Verify device approval on 1.37.5 as described in Phase 6.
- [x] On 1.30.5 with mail disabled, invite another test account for view-only access. The server accepted the invitation automatically. Compare phrases, confirm, initiate, approve, verify the exact note text and remove the relationship.
- [ ] Check email invitation delivery and the remaining administration requests.
- [x] On desktop with a local 1.30.5 session, switch the key settings dialog to Argon2id, verify its fields, open email setup and request the authenticator setup key. Open the emergency contact form and check access and wait period controls.
- [ ] Exercise recovery, takeover and delegated vault screens on desktop.

### Fixed after the review of Phases 10 to 12

- Logging out while the master password, the key settings or the sign-ins are being changed no longer brings the account back: `AccountStore.SaveKey` never saves an account that was logged out, and the notice says so (`SecurityOutcome.LoggedOut`).
- A token or header still being written when an account is logged out is removed again, so none stays in the Credential Manager.
- Any 5xx answer, and a 408, now counts as "may or may not have happened"; before, 500 and Cloudflare's 52x said that nothing was changed.
- A renewed token that the Credential Manager refuses no longer stops the request, and the "Changing…" notice always ends.
- A vault unlocked while its master password is being changed takes the new key settings, so the new password is accepted without locking again.

## Phase 13: Import and export

**Status (2026-12-28)** Personal import and password-protected export passed against a local server and the official Bitwarden CLI. See the verification checklist for remaining coverage.

### Swift to C#

| Swift | C# |
| --- | --- |
| `ImportExport` (CSV) | `Veylo.Vault/Csv.cs` |
| `ImportExport` (export) | `Veylo.Vault/VaultExport.cs` |
| `ImportExport` (import, batches, request bodies) | `Veylo.Vault/VaultImport.cs`, `ImportPreview.cs` |
| `ImportFormats` | `Veylo.Vault/VaultImport.Formats.cs` |
| `ImportDelivery` | `Veylo.Vault/ImportDelivery.cs` |
| the duplicate check of `ImportExportView` | `Veylo.Vault/VaultImport.Duplicates.cs` |
| the import and export parts of `AccountSession` | `Sessions/AccountSession.Transfer.cs` |
| `ImportSheet`, `ExportSheet` | `ViewModels/ImportViewModel.cs`, `ViewModels/ExportViewModel.cs`, `Views/ImportView.awaui`, `Views/ExportView.awaui`, `Views/TransferFiles.cs` |

No package was added: `.1pux` is read with `ZipArchive`, in memory, with a limit of 64 MiB unpacked. A file over 256 MiB is refused.

### Tests

| File | Covers |
| --- | --- |
| `ImportExportTests`, `ImportExportCoverageTests`, `ImportFormatsTests` | every upstream test of the four files, without the two KeePass parsers (their files are tested to be "not supported yet"); `ImportDeliveryTests` is in `ImportExportTests.cs`; the upstream sample files are in `Resources/Import` |
| `ImportDuplicatesTests` | new: what counts as held already |
| `TransferSessionTests` | new: the request is encrypted and sent once, a refused one is not sent again, a failed sync after it, export from the synced copy |
| `TransferPageTests` | new: both dialogs through the page, in English and Vietnamese |

After this phase: 1171 tests pass (202 crypto, 550 vault, 419 app); build 0 warnings, 0 errors; `dotnet awaui check src/Veylo` exits 0.

"Done when": the ported tests pass, and `Every_item_type_comes_back_with_the_same_fields` exports and imports again. Opening a password-protected file with the official Bitwarden app was not possible.

### Checks run in the running app

With `--demo`: Settings, the first screen of Import, the Export dialog and its list of formats. Found and fixed there: both dialogs were as tall as the window.

### Deliberate differences

- KeePass is left out (a decision of the user): `.kdbx`, KeePass XML and KeePassXC CSV files get "not supported yet", and there is no `.kdbx` export.
- There is no Credential Exchange import or export; it is Apple only.
- An export counts the items whose key does not open and says so. Upstream leaves them out without a word.
- A likely duplicate must also be of the same type, and "www." is ignored on both sides. Upstream ignores it only in the file, so it never finds a saved "www." site, and it would skip a card because a note has its name.
- A batch that was not confirmed is reported and never sent again, and the request does not renew the sign-in by itself, as upstream.
- There is no menu bar: the two commands are in Settings and in the palette.
- The demo vault imports into memory and exports its made-up items. It accepts any master password.

### New terms

The user approved these terms on 2026-12-26.

| English | Vietnamese |
| --- | --- |
| import | nhập (dữ liệu) |
| export | xuất |
| file password | mật khẩu tệp |
| password-protected | có mật khẩu bảo vệ |
| likely duplicate | mục có vẻ bị trùng |
| not encrypted | không mã hoá |

### Verification checklist

- [x] Use the published demo to export through the save dialog and import a synthetic CSV. Read an independently generated password-protected export in tests.
- [x] Import a 1,000-login CSV into a personal vault on Vaultwarden 1.37.5. Sync and verify all 1,000 imported items with the expected password.
- [x] Import 12 logins with a shared collection on each Vaultwarden version. Both empty targets synced back all 12 expected organization items with matching passwords. Version 1.30.5 initially rejected the request because its collection model requires `groups` and `users`. Veylo now includes empty lists for both.
- [x] Official Bitwarden CLI 2026.11.2 opened a Veylo password-protected JSON export with the file password over a local HTTPS connection to Vaultwarden 1.37.5. Compared the original and imported secure note contents, then logged out.
- [ ] Test fresh exports from current versions of the other password managers.

### For later phases

- Phase 15 (parity): attachments and the Trash are not exported, as upstream.

## Phase 14: Browser extension and host

**Status (2026-12-28)** Edge, Chromium and Firefox passed the overlay checks. Native messaging has been exercised in Edge. The extension is in `extension/`, the host is `Veylo.BrowserHost`, and the app's side is off until it is turned on in Settings. Tried in Edge with a temporary profile and made-up data. See "Deliberate differences" and the verification checklist.

### Swift and TypeScript to C#

| Upstream | Here |
| --- | --- |
| `BrowserExtension/WebExtension` | `extension/`, renamed, with `en` and `vi`, without Safari |
| the browser commands of `CLIBridge` | `Browser/BrowserBridge.cs`, `Browser/BrowserBridge.Saves.cs`, `State/AppModel.Browser.cs`, `Veylo.Bridge/BrowserMessages.cs` |
| `NativeHost` | `Veylo.Bridge/NativeHost.cs`, `HostRelay.cs`, `Frames.cs`, `BridgePipe.cs`, `PeerProcess.cs`; `Veylo.BrowserHost/Program.cs`; `Veylo.Desktop/BrowserConnection.cs` |
| `BrowserApprovalIdentity` | `Veylo.Bridge/BrowserIdentity.cs` |
| `LoginSaveDecision`, `SignInProvider` | `Veylo.Vault/LoginSave.cs`, `SignInProvider.cs` |
| the approval sheet, the waiting saves, the browser settings, the notifications | `Views/BrowserApprovalView.awaui`, `PendingSavesView.awaui`, `BrowserSettingsView.awaui`, `Tray/QuickAccess.cs` |

The host name is `io.github.fablepeak.veylo`, the Firefox id `veylo@fablepeak.github.io` and the Chromium id `dadkddpagjdhamdmfgcibobbkgeijfaa`. The extension's private key is not in the repository; the public key is in `extension/wxt.config.ts`.

The host and the app talk over a named pipe that only the same Windows user can open. Both ends check the other: the app answers only the `Veylo.BrowserHost.exe` beside it, and the host talks only to the `Veylo.Desktop.exe` beside it. Frames are limited to 1 MiB.

### Tests

| File | Covers |
| --- | --- |
| `LoginSaveTests` | every upstream case of `LoginSaveDecisionTests` and `SignInWithTests`, and the remembered "Sign in with" |
| `BridgeTests` | the host's relay, the manifests and registry keys (with a fake registry), which browser is asking, the pipe (Windows), and that host and extension agree on name and ids |
| `BrowserBridgeTests` | new: a test for each rule of the plan |
| `BrowserPageTests` | new: the approval dialog, the waiting saves and the settings through the page |
| `extension/` (`pnpm test`) | the upstream tests without Safari's, and that both languages have the same keys |

After this phase: 1275 .NET tests pass (202 crypto, 571 vault, 502 app); `pnpm test` 113 pass and `pnpm compile` is clean; build 0 warnings, 0 errors; `dotnet awaui check src/Veylo` exits 0; `eng/publish.ps1` exits 0 and also asks the published host one question.

"Done when": `pnpm test` and `pnpm compile` pass, the bridge has a test for each rule, and the list below was tried in Edge. See the verification checklist for the scope in each browser.

### Checks run in a real browser

Edge 159 with a new temporary profile, the built extension, the published program and a made-up site on this computer:

- Connect in Settings wrote the key under `HKCU` and the manifest beside the program; no key of that name existed before.
- A generated password from the extension; the offer to save on sign-up, and saving.
- Filling: Veylo asked, naming Edge, the item and the site; Deny left the page empty; Allow filled both fields.
- Updating the password from a change form; a later fill gave the new password, without asking again within the ten minutes.
- With the app closed: "Veylo isn't running". With no vault open (a normal start without an account): "The vault is locked".
- Remove in Settings took the key and the manifest away.

Found and fixed there: the close button of the extension's cards had lost its style with the removal of Safari's banner. Everything the trial wrote was removed.

### Deliberate differences

- A login that asks for the master password asks for it in the approval, and so does updating it. It is never copied from the browser's menu.
- Unlocking happens in the main window; there is no choice of a palette or menu bar for it.
- Settings shows whether a browser is connected, not when it was last used.
- The browsers are a fixed list (Chrome, Edge, Firefox, Chromium, Brave, Vivaldi). Upstream also looks for others by their profile folders.
- A site with an international name is compared as it is written.
- There is no Safari extension.
- In the approval dialog, Deny (or the password box) has the focus, so a key still on its way can only refuse.
- Turning the extension on does not turn on start at login.
- A release carries the extension's zip for Chromium browsers and for Firefox (decided 2026-12-26). It is in no store.

### New terms

The user approved these terms on 2026-12-26.

| English | Vietnamese |
| --- | --- |
| browser extension | tiện ích trình duyệt |
| connect (a browser) / connected | kết nối / đã kết nối |
| allow / deny (a request) | cho phép / không cho phép |
| fill | điền |
| suggestion | gợi ý |
| logins to save | đăng nhập chờ lưu |

### Verification checklist

- [x] Verify Edge with the native host and synthetic site as recorded above.
- [x] Build both browser packages and test the login and generator menus in Edge and Chromium with a simulated background worker.
- [x] Install the unmodified Firefox ZIP temporarily in a clean Firefox 162.0.1 profile. Check injection on a local form, synchronous body replacement, reload and removal.
- [x] Reproduce the missing overlay after `document.body.replaceWith(...)` on Edge and Firefox. Track body identity and dispose the old overlay before mounting on the replacement. Verify the fix on both browsers and Chromium.
- [ ] Check native messaging in Firefox, Chromium, Chrome, Brave and Vivaldi.
- [ ] Save through a Windows notification. The earlier trial used the in-page card.
- [ ] Fill on real sites using a dedicated vault.

### For later phases

- Phase 15 (`docs/SECURITY.md`): a program of the same Windows user can start the host, and gets names, usernames, generated passwords and the account emails without a question. Filling and copying ask, naming the program. A program can fake which process started the host.

## Phase 15: Finishing and parity check

**Status (2026-12-26): done; see the four "missing" lines below, which the user has not accepted yet.**

### What was added

- Settings is in pages: General, Accounts, Security, Shortcuts, Server, Browser, About (`Views/SettingsView.awaui`, `ViewModels/SettingsSection.cs`).
- Reduce motion and reduce transparency (`Tray/PageSetup.cs`, `RootPage.awaui`), open at sign-in (`Veylo.Desktop/BrowserConnection.cs`, `RunAtLogin`).
- A Keyboard Shortcuts page (Ctrl+Shift+/), Help (F1) and About (`Views/KeyboardShortcutsView.awaui`, `HelpView.awaui`, `AboutView.awaui`); Ctrl+F goes to the search box.
- Found missing by the parity check and added: the password history of an item (`DetailView.awaui`, `DetailViewModel.cs`) and Ctrl+O in the palette for an `ssh://` login.
- `docs/SECURITY.md`.

### Tests

`SettingsPageTests` (new): each Settings page, the two reduce settings, open at sign-in and its refusal, Help, the key list, Ctrl+F, Ctrl+A, and that every button, box and entry of the main pages, dialogs and editors has a name. `CopyPageTests`, `PaletteTests`, `BrowserBridgeTests`, `ModelTests` and the extension's `GenerateOverlay.test.ts` gained tests for the items above and the fixes below. Totals: 1309 .NET tests (202 crypto, 578 vault, 529 app), 114 extension tests.

Tests without a page that run UI-thread code (`BrowserBridgeTests`, `TransferSessionTests`) use `UiThread.Run`, as the others do.

### Checks run in the published app

The published `--demo` program was driven through UI Automation: making, finding, editing and trashing a login, its password history, one-time codes, Generator, Watchtower, Sends, the palette, every Settings page, open at sign-in on and off (the registry value was written and removed), Help, the key list, Vietnamese, export through the save dialog and an import of a made-up CSV file. The later checklists record attachment and clipboard tests. The demo has no account for locking and unlocking.

It found two things, both fixed: Help named the "Shortcuts" page, which is called "System-wide shortcuts"; and in `--demo` a new item said it was made a month earlier.

Seen and not looked into: after saving a new login, the detail pane showed it while the list still marked the first row.

### Security review

Two reviewers read the program: one the new browser and import and export code, one the rest. No high finding.

| Finding | Done |
| --- | --- |
| A program of the same user can start the host and save a **new** login without a question in the app | Kept: the plan says the page's card saves a new login, and that the pipe does not stop malware of the same user. Written in `docs/SECURITY.md`; see "For the user" |
| Choosing a stricter approval time left approvals already given | Fixed: a change forgets them |
| One-time codes revealed to one browser covered any other for 60 seconds | Fixed: per browser |
| The copy and update-password approvals did not name the site | Fixed |
| A page's script could pick rows of an open menu with key presses it made up | Fixed: the two document listeners act on trusted events only |
| A space before `ssh://` passed the SSH link filter | Fixed |
| "Open" handed any `scheme://` website to Windows | Fixed: web pages and `ssh://` only |

Found when this was brought together with `main`, and fixed: a program that opened the pipe and left at once could stop the app from answering any browser until it was started again (`BridgePipeTests`).

The other limits the review listed are in `docs/SECURITY.md`. Logs are `Debug.WriteLine` of exceptions only; secret records hide their `ToString`.

**AwAUI issue 264** (masked fields are readable through UI Automation): Veylo cannot close it. Setting `aria-valuetext` on the inner input hides the value, but AwAUI's text information still holds the whole password. Only replacing the password box would help. AwAUI 0.3.25 fixed it: `Masked_fields_do_not_tell_assistive_technology_what_is_in_them` checks it.

### Parity: "Features that must exist"

Files are under `src/Veylo` unless named otherwise. `Vault.` is `src/Veylo.Vault`. Tests are class names. Nothing here was tried against a real server.

| Feature | State | Where | Test |
| --- | --- | --- | --- |
| Several accounts at once | present | `Sessions/AccountSession.cs` | `SessionPartsTests`, `SyncAllTests` |
| Vaultwarden, self-hosted Bitwarden, US and EU cloud | present | `Vault.ServerEnvironment.cs` | `EnvironmentTests`, `CloudLoginTests` |
| Password, two-step, new-device verification | present | `Vault.VaultClient.Login.cs`, `Views/SignInView.awaui` | `LoginTests`, `TwoFactorTests`, `SignInPageTests` |
| SSO | present; the Windows callback was tried in G5 only | `Veylo.Desktop/ProtocolSsoBrowser.cs` | `RegistryTextTests` (the registry text only) |
| Private CA and extra headers | present | `Vault.ServerTrust.cs`, `Views/ServerSettingsView.awaui` | `ServerTrustTests`, `AccountTests` |
| Login, card, identity, note, SSH key, bank account, driver's licence, passport | present | `Views/EditorView.awaui` | `DocumentTypesTests`, `EditingPageTests` |
| Folders, favorites, custom fields, archive, trash, clone | present | `ViewModels/VaultActions.cs` | `EditingPageTests`, `BulkPageTests`, `EditorViewModelTests` |
| History | present | `Views/DetailView.awaui` | `CopyPageTests` |
| Attachments | present | `ViewModels/EditorViewModel.cs` | `EditorViewModelTests` |
| Bulk actions | present | `Views/SelectionView.awaui` | `BulkPageTests` |
| Organizations, collections | present | `Views/VaultView.awaui`, `DialogView.awaui` | `EditorViewModelTests`, `AccountRequestTests` (no page test of the collections dialog) |
| Event logs | present | `Views/EventLogView.awaui` | `AccountRequestTests` (request only, no page test) |
| Read-only when offline | present | `ViewModels/VaultActions.cs` | `EditingPageTests` |
| Unknown item types read-only | present | `Vault.CipherCompatibility.cs` | `AccountSessionTests`, `TransferPageTests` |
| Filtered search | present | `ViewModels/VaultViewModel.cs` | `SearchFiltersTests`, `SearchPageTests` |
| Command palette | present | `Views/PaletteView.awaui` | `PaletteTests` |
| Global shortcuts | present | `Tray/QuickAccess.cs` | `PaletteTests`; registering with Windows was tried by hand |
| Tray | present | `Views/TrayPanelView.awaui` | `PaletteTests` |
| One-time codes, large type, QR scan | present | `Views/CodesView.awaui`, `LargeTypeView.awaui`, `Services/QrScanner.cs` | `PaletteTests`, `PaletteLogicTests` |
| Auto-lock, PIN | present | `State/AppModel.Protection.cs`, `Vault.PinStore.cs` | `ProtectionPageTests`, `PinStoreTests` |
| Windows Hello | present | `Views/HelloSetting.awaui`, `Views/UnlockView.awaui`, `Veylo.Vault/HelloStore.cs`, `Veylo.Desktop/WindowsHello.cs` | `ProtectionPageTests`, G4 |
| Master password re-prompt | present | `ViewModels/VaultActions.cs` | `CopyPageTests` |
| Clipboard clearing | present | `State/AppModel.Protection.cs` | `CopyPageTests` |
| Hiding from screen capture | present | `Veylo.Desktop/WindowGuard.cs` | `ProtectionPageTests` (the setting only) |
| Watchtower | present | `Views/WatchtowerView.awaui`, `Vault.Watchtower.cs` | `WatchtowerTests`, `WatchtowerPageTests` |
| Account security, emergency access | present | `Views/AccountSecurityView.awaui`, `EmergencyView.awaui` | `AccountTests` |
| Generator with history | present | `Views/GeneratorView.awaui` | `GeneratorHistoryTests`, `GeneratorPageTests` |
| Send, sharing an item by link | present | `Views/SendsView.awaui` | `SendPageTests`, `SendSessionTests` |
| Import and export | present, without KeePass (excluded) | `Vault.VaultImport.cs`, `VaultExport.cs` | `ImportFormatsTests`, `ImportExportTests`, `TransferPageTests` |
| Equivalent domains, website icons | present | `Views/DomainsView.awaui`, `Icons/IconStore.cs` | `DomainRulesTests`, `IconStoreTests` |
| Browser extension | Edge host and overlay, Chromium and Firefox overlays | `extension/`, `Browser/` | `BrowserBridgeTests`, `pnpm test` |
| English and Vietnamese | present | `Text/` | `TextTests`, `VietnamesePageTests` |

### Parity: the upstream README, lines 74 to 137

Lines already covered by the table above are not repeated. Excluded by the user and not counted: SSH agent, `tw`, Secrets agent, Auto-Type, KeePass (import and export).

| Upstream | State | Note |
| --- | --- | --- |
| Encryption V1 and V2 | present | `VaultV2Tests`, `CipherBlobTests` |
| Vaults section; several vaults together | different | A filter in the search menu picks one vault or all. No ⌘-click for several |
| Shared folders nested like your own | different | Listed under each organization with their full names, not as a tree |
| Move items into a shared vault, change shared folders, live sync | present | `BulkPageTests`, `LiveSyncTests` |
| Ctrl+click, Shift+click, Ctrl+A, drag into a folder | present | `EditingPageTests`, `SettingsPageTests` |
| Item history: created, edited, password changed, earlier passwords | present | The list opens in the detail pane, not in its own sheet, with no "how long ago" |
| Search filters typed or picked, kept between starts | present | `SearchPageTests` |
| Every shortcut on one page | different | With a search box; it does not highlight the keys you press |
| Palette puts the page's logins first | present | Browsers only |
| Palette puts another **app's** logins first | different | Not done; upstream matches native apps too |
| Enter types user name and password | different | Enter copies (Auto-Type is excluded). Ctrl, Alt and Shift with Enter differ |
| Ctrl+O connects to an `ssh://` login | present | `PaletteTests` |
| Global shortcut to fill the page | different | Excluded with Auto-Type; the extension has its own fill shortcut |
| Menu bar panel: items, codes, generator | present | The tray panel |
| Menu bar panel shows **the page's logins** | present | The page of the browser window used last, with the same setting as the palette. Browsers only. `PaletteTests` |
| New login from the active browser tab | present | `EditingServiceTests`, `PaletteTests` |
| Two-finger swipes | **missing** | A macOS trackpad gesture |
| System AutoFill for passwords, passkeys and codes | **missing** | A macOS service; no Windows equivalent is planned. Passkeys are shown, not used |
| Touch ID or PIN, one touch for every account | different | PIN and Windows Hello each unlock only the selected account |
| Lock timeout per account, or log out | present | `ProtectionPageTests`. There is one Lock button for all accounts |
| Clipboard countdown in the footer | different | The message names the time and there is a clear-now button; it does not count down |
| Browser extension browsers | different | Chrome, Edge, Chromium, Brave, Vivaldi, Firefox. Not Arc, Opera, Zen or others; no Safari |
| Sign-up suggestions, "Save this login?", search and remember, match detection | present | `pnpm test`, `BrowserBridgeTests`, `LoginSaveTests` |
| App Intents and Shortcuts | **missing** | macOS only; counted with System AutoFill as one "macOS integration" line |
| Reduce motion, reduce transparency, hide from screenshots | present | Reduce transparency only changes the backdrop of dialogs: the rest is already opaque |
| Watchtower, account security, emergency access, generator, Send, CA and headers, import list, export | present | As in the first table |

Two-finger swipes and macOS integration (System AutoFill and App Intents) remain missing. The tray panel gained the page's logins on 2026-12-26 and Windows Hello unlock was added on 2026-12-27.

### Deliberate differences

- A changed approval time forgets the approvals already given.
- One-time codes revealed in one browser do not cover another.
- The website "Open" button is offered for web pages only.
- Help is eleven short topics written for Veylo, not a port of upstream's guide.

### New terms

The user approved these terms on 2026-12-26.

| English | Vietnamese |
| --- | --- |
| reduce motion | giảm chuyển động |
| reduce transparency | giảm độ trong suốt |
| keyboard shortcuts | phím tắt bàn phím |
| help | trợ giúp |
| about | giới thiệu |
| topic | chủ đề |
| password history | lịch sử mật khẩu |
| earlier password | mật khẩu cũ |

### For the user

- Accept or not the three missing lines.
- Should a new login saved from the page's card also ask in the app? It would close the finding above at the cost of a second click.

### Verification checklist

- [x] Verify Bitwarden US login, sync, note writes, text Send and cleanup at `76e4b5b`.
- [x] Verify the trusted-event check in Edge and Chromium. Both menus ignored page-generated Enter and Escape and responded to browser keyboard input.
- [x] Publish and launch the Windows Native AOT program and pass the QR checks.
- [ ] Finish the remaining live checks in the phase checklists.
- [ ] Check forced colors, a screen reader and startup across an actual Windows sign-in.
- [x] Vietnamese review. The user checked the localized Windows demo and reported no issues.
