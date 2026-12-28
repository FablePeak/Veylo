<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/brand/veylo-horizontal-dark.svg">
  <img src="docs/brand/veylo-horizontal.svg" alt="Veylo" height="96">
</picture>

*A fast, native Windows desktop client for Bitwarden and Vaultwarden*

[![CI](https://img.shields.io/github/actions/workflow/status/FablePeak/Veylo/ci.yml?branch=main&style=flat-square&label=CI)](https://github.com/FablePeak/Veylo/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/FablePeak/Veylo?style=flat-square)](https://github.com/FablePeak/Veylo/releases)
![Windows 10 and 11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078d4?style=flat-square)
[![.NET 11](https://img.shields.io/badge/.NET-11-512bd4?style=flat-square)](https://dotnet.microsoft.com)
[![License](https://img.shields.io/badge/License-GPL--3.0-blue?style=flat-square)](LICENSE)

[Features](#features) • [Install](#install) • [Browser extension](#browser-extension) • [Privacy and security](#privacy-and-security) • [Development](#development)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/vault-dark.png">
  <img src="docs/images/vault-light.png" alt="The Veylo vault: categories and folders on the left, the item list in the middle, and a login with its one-time code on the right" width="900">
</picture>

</div>

Veylo shows your vault as a dense, sortable list, with search, editing, one-time codes, a generator, Send and password health checks around it. It is written in C# with [AwAUI](https://awaui.com) and published as a single Native AOT program: no web view, and no .NET runtime to install.

> [!WARNING]
> Veylo is in development and not ready for production. Do not keep real passwords in it yet. The [verification checklist](docs/plans/triwarden-port-progress.md) says what has been tested against Bitwarden and Vaultwarden, and what has not.

## Features

- **Your whole vault.** Logins, cards, identities, notes, SSH keys, bank accounts, driver's licences and passports, with folders, favorites, Archive, Trash and the shared vaults of your organizations. Several accounts can be open at once.
- **Quick search.** Filter the list with terms such as `type:card`, `#Work`, `has:otp` or `is:weak`, or open search and commands with <kbd>Ctrl</kbd>+<kbd>K</kbd> in Veylo and <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>Space</kbd> from any program.
- **One-time codes.** All codes on one page, with the seconds left. Add one from a QR code on the screen, in a picture or on the clipboard.
- **Generator.** Passwords, passphrases, usernames, PINs and SSH keys.
- **Watchtower.** Finds weak, reused, breached and old passwords, `http://` sites, duplicate logins, expiring cards, and sites that offer two-step login.
- **Send.** Share a text or a file through an encrypted link that expires.
- **Unlock your way.** Master password, PIN or Windows Hello. Veylo locks after a time without use, and when Windows locks or sleeps.
- **Import and export.** Import from Bitwarden, 1Password, LastPass, Proton Pass, Dashlane, Apple Passwords and browsers. Export as Bitwarden JSON, with or without a password, or CSV.
- **At home on Windows.** Light and dark themes, a tray panel, system-wide shortcuts, and an interface in English and Vietnamese.

<table>
  <tr>
    <td width="50%"><img src="docs/images/palette.png" alt="Search and commands, with suggested items and commands"><br><div align="center">Search and commands</div></td>
    <td width="50%"><img src="docs/images/codes.png" alt="The list of one-time codes with their countdowns"><br><div align="center">One-time codes</div></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/images/generator.png" alt="The password generator with its options"><br><div align="center">Generator</div></td>
    <td width="50%"><img src="docs/images/watchtower.png" alt="Watchtower with its score and a list of duplicate logins"><br><div align="center">Watchtower</div></td>
  </tr>
</table>

*The screenshots show the made-up sample data of the demo.*

## Install

Download Veylo for 64-bit Windows 10 or 11 from the [releases](https://github.com/FablePeak/Veylo/releases):

| File | For |
| --- | --- |
| `Veylo-…-win-x64-setup.exe` | Installs Veylo for your Windows user, without administrator rights |
| `Veylo-…-win-x64.exe` | The program itself. Put it in a folder of your own and start it |
| `Veylo-…-win-x64.zip` | The same program with the license and the notices |

> [!NOTE]
> The files are not signed, so Windows SmartScreen warns when you start one. Each has its SHA-256 beside it.

Then sign in with your account on `bitwarden.com`, `bitwarden.eu` or your own server.

**Try it without an account.** Start the program with `--demo` to look around in sample data. The demo makes no network call and writes no vault file.

**Unlock with Windows Hello.** Turn it on for an account in Settings › Accounts. Keep your master password: you need it again if your Windows sign-in options change.

**Updates.** Veylo looks for a new version once a day, which you can turn off in Settings › About. It installs one only when you press "Update and restart".

**Uninstall.** Remove Veylo in Windows Settings › Apps. You are asked whether the vault copy, the settings and the saved sign-ins go too.

> [!TIP]
> Press <kbd>F1</kbd> for help and <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>/</kbd> for every keyboard shortcut.

## Browser extension

The [extension](extension/README.md) fills and saves logins in Chrome, Edge, other Chromium browsers and Firefox. It is not in any browser's store, so you load it yourself:

1. Download `veylo-extension-…-chrome.zip` or `veylo-extension-…-firefox.zip` from the [releases](https://github.com/FablePeak/Veylo/releases), and load it as [its README](extension/README.md#install-it) says.
2. In Veylo, open Settings › Browser and turn on "Allow the browser extension".
3. Press **Connect** next to your browser.

The extension talks to Veylo on your computer only, through a pipe that only your Windows user can open. It suggests names and usernames; Veylo asks you before it fills or copies a secret, and can remember your answer for a time you set. Another program that runs as your Windows user can use the same connection: see [its limits](docs/SECURITY.md#programs-running-as-your-user).

## Privacy and security

Veylo keeps a copy of your vault on this computer, still encrypted, and sends your changes to your server. The master password, keys, tokens, passwords and one-time codes are never logged, and are never written to disk in the clear except in an export you ask for or an attachment you open or save.

No outside party has audited Veylo. [docs/SECURITY.md](docs/SECURITY.md) says how the vault is protected and where that protection ends.

The two lists below are everything Veylo is allowed to do. Anything else needs approval first.

<details>
<summary><b>Network connections</b></summary>
<br>

| Connects to | What for | When |
| --- | --- | --- |
| Your account's server: your own, or `bitwarden.com` / `bitwarden.eu` | Signing in, sync, changes, attachments, Send, live updates, account settings | Signing in, and while signed in |
| The storage address the server hands out (Azure Blob Storage) | Attachment and Send files | When you upload or download one |
| Your account's icon service: your server, or `icons.bitwarden.net` for the cloud | Website icons. The website's domain is sent | While icons are on (the default) |
| `api.pwnedpasswords.com` | Breach check. Only the first 5 characters of each password's SHA-1 are sent | Only when you click the check |
| `api.2fa.directory` | The list of sites that offer two-step login. Nothing about the vault is sent | At most once a week, for Watchtower |
| `api.github.com`, and `github.com` with the storage it names for a download | The latest release of Veylo, and the new program. Nothing about you, the vault or the version you have is sent | Once a day while "Look for a new version once a day" is on (the default), when you click the check, and when you install an update |

Sign-in pages (SSO), websites and Send links open in your browser; the browser makes those connections. An `ssh://` link starts your SSH program. Plain HTTP is allowed on the local network only.

</details>

<details>
<summary><b>What is written on this computer</b></summary>
<br>

| Where | What |
| --- | --- |
| Veylo's data folder under `%APPDATA%` | Each account's settings (server and email are readable), the encrypted vault as the server sent it, and optional PIN and Windows Hello data. App settings, ids of recent items, search filters. Website icons, encrypted. The two-step site list |
| Windows Credential Manager | The sign-in token, extra server headers, and the key that encrypts the website icons |
| Where you choose | Exports and saved attachments, **not encrypted unless you choose an encrypted export** |
| Temporary folder | An attachment you open, deleted when the vault locks. File downloads and large uploads also use encrypted temporary files, deleted when closed. Allow about one file’s size per transfer, or two for a rename. The demo holds large files this way until you delete them or exit |
| Clipboard | Copies stay out of clipboard history. Veylo tries to clear them after 30 seconds by default, on lock and on exit. A remote desktop or clipboard tool can still take a copy |
| `HKCU` registry | `Software\Classes\bitwarden` during single sign-on only, then restored. The browser extension's host, when you click Connect next to a browser, removed by Remove. An entry under `Software\Microsoft\Windows\CurrentVersion\Run`, when you turn on "Open Veylo when you sign in to Windows" |
| Beside the program | For the browser extension, after Connect: `Veylo.BrowserHost.exe`, which the app carries inside itself, and a small file that names it and the one extension allowed to start it. They hold nothing about the vault, and Remove deletes them. During an update, the old program until the new one has started |

</details>

## Development

You need Windows and the [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0). Clone the repository, then start Veylo with sample data:

```powershell
dotnet run --project src/Veylo.Desktop -- --demo
```

Leave out `-- --demo` to sign in to an account. Build and test everything with:

```powershell
dotnet build
```

```powershell
dotnet test
```

[extension/README.md](extension/README.md#build) says how to build the browser extension, which needs Node.js 24 and pnpm.

### Publish

A Native AOT publish also needs PowerShell 7 and the Visual C++ build tools with their CMake:

```powershell
dotnet publish src/Veylo.Desktop -c Release -r win-x64
```

The first publish downloads the source of [ZXing-C++](https://github.com/zxing-cpp/zxing-cpp), checks its SHA-256 and builds it into `artifacts/native`. Add `-p:StackTraceSupport=true` to keep managed stack traces for diagnosis.

To make the same files as a release (the installer only with [Inno Setup 6](https://jrsoftware.org/isinfo.php)):

```powershell
./eng/publish.ps1 -Version 0.0.0-dev
```

### Project layout

| Folder | Contents |
| --- | --- |
| `src/Veylo` | The app: pages, view models, sessions, search, tray, texts and sample data |
| `src/Veylo.Desktop` | The executable, and what needs Windows: the registry, DPAPI, Windows Hello, screen capture, SSH |
| `src/Veylo.Crypto` | Keys, encrypted values, one-time codes and the generators |
| `src/Veylo.Vault` | Server API, vault data, saved accounts and settings, Watchtower |
| `src/Veylo.Bridge`, `src/Veylo.BrowserHost` | The connection to the browser extension and its native-messaging host |
| `extension` | The browser extension (TypeScript, WXT and Solid) |
| `tests` | Tests of the app, its headless UI and the libraries, and a Native AOT check |
| `eng` | Publishing, the installer and measuring tools |

### Continuous integration

[`ci.yml`](.github/workflows/ci.yml) builds, tests and publishes every change to more than documentation, and tries the installer. [`release.yml`](.github/workflows/release.yml) runs the same checks for a tag such as `v1.2.3` on `main` and prepares a **draft** release. The version comes from the tag; raise the one in `Directory.Build.props` with it.

## Acknowledgements

Veylo is a port to C# of [Triwarden](https://github.com/sinhong2011/triwarden). [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) lists the other work it builds on.
