# Plan: port Triwarden to Veylo

Written for Claude Sonnet 5.6 (high effort), one phase per session. The user reads it to approve the work.

- **Source**: <https://github.com/sinhong2011/triwarden>, commit `cbe3750ac4b1b4ee2fb28f27f56993a8fe053a61` (Swift 6, SwiftUI, macOS 26, GPL-3.0).
- **Target**: this repository, C# 15 / .NET 11 / AwAUI 0.3.25, Native AOT, on Windows.
- **Goal**: Veylo becomes a real Vaultwarden/Bitwarden client with every Triwarden feature except those dropped in section 1.
- **A correct port means**: the same bytes in the cryptography, the same requests to the server, and the same decisions in the logic (locking, site matching, saving, searching). The UI is rebuilt in Fluent, not copied from SwiftUI line by line.

Read sections 1 to 5 in every session. After that, read only the phase you are working on.

---

## 1. Scope

### Dropped at the user's request

| Dropped | Source files not to read or port |
| --- | --- |
| SSH agent | `SSHAgentServer`, `SSHApproval*`, `SSHPublicKeyCache`, `UnixSocketLocation` (package `SSHAgent`); `SSHAgentService`, `SSHApproval*`, `SSHProcess`, `SSHAccessRecordRow`, `AccessPane`, `NotchStatus` (App) |
| The `tw` command | `CLI/main.swift`, `TerminalHelper*`, the `list`, `get`, `code`, `status` and `lock` commands in `CLIBridge` |
| Secrets agent, Tools, `.env` | package `SecretsAgent`; `Secrets*`, `Tool*`, `EnvKey*`, `EnvReferenceExport`, `LocalToolNavigation`, `APIKeyTemplate` (App); `APIKeyImport` (VaultwardenAPI) |
| Auto-Type | `AutoType.swift`, `Helpers/AutoType`, `AutoTypeProtocol`, `fillForeground`/`fillLogin`, the "Fill this page or app" shortcut, the "Type into other apps" setting |
| KeePass | `KeePassExport.swift`, `ChaCha20.swift`, the KeePass XML and KeePassXC CSV parts of `ImportFormats`/`ImportExport`, `Format.kdbx`, `KeePassExportTests`, `DevServerKeePassExportTests` |

What follows from this:

- **SSH keys remain an item type**: view, create, import from a file, edit. This needs `SSHKeyGenerator`, `SSHPrivateKey` and `SSHWire`. `ssh://` links (Connect with SSH) stay too.
- **The browser extension stays.** Upstream uses `tw` as the native-messaging host; Veylo gets its own program, `Veylo.BrowserHost`.
- **The command palette** only finds, opens, copies and runs commands. Pressing Enter on a login, when the palette was called from another app, **copies the password** and types nothing. The open page's logins still come first.
- An "API Key" item made by Triwarden is a Secure Note underneath. Veylo shows it as an ordinary note.
- KeePass is listed in section 8, "Later".

### No equivalent, or not part of the product

| Upstream | Decision |
| --- | --- |
| Credential Exchange (direct transfer between apps) | Dropped: it is reachable only through a macOS API. Do not port `CredentialExchange*` or `SSHKeyPKCS8` |
| App Intents, Shortcuts, notch | Dropped: Windows has none |
| System AutoFill, passkey provider | Section 8: needs Windows 11, and this machine runs Windows 10 |
| Paid licence, Sparkle, `promo/`, `site/` | Dropped: they belong to the original author's releases |
| Vault-door animation (`VaultDoorStage`, `GatePlates`), two-finger swipe | Section 8: decorative, and upstream ships the full door animation turned off |
| Upstream's other languages | Dropped: Veylo has **English and Vietnamese** only |
| Debug-only code | `Snapshot`, `*SelfTest`, `Bench`, `DemoVault`, `Previews`: read only to understand behaviour |

### Features that must exist

- **Accounts**: several at once; Vaultwarden, self-hosted Bitwarden, US/EU cloud; password, two-step, SSO, new-device verification; private CA and extra headers.
- **Vault**: login, card, identity, note, SSH key, bank account, driver's licence, passport; folders, favorites, custom fields, archive, trash, clone, history, attachments, bulk actions; organizations, collections, event logs; read-only when offline; unknown item types read-only.
- **Reach**: filtered search, command palette, global shortcuts, tray, one-time codes, large type, QR scan.
- **Protection**: auto-lock, PIN, Windows Hello, master password re-prompt, clipboard clearing, hiding from screen capture, Watchtower, account security, emergency access.
- **Other**: generator with history, Send, sharing an item by link, import/export, equivalent domains, website icons, browser extension, English and Vietnamese UI.

---

## 2. Mandatory rules

1. Read `AGENTS.md` and `.agents/skills/csharp-15/SKILL.md` before writing code, and `.agents/skills/awaui-debug/SKILL.md` before changing the UI. For AwAUI, read what section 3 lists for your phase.
2. **Read the original Swift file before writing its C# version.** The constants here are for cross-checking and do not replace reading. Where this plan and the source disagree, the source is right: note the difference in the progress file.
3. **Port the tests before or together with the code.** Expected values come from the original tests. Never change an expected value or skip a test to get a green run.
4. Do not invent an algorithm, an endpoint, a JSON field name or an AwAUI API. When unsure, look in the source or in the installed package.
5. Native AOT: no reflection, no `dynamic`, JSON through `JsonSerializerContext` or `JsonNode`. No pragma or attribute that hides a warning. P/Invoke uses `[LibraryImport]`, COM uses `[GeneratedComInterface]`.
6. **Never log, put in an exception, or write to disk in the clear**: master password, keys, tokens, passwords, one-time codes, request or response bodies. Exceptions, each asked for by the user: exports, saved attachments, and the clipboard. A record that holds a secret overrides `ToString`/`PrintMembers`.
7. Time comes from `TimeProvider`, randomness from `RandomNumberGenerator`. Compare MACs with `CryptographicOperations.FixedTimeEquals`. Keys are `byte[]` and are cleared with `ZeroMemory` when the vault locks. (.NET strings cannot be erased; the security document states this limit.)
8. Tests never use a real account. The default `dotnet test` makes no network call; tests against a real server run only when their environment variables are set.
9. Do not commit, push or publish unless the user asks. Stop only programs you started.
10. Every text the user sees goes through the two-language text table (Phase 6), never straight into markup. `Veylo.Crypto` and `Veylo.Vault` return **error kinds**, not sentences.
11. Code, comments, logs and **all documentation** are in English.
12. Do not use the name "Triwarden", its icon or its images in the product. Never take code from Keyguard or prizm (upstream forbids it too).

