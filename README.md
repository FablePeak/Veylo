# Veylo

A dense desktop view of vault entries: search and filter them, sort by any column, and mark a password as rotated. Built with [AwAUI](https://awaui.com) 0.3.24, its DataGrid and its MVVM package.

## Data, files and network

Veylo is being turned into a Vaultwarden and Bitwarden client, following the [port plan](docs/plans/triwarden-port.md). Today it still shows made-up sample data: it stores no password, writes no file and makes no network call. The lists below are everything the finished port is allowed to do. Anything else needs approval first.

### Network connections

| Connects to | What for | When |
| --- | --- | --- |
| Your account's server: your own, or `bitwarden.com` / `bitwarden.eu` | Signing in, sync, changes, attachments, Send, live updates, account settings | Signing in, and while signed in |
| The storage address the server hands out (Azure Blob Storage) | Attachment and Send files | When you upload or download one |
| Your account's icon service: your server, or `icons.bitwarden.net` for the cloud | Website icons. The website's domain is sent | While icons are on (the default) |
| `api.pwnedpasswords.com` | Breach check. Only the first 5 characters of each password's SHA-1 are sent | Only when you click the check |
| `api.2fa.directory` | The list of sites that offer two-step login. Nothing about the vault is sent | At most once a week, for Watchtower |

Sign-in pages (SSO), websites and Send links open in your browser; the browser makes those connections. An `ssh://` link starts your SSH program. Plain HTTP is allowed on the local network only.

### What is written on this computer

| Where | What |
| --- | --- |
| Veylo's data folder under `%APPDATA%` | For each account: its settings (server and email are readable), the vault as the server sent it, still encrypted, and, if you turn them on, the PIN and Windows Hello data. App settings, ids of recent items, search filters. Website icons, encrypted. The two-step site list |
| Windows Credential Manager | The sign-in token, extra server headers, and the key that encrypts the website icons |
| Where you choose | Exports and saved attachments, **not encrypted unless you choose an encrypted export** |
| Temporary folder | An attachment you open, deleted when the vault locks |
| Clipboard | What you copy, kept out of clipboard history and cleared after 30 seconds. A remote desktop or clipboard tool can still take a copy |
| `HKCU` registry | `Software\Classes\bitwarden` during single sign-on only, then restored. The browser extension's host, when you click Connect. The start-at-login entry, when you turn it on |

The master password, keys, tokens, passwords and one-time codes are never logged, and are never written to disk in the clear except in an export you ask for.

`--demo` and the tests use made-up data, make no network call and write no vault file.

## Languages

The app's texts will exist in English and Vietnamese. All documentation is in English.

## Requirements

- .NET 11 SDK
- For a NativeAOT publish on Windows: the Visual C++ build tools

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

## Continuous integration

GitHub Actions runs two workflows on Windows:

| Workflow | Runs on | Does |
| --- | --- | --- |
| `ci.yml` | Every pull request and push to `main` that changes more than documentation | Builds, checks the markup, runs all tests, publishes with Native AOT, starts the published program with `--demo` and keeps it as a download for 14 days |
| `release.yml` | A tag such as `v1.2.3` or `v1.2.3-beta.1` on a commit of `main` | The same checks, then a **draft** release with the zip file and its SHA-256. Readers of the repository see it only after it is published on GitHub |

The program is not signed, so Windows SmartScreen warns when a downloaded copy is started. To make the same package on your machine:

```powershell
./eng/publish.ps1 -Version 0.0.0-dev
```

## Layout

| Folder | Contents |
|---|---|
| `src/Veylo` | Page, view model, grid columns, data source |
| `src/Veylo.Desktop` | Desktop executable |
| `src/Veylo.Crypto` | Cryptography of the [port](docs/plans/triwarden-port.md), empty so far |
| `src/Veylo.Vault` | Server API and vault logic of the port, empty so far |
| `src/Veylo.Bridge` | Messages between the app and the browser host, empty so far |
| `src/Veylo.BrowserHost` | Native-messaging host for the browser extension, does nothing so far |
| `tests/Veylo.Tests` | View model tests and headless UI tests |
| `tests/Veylo.Crypto.Tests`, `tests/Veylo.Vault.Tests` | Tests of the two libraries |

## License

[GNU General Public License v3.0](LICENSE).
