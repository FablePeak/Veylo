# Triwarden port: progress

Plan: [triwarden-port.md](triwarden-port.md). One section per phase.

## Phase 0: Foundation and technical gates

**Status (2026-12-26): G1, G2, G3, G5, G6 and G7 passed. G4 has not been run**, and the new wording in `README.md` is not approved yet.

### Done

- Upstream cloned to `%USERPROFILE%\Downloads\triwarden-upstream` at `cbe3750ac4b1b4ee2fb28f27f56993a8fe053a61`.
- New projects, added to `Veylo.slnx`: `Veylo.Crypto`, `Veylo.Vault`, `Veylo.Bridge`, `Veylo.BrowserHost`, `Veylo.Crypto.Tests`, `Veylo.Vault.Tests`. `Veylo` now references `Veylo.Vault`.
- Data files copied byte for byte from upstream's git objects and embedded: `eff_large_wordlist.txt` (7,776 lines), `public_suffixes.txt` (10,133 rules), `VaultV2.json`. `.gitattributes` keeps their bytes (upstream stores them with CRLF).
- Three tests check that the embedded files are there and complete.
- `THIRD_PARTY_NOTICES.md`.
- `BouncyCastle.Cryptography` 2.7.0 (MIT) added to `Veylo.Crypto`.

### Project documents (user decision 2)

- **`AGENTS.md`: the user said not to write anything to it** (2026-12-26). It is unchanged, so it still says that Veylo stores no secrets, saves nothing to disk and makes no network call, that texts are in English, and its folder table does not list the new projects. These contradict the plan from Phase 3 on (secrets and network), Phase 5 (disk) and Phase 6 (Vietnamese). Do not edit it without a new request.
- **`README.md`: the new wording about secrets, disk and network is not approved yet.** Only its folder table was updated.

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

Pending (user, 2026-12-26). Ask before Phase 3.