### Traps when moving from Swift to C#

| Swift | C# |
| --- | --- |
| String `==` uses Unicode canonical equivalence | `==` compares UTF-16 units. Normalize names, usernames and emails to NFC before comparing |
| A password is used as the exact UTF-8 bytes typed | **Never** normalize the master password, PIN or item passwords, even with Vietnamese diacritics: other bytes no longer open the vault |
| `password.count` counts graphemes | `Length` counts UTF-16 units. Use `StringInfo` for password length and Watchtower |
| `localizedStandardCompare` | `CompareInfo` with `IgnoreCase` and `NumericOrdering` ("Item 2" before "Item 10") |
| `localizedStandardContains` | `CompareInfo.IndexOf` with `IgnoreCase \| IgnoreNonSpace`. That flag does not turn `đ` into `d`: fold `đ/Đ` to `d` yourself, so that `dien thoai` finds `Điện thoại` |
| `URL(string:)` keeps the text as it is | `Uri` adds `/` and changes case. Store and compare `exact`/`startsWith` on the **original string** |
| `try?` swallows every error | Catch only the expected exception types and let the rest surface |
| `@MainActor`, `actor` | UI state changes only on the dispatcher; a session has one queue or a `SemaphoreSlim` |
| A `Data` slice keeps its original indices | A `Span` starts at 0. Recheck every offset |
| `UInt32` wrapping with `&+` | `unchecked` |
| `enum` with associated values | `closed record` or `union`, with a `switch` that has no `_` arm |
| UUID to 16 big-endian bytes | `Guid.ToByteArray(bigEndian: true)`; the .NET default is wrong here |
| A regular expression typed by the user | Set `matchTimeout`; an error or a timeout counts as no match |

---

## 3. Environment

- The .NET 11 SDK is in `C:\Users\Duong\.dotnet11`. The `dotnet` on PATH is version 6 and cannot build this repository.

```powershell
$env:DOTNET_ROOT = "$env:USERPROFILE\.dotnet11"; $env:PATH = "$env:DOTNET_ROOT;$env:PATH"; dotnet --version
```

- Upstream source: clone it **outside this repository** and pin the commit. Never add it to Veylo's git.

```powershell
git clone https://github.com/sinhong2011/triwarden "$env:USERPROFILE\Downloads\triwarden-upstream"
```

```powershell
git -C "$env:USERPROFILE\Downloads\triwarden-upstream" checkout cbe3750ac4b1b4ee2fb28f27f56993a8fe053a61
```

- State when this plan was written: `dotnet test` passes 20 tests.
- Measured on this machine (Windows 10 build 19045, .NET 11.0.1):

| What | Result |
| --- | --- |
| `AesGcm`, ECDSA P-256 with DER signatures, RSA-OAEP-SHA1 | Work |
| PBKDF2-SHA256, 600,000 iterations | 348 ms |
| `ChaCha20Poly1305.IsSupported`, `MLDsa.IsSupported` | **False**: a library is needed |
| Argon2, Ed25519 in .NET | Not found |
| AwAUI's `Platform.SecureStorage` | Uses Windows Credential Manager, with a size limit |
| AwAUI's `WindowOptions` | No option to hide a window from screen capture |

### AwAUI documentation per phase

The set is AwAUI's "New enterprise desktop / DataGrid app": `rules.txt`, `quickstart.txt` and `fluent.txt` in `.agents/awaui`. `CLAUDE.md` explains how to read them.

| Phase | Read |
| --- | --- |
| 0 | `rules.txt` (loaded automatically); the pages `native-aot` and, for G3 to G6, `concepts/platform-services` |
| 1 to 5 | `rules.txt` only |
| 6, 7, 10 to 13 | All three files in full |
| 8, 9 | All three files in full, plus the pages `concepts/multi-window` and `controls/primitives/focus-scope` |
| 14 | `rules.txt` for the extension, host and pipe; all three files before the Settings page and the approval dialog |
| 15 | All three files in full |

### Project layout

| Folder | Contents | Depends on |
| --- | --- | --- |
| `src/Veylo.Crypto` | `TriCrypto`, `SSHPrivateKey`, `SSHWire` | crypto library |
| `src/Veylo.Vault` | `VaultwardenAPI` and the non-UI part of `Shared` | `Veylo.Crypto` |
| `src/Veylo` (exists) | Views, view models, sessions, operating system service interfaces. Knows no desktop backend | `Veylo.Vault`, AwAUI |
| `src/Veylo.Desktop` (exists) | Startup and the Win32 implementations of those interfaces | `Veylo` |
| `src/Veylo.BrowserHost` | Small exe that relays messages between the browser and the app. References neither Crypto nor Vault | `Veylo.Bridge` |
| `src/Veylo.Bridge` | Message types and framing shared by the app and the host | nothing |
| `extension/` | Renamed copy of `BrowserExtension/WebExtension` | pnpm |
| `tests/Veylo.Crypto.Tests`, `tests/Veylo.Vault.Tests`, `tests/Veylo.Tests` | xUnit | |

Keep `SampleVaultSource` for tests and a demo mode (`--demo`: no network, no disk).

---

## 4. How each session works

**Prompt for the user to paste into a new session** (replace N):

