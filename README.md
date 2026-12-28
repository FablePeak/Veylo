# Veylo

> **Veylo is in development and not ready for production.** Do not keep real passwords in it yet. A limited Bitwarden US test covered sign-in, sync, a secure note and a text Send. Local Vaultwarden 1.30.5 and 1.37.5 tests also covered attachments and file Sends. Paid Bitwarden cloud uploads remain unverified. See the [verification checklist](docs/plans/triwarden-port-progress.md) for details.

A desktop client for Bitwarden and Vaultwarden on Windows: a dense view of your vault with search, editing, one-time codes, a generator, Send, password health checks and account settings. Built with [AwAUI](https://awaui.com) 0.3.27, its DataGrid and its MVVM package.

## Install

Each [release](https://github.com/FablePeak/Veylo/releases) has the app for 64-bit Windows 10 and 11 in three forms:

| File | For |
| --- | --- |
| `Veylo-…-win-x64-setup.exe` | Installs Veylo for your Windows user, without administrator rights, with an entry in the Start menu. Remove it in Windows Settings › Apps; you are asked whether the vault copy, the settings and the saved sign-ins go too |
| `Veylo-…-win-x64.exe` | The program itself. Nothing is installed: put it in a folder of your own and start it |
| `Veylo-…-win-x64.zip` | The same program with the license and the notices |

The files are not signed, so Windows SmartScreen warns when a downloaded one is started. Each has its SHA-256 beside it.

**Updates.** Settings › About looks for a newer version, and Veylo looks once a day by itself unless you turn that off there. A new version is installed only when you press "Update and restart".

## Data, files and network

Veylo signs in to your account, keeps a copy of your vault on this computer, still encrypted, and sends your changes to the server. With `--demo` it shows made-up sample data instead.

Veylo is a port of Triwarden. The [progress notes](docs/plans/triwarden-port-progress.md) track implementation and testing against the [port plan](docs/plans/triwarden-port.md). See [docs/SECURITY.md](docs/SECURITY.md) for the limits of Veylo's protection.

After signing in, open **Settings → Accounts → Unlock with Windows Hello** for the account you want to unlock on this PC. Confirm your master password and follow the Windows prompts. The option stays on after a restart. Keep your master password available in case you change your Windows sign-in options or need to set up Hello again.

Every shortcut is listed in Veylo itself: Ctrl+Shift+/ shows the list, F1 the help.

The lists below are everything the finished port is allowed to do. Anything else needs approval first.

### Network connections

| Connects to | What for | When |
| --- | --- | --- |
| Your account's server: your own, or `bitwarden.com` / `bitwarden.eu` | Signing in, sync, changes, attachments, Send, live updates, account settings | Signing in, and while signed in |
| The storage address the server hands out (Azure Blob Storage) | Attachment and Send files | When you upload or download one |
| Your account's icon service: your server, or `icons.bitwarden.net` for the cloud | Website icons. The website's domain is sent | While icons are on (the default) |
| `api.pwnedpasswords.com` | Breach check. Only the first 5 characters of each password's SHA-1 are sent | Only when you click the check |
| `api.2fa.directory` | The list of sites that offer two-step login. Nothing about the vault is sent | At most once a week, for Watchtower |
| `api.github.com`, and `github.com` with the storage it names for a download | The latest release of Veylo, and the new program. Nothing about you, the vault or the version you have is sent | Once a day while "Look for a new version once a day" is on (the default), when you click the check, and when you install an update |

Sign-in pages (SSO), websites and Send links open in your browser; the browser makes those connections. An `ssh://` link starts your SSH program. Plain HTTP is allowed on the local network only.

### What is written on this computer

| Where | What |
| --- | --- |
| Veylo's data folder under `%APPDATA%` | Each account's settings (server and email are readable), the encrypted vault as the server sent it, and optional PIN and Windows Hello data. App settings, ids of recent items, search filters. Website icons, encrypted. The two-step site list |
| Windows Credential Manager | The sign-in token, extra server headers, and the key that encrypts the website icons |
| Where you choose | Exports and saved attachments, **not encrypted unless you choose an encrypted export** |
| Temporary folder | An attachment you open, deleted when the vault locks. File downloads and large uploads also use encrypted temporary files, deleted when closed. Allow about one file’s size per transfer, or two for a rename. The demo holds large files this way until you delete them or exit |
| Clipboard | Copies stay out of clipboard history. Veylo tries to clear them after 30 seconds by default, on lock and on exit. A remote desktop or clipboard tool can still take a copy |
| `HKCU` registry | `Software\Classes\bitwarden` during single sign-on only, then restored. The browser extension's host, when you click Connect next to a browser, removed by Remove. An entry under `Software\Microsoft\Windows\CurrentVersion\Run`, when you turn on "Open Veylo when you sign in to Windows" |
| Beside the program | For the browser extension, after Connect: `Veylo.BrowserHost.exe`, which the app carries inside itself, and a small file that names it and the one extension allowed to start it. They hold nothing about the vault, and Remove deletes them. During an update, the old program until the new one has started |

The master password, keys, tokens, passwords and one-time codes are never logged, and are never written to disk in the clear except in an export you ask for.

`--demo` and the tests use made-up data, make no network call and write no vault file.

## Browser extension

The extension in [extension/](extension/README.md) fills and saves logins in Chrome, Edge, other Chromium browsers and Firefox. It talks to Veylo through `Veylo.BrowserHost.exe`, which Veylo puts beside itself when you press Connect, and through a pipe that only your Windows user can open. Nothing goes over the network.

It is not in any browser's store. Each release carries it as `veylo-extension-…-chrome.zip` (Chrome, Edge and other Chromium browsers) and `veylo-extension-…-firefox.zip`, and you load it yourself, as [its README](extension/README.md) says. Then turn on "Allow the browser extension" in Settings and press Connect next to the browser.

The connection is off until you turn it on. Suggestions show names and usernames only. Filling and copying are asked about in Veylo, in a question that names the browser, the item and the site, and nothing is saved without your answer. A program that runs under your own Windows user can start the host too: without asking you it can see the names and usernames of logins, and for anything secret you are asked, with that program's name.

## Languages

The app is in English and Vietnamese. All documentation is in English.

## Requirements

- .NET 11 SDK
- For the browser extension: Node.js 24 and pnpm
- For a NativeAOT publish on Windows: PowerShell 7 and the Visual C++ build tools with their CMake. The first publish downloads the source of [ZXing-C++](https://github.com/zxing-cpp/zxing-cpp), checks its SHA-256 and builds it into `artifacts/native`

## Commands

```powershell
dotnet build
```

```powershell
dotnet test
```

```powershell
dotnet run --project src/Veylo.Desktop
```

```powershell
dotnet publish src/Veylo.Desktop -c Release -r win-x64
```

Release publishes optimize for size and embed a compressed browser host. To retain managed stack traces for diagnosis, add `-p:StackTraceSupport=true` to the publish command. Keep the corresponding PDB for native debugging.

## Continuous integration

GitHub Actions runs two workflows on Windows:

| Workflow | Runs on | Does |
| --- | --- | --- |
| `ci.yml` | Every pull request and push to `main` that changes more than documentation | Builds, checks the markup, runs all tests, publishes with Native AOT, starts the published program with `--demo`, installs, updates and uninstalls it, and keeps it as a download for 14 days. Tests, type-checks and packs the browser extension, kept as a download too |
| `release.yml` | A tag such as `v1.2.3` or `v1.2.3-beta.1` on a commit of `main` | The same checks, then a **draft** release with the installer, the program and the zip file of the app and the zip files of the browser extension, each with its SHA-256. The version comes from the tag; raise the one in `Directory.Build.props` with it. Readers of the repository see it only after it is published on GitHub |

To make the same files on your machine (the installer only with [Inno Setup 6](https://jrsoftware.org/isinfo.php)):

```powershell
./eng/publish.ps1 -Version 0.0.0-dev
```

## Layout

| Folder | Contents |
|---|---|
| `src/Veylo` | The app: pages, view models, sessions, search, tray, texts and sample data |
| `src/Veylo.Desktop` | Desktop executable, and what needs Windows: the registry, DPAPI, screen capture, SSH |
| `src/Veylo.Crypto` | Cryptography: keys, encrypted values, one-time codes, the generators |
| `src/Veylo.Vault` | Server API, vault data, saved accounts and settings, Watchtower |
| `src/Veylo.Bridge` | Messages between the app and the browser host, the pipe, and the registration with browsers |
| `src/Veylo.BrowserHost` | Native-messaging host for the browser extension |
| `extension` | The browser extension (TypeScript, WXT and Solid) |
| `tests/Veylo.Tests` | View model tests and headless UI tests |
| `tests/Veylo.Crypto.Tests`, `tests/Veylo.Vault.Tests` | Tests of the two libraries |
| `tests/Veylo.AotCheck` | A small Native AOT program that reads QR codes with the linked library; `eng/publish.ps1` runs it |

## License

[GNU General Public License v3.0](LICENSE).
