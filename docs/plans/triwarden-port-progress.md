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

## Phase 4: Writing data

Status: done with a fake server. Nothing was written to a real server.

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

### Not verified

- **Test server: not chosen.** Create, edit, trash, restore, delete, attachments and Send have not run against Vaultwarden, and no result was compared in the web vault.
- Bitwarden cloud: Azure upload and `send_access` were tested with a fake server only.
- `api.pwnedpasswords.com` was not called.

Checks on 2026-12-26: `dotnet build` 0 warnings, 0 errors; `dotnet test` 494 passed (20 app, 202 crypto, 272 vault).

## Phase 5: Storage, sessions, sync

Status: done with a fake server and a fake socket. Nothing is wired to the window yet: the app still shows sample data until Phase 6.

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

### Not verified

- **Test server: not chosen.** Sync, live updates through `notifications/hub` and writes through a session have not run against Vaultwarden.
- The Windows Credential Manager store was tried once with a throwaway program (values up to 20,000 characters, removed afterwards), not by a test.
- The data folder was checked by a test with made-up data, not by hand after a real sign-in.
- Decrypting runs on the calling thread, as upstream does; its time on a large vault was not measured.

Checks on 2026-12-26: `dotnet build` 0 warnings, 0 errors; `dotnet test` 634 passed (50 app, 202 crypto, 382 vault), three runs in a row.

## Phase 6: Signing in and viewing the vault

**Status (2026-12-26): done, except what needs a test server and the check that 1,000 rows scroll smoothly** (see "Not verified"). The screens work in English and Vietnamese and pass their tests.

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

- The grid shows a short horizontal scroll bar at the default window size.

### Known gaps until later phases

- A copied password stays on the clipboard and can appear in clipboard history (Win+V). Clearing and hiding it is Phase 8.
- Attachments are listed by name only.
- There is no screen for extra server headers and private CA certificates yet (Phase 12). The storage and the connection already use them.

### Not verified

- Anything with a real server: sign-in, sync, live updates, icons.
- Single sign-on and "log in with another device": no test, and no identity provider. The registry take-over and restore in `ProtocolSsoBrowser` have not been run.
- Website icons in the running app: the demo asks no server, so none were drawn.
- Scrolling 1,000 rows in the running app (only that rows are virtualized).
- The one-time code countdown in the running app.
- Screens in the running app other than the demo list, settings and the sign-in screen.