```text
Read sections 1-5 and Phase N of docs/plans/triwarden-port.md, then read docs/plans/triwarden-port-progress.md if it exists.
Complete Phase N and nothing from another phase. Read the original Swift file before writing each C# file.
When done, run the phase's gate, update the progress file and report as section 4 describes.
```

Order of work: read the source and its tests → write the tests → write the code → `dotnet build` → `dotnet test` → `dotnet awaui check src/Veylo` when the UI changed → look at the running app → phase gate → update the progress file.

**Progress file** `docs/plans/triwarden-port-progress.md` (created in Phase 0), one section per phase: status, Swift file → C# file, tests ported out of the tests in the original file with a reason for each one left out, deliberate differences, and what is not verified.

**Report at the end of a session**: what was done, the check results with real numbers, what could not be run, and what the user has to decide. Never call something done if it was not run.

**Stop and ask the user when**:

- a crypto vector does not match after comparing every intermediate step with the source. Do not adjust things until it happens to match;
- a package outside the list approved in Phase 0 is needed;
- a Phase 0 gate fails together with its fallback;
- a step has to write to the registry (except the temporary `bitwarden` registration for SSO, approved in G5), remove or overwrite something of another app, or use a real account;
- the phase is too large for one session: finish a part that runs and is green, write the rest in the progress file, then stop.

---

## 5. Windows equivalents

| macOS | Windows | Status |
| --- | --- | --- |
| Keychain | `Platform.SecureStorage` (Credential Manager) for the refresh token and extra headers, keyed by account id | The API exists; the size limit needs a test |
| Secure Enclave + Touch ID | Windows Hello `KeyCredentialManager`: sign a fixed challenge, HKDF the signature into the key that wraps the user key | Gate G4 |
| The PIN's hardware secret | A random secret wrapped with DPAPI (CurrentUser) | Weaker than macOS: a program running as the same user can read it. Document it |
| Lock on sleep and screen lock | `WTSRegisterSessionNotification`, `WM_POWERBROADCAST` | Win32 |
| "Concealed" clipboard | The `ExcludeClipboardContentFromMonitorProcessing` format next to the text | Gate G3 |
| `NSWindow.sharingType` | `SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE)` on **every** window, separate popups included | Gate G6 |
| Menu bar panel | `Platform.Tray` plus a small borderless window | API exists |
| Carbon hot keys | `Platform.HotKeys` | API exists |
| Open at login | `Platform.AutoStart` | API exists |
| Save / Not Now notifications | `Platform.Notifications`, always with the in-app bell as the second way | Check `Capabilities` |
| The front tab's address (Apple Events) | UI Automation reading the address bar, off by default | Phase 9, may fail |
| `bitwarden://sso-callback` | See gate G5 | Approach approved, trial in G5 |
| Vision for QR codes | A QR library plus an image from the clipboard, a file or a screen region | Gate G7 |
| Unix socket + code signature | A named pipe for the current user only, plus a check of the other process's exe path | Phase 14 |
| Host manifest in the browser's folder | An HKCU registry key that points to a JSON file | Phase 14 |
| ⌘, ⌥ | Ctrl, Alt. "Hold ⌥ to reveal masked fields" becomes a "Reveal" button with a shortcut, because Alt opens menus | |

---

## 6. Phases

### Phase 0: Foundation and technical gates

No feature is ported here. The purpose is to know that the route works before much code is written.

**User decisions**

1. **Licence: approved on 2026-12-26.** Veylo is under GPL-3.0 and `LICENSE` is in the repository. Distributing it to others requires providing the source. Still to do in this phase: create `THIRD_PARTY_NOTICES.md` together with the data files below. AwAUI's repository states the MIT licence, which is compatible with GPL-3.0, but its NuGet packages declare none: copy AwAUI's MIT text into the notices. Every new package needs a licence compatible with GPL-3.0.
2. **Project documents: to be approved at the start of this phase.** `AGENTS.md` and `README.md` say that Veylo stores no secrets, writes nothing to disk and makes no network call. Change them to allow exactly what this plan covers, and list every network connection and every file written. Change the rule "Texts are in English" to: the app's texts exist in English and Vietnamese, and all documentation is in English.
3. **Test server: pending** (user, 2026-12-26). This does not block Phases 0 to 2. Before Phase 3, ask the user to choose: install WSL or Docker on this machine (neither was found), use a separate Vaultwarden server with test accounts, or continue offline. While this is pending, every phase that touches the API is marked "not tried against a real server".

**Work**: create the projects from section 3 (empty and green), add them to `Veylo.slnx`, create the progress file, and copy three data files in as embedded resources: `eff_large_wordlist.txt` (7,776 lines), `public_suffixes.txt`, `VaultV2.json` (tests).

`THIRD_PARTY_NOTICES.md` covers: Triwarden (GPL-3.0), AwAUI (MIT), EFF wordlist (CC BY 3.0 US), Public Suffix List (MPL 2.0, keep the revision note), Bitwarden sdk-internal vectors (GPL-3.0), oauth-remember-extension (MIT, for `sign-in-with.ts`), and every package added. The AwAUI documentation copied into `.agents/awaui` has no licence stated on awaui.com: settle that before making the repository public.

**Gates.** Each gate is a small trial program, published with **Native AOT** and run as the real exe. Write the measurements in the progress file.

| Gate | Must achieve | If it fails |
| --- | --- | --- |
| **G1** `BouncyCastle.Cryptography` for Argon2id, ML-DSA-44, Ed25519, ChaCha20-Poly1305 | No new trim or AOT warning; matches the Argon2id vector and `VaultV2.json`; Argon2id at 64 MiB, t=3, p=4 under 2 seconds | Try `Konscious.Security.Cryptography.Argon2` for Argon2 alone; ask the user about ML-DSA |
| **G2** TLS with a private CA | `SslClientAuthenticationOptions.CertificateChainPolicy` with `CustomTrustStore`; a wrong CA and a wrong host are still refused | Ask |
| **G3** Clipboard | The text can be pasted; the entry does **not** appear in Win+V; it is cleared after 30 seconds only if still unchanged | Call the clipboard through P/Invoke |
| **G4** Windows Hello from an unpackaged AOT app | Create a key; signing the same challenge twice gives **the same signature**; the dialog appears above the app window | PIN only; Hello moves to section 8 |
| **G5** SSO | The callback URL arrives, and the running app receives it through `UseSingleInstance` | See below |
| **G6** Hide from screen capture | `TryGetPlatformHandle` yields the Win32 handle; a screenshot does not show the window | Document the limit |
| **G7** QR reading | The library (ZXing.Net, for example) is AOT-clean and reads an otpauth code from a PNG | Pasting an `otpauth://` link only |

G5: the callback address is `bitwarden://sso-callback` (the constant `ssoRedirectURI`). Bitwarden Desktop owns that scheme too. **Approved by the user on 2026-12-26, no need to ask again**: register `HKCU\Software\Classes\bitwarden` only when the user clicks SSO, keep the earlier value, restore it when sign-in ends or is cancelled, and say so in the UI. The next launch cleans up if the app was killed in between. A real trial is still required at this gate. An embedded WebView is the second option, but some identity providers block it.

**Done when**: the 20 existing tests still pass, the build is clean, and the gate table has real results.

---

### Phase 1: V1 cryptography

**Source** `Packages/VaultCore/Sources/TriCrypto/`: `KDF`, `SymmetricKeys`, `EncString`, `RSA`, `PublicKey`, `SendCrypto`, `TOTP`, `PasswordGenerator`, `Passkey`, `SSHKeyGenerator`, `CryptoError`; also `SSHAgent/SSHPrivateKey.swift`, `SSHWire.swift`, `BigMod.swift` (replace it with `BigInteger`).
**Tests** `CryptoVectorTests`, `GeneratorTests`, `PasskeyTests`, `PublicKeyTests`, the key-reading part of `SSHAgentTests`.

**Constants**

- KDF limits at sign-in: PBKDF2 600,000 to 2,000,000 iterations; Argon2id t 2 to 10, m 16 to 1024 MiB, p 1 to 16. Outside them, **stop the sign-in**. Password-protected export files: PBKDF2 5,000 to 2,000,000.
- Salt: if the server sends one, use it exactly as sent; otherwise the email, trimmed and lower-cased. Not empty, at most 1024 UTF-8 bytes.
- Argon2id: the salt is `SHA256(salt)`, memory is `MiB * 1024` KiB, output is 32 bytes.
- Login hash: `base64(PBKDF2-SHA256(password = masterKey, salt = masterPassword, 1 iteration, 32 bytes))`.
- Stretch: HKDF **Expand only**, SHA-256, info `enc` and `mac`, 32 bytes each. Use `HKDF.Expand`, not `DeriveKey`.
- EncString type 2: `2.iv|ct|mac`. Verify the HMAC over `iv+ct` **first**, then decrypt AES-CBC. Refuse every type other than 2 and 7. A V2 key must not decrypt type 2.
- Attachment files: `[2][iv 16][mac 32][ct]`, or `[7]` followed by COSE.
- RSA PKCS#8: types 4 and 6 use OAEP-SHA1; types 3 and 5 use OAEP-SHA256; encrypting produces `4.`.
- Fingerprint: 5 EFF words, `HKDF-Expand(SHA256(spki), userId)`, base 7776, least significant digit first.
- Send: 16 bytes of material → `HKDF-SHA256(salt "bitwarden-send", info "send")` → 64 bytes. Password hash: PBKDF2, 100,000 iterations, with the material as salt.
- Generator: rejection sampling, never `%`. Passwords 5 to 128 characters, passphrases 3 to 20 words.
- Passkey: ES256, DER signature, big-endian `Guid`, flags `0x1d`/`0x5d`, the counter stays 0 unless it is already above 0.

**Vectors that must match** (password `correct horse battery staple`)

| Operation | Result |
| --- | --- |
| PBKDF2 600,000, email `Usagi@Example.com ` (with the trailing space) | `3898203f6009bc75069cef1c27d71969bf108de2bec508cdb1ac07560101cfdc` |
| Login hash | `tM3u7z89mYXDV19ySBwfDaI4vqo34N/6uwOJpzt8STU=` |
| Argon2id t3 m64 p4, `usagi@example.com` | `e9ff586b6f91d9a01a3f44615bff852c3858e680b1c817fea514081e4e779787` |
| Stretch `enc` | `adea54e90448cc15d2e8b88c6f002349f9040405675044d16c5fb3b9b18e531e` |
| Stretch `mac` | `271a61ce4037d9716749948001776d6948a9b95b9bb2f213e973c72e9bced896` |
| TOTP RFC 6238, T=59 | `94287082` |

**Done when**: every original vector passes; tests show that flipping one bit in the iv, the ct or the mac is refused; no exception contains plaintext.

---

### Phase 2: V2 cryptography

A phase of its own, because a mistake here loses data or trusts the wrong server.

**Source** `CBOR`, `VaultV2`, `DataEnvelope`, `AccountKeys`. **Tests** `VaultV2Tests` with `VaultV2.json`, `DataEnvelopeTests`.

- CBOR: keep map order, depth below 64, **check lengths before allocating**, indefinite lengths, floats of 16/32/64 bits, integers within int64. Port the original parser and do not replace it with a library: the order and the exact encoding matter.
- User key: 64 bytes is V1; 69 bytes is a V2 COSE key (algorithm -70010, with a 16-byte kid).
- XAES-256-GCM: `L = AES-ECB(0)`, K1 by doubling with `0x87`, two counter blocks 1 and 2, a 24-byte nonce split 12 + 12. The AAD is the `Encrypt0` structure with the exact header bytes received, never re-encoded.
- Content formats: text (padded to 32), legacy key, binary, COSE key, private key, CBOR. Refuse a format that does not fit where it is used.
- DataEnvelope: algorithms 3 (AES-GCM), -70010 (XAES), -70000 (legacy XChaCha20-Poly1305: the HChaCha20 from the original file plus the library's ChaCha20-Poly1305, which Windows 10 lacks). Namespace -80002 must be 2 and -80001 must be 1, checked only when present.
- `AccountKeys.validate`: security version 2; the signing key opens with the user key; ML-DSA-44 over the security state and the public key; the RSA private key matches the public one. **If one condition fails, stop the V2 sign-in or reject that sync.** There is no "ignore" path.

**Done when**: `VaultV2.json` and the official envelope vectors pass; there is a test for each failing condition of `validate`; hostile CBOR (huge lengths, deep nesting) neither uses much memory nor hangs.

---

### Phase 3: Reading data and signing in

Before starting: ask the user for the pending test-server decision from Phase 0.

**Source** `VaultwardenAPI/`: `Models`, `ServerEnvironment`, `ServerTrust`, `VaultClient`, `SyncPayload`, `Keyring`; `Shared/Connection.swift`.
**Tests** `DecodingTests`, `CloudLoginTests`, `TwoFactorTests`, `SSOTests`, `EnvironmentTests`, `APIErrorLocalizedDescriptionTests`. Replace the fake `URLProtocol` with a fake `HttpMessageHandler`.

- JSON accepts camelCase and PascalCase; keys containing `_` stay as they are. Broken `sends` or `domains` drop only that part, not the whole sync. `size` is a number or a string. `data` may be an object on old servers.
- Prelogin tries, in order: identity `accounts/prelogin/password`, identity `accounts/prelogin`, api `accounts/prelogin`. **Move on only for 404 or 405**; stop on any other error.
- Cloud prelogin sends **Veylo's own** client name, not `desktop` (upstream #321: Argon2 accounts got PBKDF2 defaults). The cloud's prelogin salt is used only when the flag `pm-27060-password-prelogin-from-sdk` is on; a self-hosted server's salt is used exactly as sent.
- Token: `grant_type=password`, scope `api offline_access`, client `desktop`, **deviceType 6** (Windows; upstream sends 7 for macOS), a deviceIdentifier that stays the same on this machine, deviceName `veylo`. `Auth-Email` in base64url only for self-hosted servers. Form encoding per RFC 3986.
- Headers `Bitwarden-Client-Name`, `Bitwarden-Client-Version` `2026.10.2`, `Device-Type`. Headers added by the user go **only to that server's own host** and do not follow a redirect to another host.
- Public `http://` addresses are refused; only the local network may use plain HTTP.
- SSO: PKCE S256, and check `state`.
- Errors: `TwoFactorProviders` as numbers or strings; recognize new-device verification, captcha and `invalid_client_version`. The message is the first non-empty field of `error_description`, `message`, `error`. The wording table is at the end of `AppModel.swift` (`handle`, line 2901).

**Done when**: the ported tests pass. With a test server: sign in with PBKDF2, Argon2id, a wrong password and TOTP, and refresh the token, on Vaultwarden 1.37.5 and 1.30.5.

---

### Phase 4: Writing data

The highest risk of losing data. Read all of the source before writing.

**Source** `CipherBlob`, `CipherEditor`, `VaultClient+More`, `Send`, `DomainRules`, `PublicSuffix`, `URIMatch`, `PwnedPasswords`, `DocumentFields`, `SyncBatch`.
**Tests** `CipherBlobTests`, `CipherCompatibilityTests`, `DocumentTypesTests` (without the `KeePassExport` part at line 114), `DomainRulesTests`, `PublicSuffixTests`, `SyncBatchTests`.

- **Every write patches the JSON the server sent** (`JsonNode`) and never rebuilds it from the model. Fields we do not understand stay untouched.
- Send `lastKnownRevisionDate`, and `encryptedFor` = the JWT's `sub` in every cipher body, including the nested one in create, import and share.
- Editing a field drops a `data` that is not a blob (#294). An empty string becomes `null`. Linked custom fields are kept. Changing the first URI removes `uriChecksum`. Match types are kept per address.
- Password history: newest first, at most 5, and update `passwordRevisionDate`.
- V2 accounts: a new personal item is a sealed blob with a fresh 64-byte item key. Moving a blob into an organization converts it to the legacy fields.
- **An unknown item type, or an item with neither a name nor a blob, is read-only.** A bulk action or an export that contains one is stopped **before the first request**.
- Attachments v2: Azure (type 1) or multipart, with the legacy route as fallback.
- Send: `authType` 0 email, 1 password, 2 none. Editing a Send must not lower its protection. A password left blank while editing means **the `password` field is not sent**; removing a password is a separate command. Links: US `https://send.bitwarden.com/#…`, EU `https://vault.bitwarden.eu/#/send/…`, self-hosted `<base>/#/send/…`.
- Public suffix: binary search, with the `!` and `*.` rules.
- HIBP: send only the first 5 characters of the SHA-1, with the header `Add-Padding: true`, and ignore lines with a count of 0.

**Done when**: a "read, then write back unchanged" test covers all 8 item types and keeps unknown fields; a test shows that a batch with an unknown item makes **no request at all**. With a test server: create, edit, trash, restore, delete, attachments and Send, and the web vault shows the same data.

---

### Phase 5: Storage, sessions, sync

**Source** `Shared/AccountStore` (without the migration of old macOS data and the AutoFill app session), `VaultDecoder`, `VaultModel`, `EquivalentDomains`, `DocumentLabels`; `App/Sources/AccountSession`, `SingleFlight`, `AccountIdentity`, `FolderTree`; `VaultwardenAPI/LiveSync`.
**Tests** `LiveChangeTests`, `SingleFlightTests`, `FolderTreeTests`, `ForegroundDomainTests`, `WebsiteHostTests`, `WebsiteSiteOnlyTests`, `ItemFieldDetailTests`.

- Account id: the first 8 bytes, in hex, of `SHA256("server|email")`, where the server is its lower-cased URL without trailing `/` and spaces.
- Under `%APPDATA%`, through `Platform.Paths`: `Accounts/<id>/account.json` and `vault.json`. Write a temporary file, then `File.Replace`. `vault.json` is the payload **still encrypted, byte for byte as the server sent it**. The refresh token and extra headers live in SecureStorage.
- Offline unlock: derive the key from the password and open the user key in the cache. No network needed.
- V2 sign-in: **the first sync must pass `AccountKeys.validate` before anything is saved to disk**. V1: save, then sync.
- Sync: single flight (`SingleFlight`), ask for the revision first, every 300 seconds, merge changes for 800 ms, load up to 20 items one by one and more than that with a full sync. Only a 401 is retried, **once**, with the refresh token.
- LiveSync: SignalR over WebSocket, `notifications/hub`, handshake `{"protocol":"messagepack","version":1}` + `0x1e`, ping `[0x02,0x91,0x06]` every 15 seconds (the first byte is the frame length), received frames have a varint length. Cipher types {0, 1, 2, 9} → update one item; everything else → full sync. Port the small MessagePack reader and do not add a SignalR package.
- Grid: `ReplaceAll` after a full sync. Keep the selected row by id, through `ApplyFilter`.
- One expired account must not block another.

**Done when**: the ported tests pass; a test shows the cache opens without a network; a test shows an interrupted write keeps the old file; looking into the data folder by hand shows no item name, item email or token in the clear (the account email in `account.json` is known and accepted).

---

### Phase 6: Signing in and viewing the vault

The UI starts here. Use `awaui-debug`, with a snapshot before and after.

**Source** `LoginView`, `UnlockView`, `OTPViews`, `ServerPicker`, `WebAuthentication`; the frame, sidebar, list and detail parts of `VaultView`; `Sidebar*`, `IconStore`, `WebsiteDetailRow`, `CodeEntry`, `DetailCopyButton`; `AppModel` (phases, accounts, selection).
**Tests** `IconStoreTests`.

**Two languages (first in this phase, before the first screen)**

- An abstract class `AppText` declares every text, with two `sealed` classes for English and Vietnamese. A missing text is a compile error; no reflection and no resource files. A text with parameters is a method; the English class handles plurals.
- On first launch, follow the Windows language (`vi` gives Vietnamese, anything else English). Settings › General offers System, English, Tiếng Việt. A change takes effect at once, in open windows, the tray and notifications too.
- Dates and numbers follow the chosen language. Data on the wire, on disk and in exports always uses `InvariantCulture`.
- **Not translated**: field names and values stored in the vault (`Sign in with`, for example), search tokens (`type:`, `is:`, `has:`), JSON field names, error messages sent by the server, the EFF wordlist.
- English texts follow upstream with the name changed to Veylo. Vietnamese is written naturally and uses these terms throughout: vault = kho, item = mục, folder = thư mục, unlock = mở khoá, trash = thùng rác. Master password, passkey, Send and Watchtower stay as they are. The user approves this glossary before the bulk translation.
- Move the texts already in `MainPage.awaui` and `VaultColumns` too. UI tests are fixed to English; add tests that open each screen in Vietnamese and a test that no text is empty.

**Screens**

- `VaultView.swift` (5,566 lines) and `AppModel.swift` (2,921 lines): find the parts by `// MARK:` and read them one at a time. **Split the view models by task** (accounts, list, detail, actions) instead of one huge `AppModel`.
- App state is a `closed record`: Login, TwoFactor, DeviceVerification, Locked, Vault.
- Layout: sidebar (vaults, types, nested folders and collections, Archive, Trash) | the existing `DataGrid` | detail. Add columns from typed delegates in `VaultColumns`.
- Secret fields are masked, with named Reveal and Copy buttons. A one-time code has a countdown ring.
- Website icons: ask only the account's own server, and allow turning them off; the disk cache is **encrypted** and its file names are keyed hashes; 6 MiB memory budget; recognize the server's placeholder image.

**Done when**: UI tests cover signing in, a wrong password, two-step, unlocking, selecting a row (by clicking a cell) and reveal; 1,000 rows scroll smoothly; the real app was looked at in light and dark, in English and Vietnamese (long texts not cut off, diacritics not clipped).

---

### Phase 7: Editing, bulk actions, organizations

**Source** `EditItemSheet`, `FormKit`, `ActionMenu`, `ItemContextMenu`, `AttachmentFiles`, `OrganizationViews`, `BrowserLoginPrefill`; the actions in `AppModel` and `VaultView`; `Shared/PasswordField`.
**Tests** `BrowserLoginPrefillTests`.

- An editor for the 8 types: custom fields, several websites with match types, TOTP, attachments (add, rename, replace, download, remove), folder, favorite, master password re-prompt, clone.
- SSH key: create Ed25519, import a file of at most 1 MiB. "Connect with SSH" rebuilds the command **only from the safe parts** of the link and starts it with an argument list, never a concatenated shell string.
- Bulk: select many, move to a folder (menu and drag and drop), archive, trash, restore, delete forever with confirmation, undo.
- Organizations: move an item into a shared vault, change its collections. Attachments opened temporarily are deleted on lock.
- Offline: write buttons are disabled, with the reason. On a revision conflict, say so and offer to reload; never overwrite.

**Done when**: UI tests cover creating, editing, cancelling with changes and deleting; each bulk command has a test where part of it fails.

---

### Phase 8: Local protection

**Source** `AppModel` (the Auto-lock section, `guarded`, `copy`), `AccountStore` (PIN, biometric), `SessionPINBridge` (only the behaviour "PIN for this session only"; do not port the socket), `CaptureShield`, the Security part of `SettingsView`.

- Defaults: lock after 15 minutes, lock on sleep, clipboard 30 seconds, lock on timeout, icons on, hiding from capture off.
- Activity is counted **inside the app** and checked every 15 seconds. Each account can have its own minutes and its own action (lock or log out).
- On lock: clear keys, decrypted items, icons in memory, generator history, undo, temporary attachments, browser approvals and logins waiting to be saved, and close every secondary window.
- PIN: an AES-GCM wrapped key, from `HKDF("triwarden-pin")` over `KDF(pin, email + "|triwarden-pin")` plus the DPAPI secret. **Change both strings to Veylo's own**, since they are used only locally. Five wrong tries erase the PIN; write the count **before** each try. By default a PIN lasts only for the session.
- Windows Hello as G4 decides. If the Hello key is lost, fall back to the master password without getting stuck.
- Master password re-prompt: passing it covers that item for 60 seconds. It applies to copy, reveal, edit, export and fill.
- Hiding from capture also covers windows opened later, the tray panel and the palette.

**Done when**: every time limit has a test with `FixedTimeProvider`; Win+L, sleep, Win+V and a screenshot were really tried; a check in the app shows that no view still holds an item after locking.

---

### Phase 9: Search, palette, tray, codes

**Source** `SearchFilters`; `VaultSearch`, `PaletteSearch`, `PaletteSettings`, `CommandPalette`, `QuickSearch`, `MenuBarExtraView`, `CodesPane`, `LargeType`, `QRScanner`, `ForegroundContext` (without `fill*`), `KeyboardShortcutsView`; `docs/search.md`.
**Tests** `SearchFiltersTests`.

- Filters `type:`, `is:`, `has:`, `folder:`/`#`, `vault:` and the aliases in `docs/search.md`. A filter becomes a chip on a space and stays between launches. A folder name that does not exist stays part of the search text.
- Palette commands are found in both languages, with or without diacritics, whichever language the app shows.
- Every word must appear in the name, username or website, in any order.
- Palette: scopes `>`, `#`, `@`, `type:`; the scores in `PaletteSearch`; at most 12 recent items, **ids only**; `gen 24`, `words 5`. Leave out the commands `fill`, `fill-submit`, `new-api-key`, `tools-*`, `install-tw`, `app-access`, `debug-notch`, and the settings entries of dropped features.
- Global shortcuts: palette (suggested `Ctrl+Shift+Space`), show the window, copy a new password, lock. If registering one fails, say so in Settings. Every command has a visible button.
- Tray: quick search, favorites, codes, generator, lock. An option keeps Veylo in the tray when the window closes.
- The open page: off by default, reads only http/https addresses, kept in memory. If UI Automation is unreliable, leave it out and note it in the progress file.
- QR: the clipboard image first, then a file or a screen region. An `otpauth-migration://` code gets its own message.

**Done when**: the ported tests pass; the palette opens from another app, works by keyboard alone and gives focus back when closed; searching 5,000 items does not stutter.

---

### Phase 10: Generator and Send

**Source** `GeneratorView`, `GeneratorHistory`, `SendView`, the item-sharing part of `AppModel`; `docs/plans/2026-10-23-share-item-by-link.md`. **Tests** `GeneratorHistoryTests`, `SignUpEmailsTests`.

- Generator: password, passphrase, PIN (4 to 16 digits), username (random, `+tag`, catch-all), Ed25519 SSH key pair, a strength bar with the same entropy formula, and a history kept only in memory and lost on lock.
- Send: text, file, sharing an item by link; expiry, access count, password, hidden text, disable; editing keeps the link. Apply the authType rules from Phase 4 exactly.

**Done when**: UI tests cover create, edit and delete. With a test server: open the link in a browser that is not signed in.

---

### Phase 11: Watchtower

**Source** `Watchtower`, `DevServer/seed_watchtower.py` (sample data).

- Weak: under 10 characters, or under 14 with fewer than 3 character classes. Insecure: `http` on a public host (skip LAN, localhost, `.local`, `.lan`, `.home.arpa`, `.internal` and names without a dot). Old password: 3 years. Card about to expire: 60 days.
- Reuse is counted per account; a group made only of copies goes to Duplicate. Score = 1 − (logins with a problem / logins).
- The breach check runs **only when clicked**. The 2FA list is downloaded at most once a week and sends nothing about the vault.
- "Change on Site" opens `/.well-known/change-password`. A guided cleanup handles reused passwords: pick the one to keep, then change or remove the rest.

**Done when**: each threshold has tests on both sides of its limit; a test shows that opening the page makes no request except for the 2FA list.

---

### Phase 12: Accounts and administration

**Source** `AccountSecurityView`, `EmergencyAccessView`, `EventLogView`, `EquivalentDomainsView`; `SettingsView` (accounts, server); `VaultClient+More`.

- Turning on the authenticator: send both the `userVerificationToken` the server just issued (newer Vaultwarden) and the password hash (older servers). If the token expired, ask for a new one instead of reporting a wrong password.
- Fingerprint, authenticator and email two-step on and off, recovery code, changing the master password, changing the KDF, the device list, signing out everywhere, approving sign-ins from other devices.
- Changing the master password or KDF: ask for the old password, warn about the consequences, then sign in again. A failure halfway must not damage the local cache.
- Emergency access: invite, confirm with the fingerprint, view, take over.
- A private CA and extra headers per server; equivalent domains, where a group with fewer than 2 domains is dropped.

**Done when**: each request has a test; every irreversible command has a confirmation that names its target. Try these on test accounts only.

---

### Phase 13: Import and export

**Source** `ImportExport`, `ImportFormats` (without the KeePassXC CSV branch at line 61, `keePassXML` at lines 109 to 136, and `KeePassXMLReader` at lines 204 to 254), `ImportDelivery`; `ImportExportView`; `Samples/Import`.
**Tests** `ImportExportTests`, `ImportExportCoverageTests`, `ImportFormatsTests` (without the KeePass tests), `ImportDeliveryTests`.

- Import: Bitwarden JSON (plain, password-protected, account-encrypted), Bitwarden CSV personal and organization, Chrome, Firefox, Apple Passwords, LastPass, 1Password CSV and `.1pux`, Proton Pass, Dashlane. A KeePass file gets the message "not supported yet".
- Export: JSON, password-protected JSON (`encKeyValidation_DO_NOT_EDIT`), CSV; personal or organization.
- `.1pux` is a zip: use `ZipArchive`, limit the unpacked size, and write nothing to disk.
- **Encrypt everything first, then send**; at most 5,000 per batch. A batch that failed or lost its reply is **never sent again**, because the server may have accepted it.
- Unencrypted export: ask for the master password again and warn. A vault with an unknown item type blocks the export.

**Done when**: the ported tests pass; exporting and importing again gives the same fields; if possible, the official Bitwarden app opens a password-protected file.

---

### Phase 14: Browser extension

**Source** `BrowserExtension/WebExtension` (TypeScript, almost all reusable); `CLIBridge.swift` (the browser commands), `LoginSaveDecision`, `SignInProvider`, `URIMatchText`; `SSHAgent/CLIProtocol`, `NativeHost`, `FramedSocketServer`, `BrowserApprovalIdentity`; the Browser part of `SettingsView`.
**Tests** `LoginSaveDecisionTests`, `SignInWithTests`, `BrowserApprovalIdentityTests`, `NativeHostTests` and `CLIProtocolTests` (the browser parts), and the existing vitest suite.

**Extension**: copy it to `extension/`; change the name, icon, Firefox id and `HOST` in `background.ts`; leave out the Safari build. Create our own key pair so the Chrome id stays the same: only the public key goes into `wxt.config.ts`, and **the private key never enters the repository**. Keep the field names of `protocol.ts`. Keep only `locales/en.json`, add a `vi.json` with the same keys, and update `i18n.test.ts`. The extension follows the browser's language; the approval dialog follows the app's.

**Host** `Veylo.BrowserHost.exe`: read frames from stdin (4-byte little-endian length + JSON), add `origin` and `browser`, pass them through the pipe, return the reply. Stdout carries **only** frames, never logs. A message from host to browser is at most 1 MB: leave out `icon` when it would be larger. The host never starts the app. App not running returns `app_not_running`; feature turned off returns `connection_disabled`.

**Pipe**: named after the user's SID, `CurrentUserOnly`, first instance only; frames with a 4-byte big-endian length, at most 8 MiB. The app gets the other side's process id and compares its exe path with the `Veylo.BrowserHost.exe` next to the app; the host checks the app the same way. Document the limit: this does not stop malware running as the same user.

**Registration**: a JSON manifest next to the app, and `HKCU\Software\…\NativeMessagingHosts\<name>` for Chrome, Edge, Chromium, Brave, Vivaldi and Mozilla. Write it only when the user clicks Connect, and offer a button that removes it. Take each browser's path from its own documentation, not from the macOS paths.

**Rules to keep**

- Commands: `match`, `fill`, `save`, `copy`, `generate`, `pending`, `search`, `remember`. Off by default.
- The URL comes from the browser (`sender.url`), never from the page. A background `match` returns no password and no one-time code.
- `fill` and `copy` need an unlocked vault, a login that belongs to the site, and an approval in the app (a dialog that names the browser, the item and the site). An approval lasts 600 seconds by default, per browser; 0 asks every time; −1 lasts until the vault locks.
- A login picked from a search for another site (`anySite`): **always ask**, and keep no approval. `remember` works once, within 60 seconds, for exactly that id and host.
- One-time codes are returned only when the user asked (`reveal`), for 60 seconds per site. With 3 seconds or less left on a code, wait for the next one.
- An item with master password re-prompt: its password and code are never copied from the browser menu, and an earlier code approval does not cover filling it.
- Saving a login: `save` only queues it (at most 8, in memory). The user answers on the page's card, in the bell or in the notification. Replacing a password from a page needs an approval. Not Now silences only that exact password.
- "Sign in with": only the 12 providers in `SignInProvider`, stored in the custom field `Sign in with`.
- Locking the vault clears every approval and the queue.

**Done when**: `pnpm test` and `pnpm compile` pass; the bridge has a test for each rule above; it was really tried in Chrome or Edge and in Firefox: fill, save, update, generate a password, app locked, app not running.

---

### Phase 15: Finishing and parity check

- Settings: General, Accounts, Security, Shortcuts, Server, Browser, About. Reduce motion, reduce transparency, open at login, save the site address only. A Keyboard Shortcuts page and Help.
- Texts: nothing written straight into markup any more; the user reads through the Vietnamese version.
- Accessibility: every button has a name, everything works by keyboard, high contrast.
- Go through each line of "Features that must exist" and the upstream README (lines 74 to 137): write **present, different or missing**, with the file and the test.
- Run `/security-review`. Check logs, exceptions, temporary files, the clipboard and AOT warnings.
- Write `docs/SECURITY.md`: what is stored where, every network connection, and the limits (strings in memory, DPAPI, same-user programs).
- Publish with AOT and take the **published exe** through every main flow:

```powershell
dotnet publish src/Veylo.Desktop -c Release -r win-x64
```

**Done when**: the parity table has no "missing" line that the user has not accepted.

---

## 7. Order

```text
0 → 1 → 2 → 3 → 4 → 5 → 6 → 7 → 8
                              ↓
          9, 10, 11, 12, 13, 14 (any order)
                              ↓
                             15
```

Do not use Veylo with a real vault before Phase 8 is done, and always keep a backup export from the web vault before the first write.

## 8. Later

| What | Notes |
| --- | --- |
| KeePass: `.kdbx` export, KeePass XML and KeePassXC CSV import | `KeePassExport`, `ChaCha20`, and the parts of `ImportFormats` named in Phase 13 |
| Windows passkey provider | Microsoft's sample needs Windows 11 24H2/25H2 and SDK 10.0.26100.7175 or later |
| Vault-door animation, swipe | Decorative |
| Automatic updates, installer | Decide when releasing |
