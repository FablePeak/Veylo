<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/brand/veylo-horizontal-dark.svg">
  <img src="docs/brand/veylo-horizontal.svg" alt="Veylo" height="96">
</picture>

<h1>Bitwarden and Vaultwarden desktop client for Windows</h1>

[![CI](https://img.shields.io/github/actions/workflow/status/FablePeak/Veylo/ci.yml?branch=main&style=flat-square&label=CI)](https://github.com/FablePeak/Veylo/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/FablePeak/Veylo?style=flat-square)](https://github.com/FablePeak/Veylo/releases)
![Windows 10 and 11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078d4?style=flat-square)
[![.NET 11](https://img.shields.io/badge/.NET-11-512bd4?style=flat-square)](https://dotnet.microsoft.com)
[![License](https://img.shields.io/badge/License-GPL--3.0-blue?style=flat-square)](LICENSE)

[Features](#features) • [Documentation](#documentation) • [Download](https://github.com/FablePeak/Veylo/releases)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/vault-dark.png">
  <img src="docs/images/vault-light.png" alt="The vault in Veylo, a Bitwarden and Vaultwarden client for Windows: categories and folders on the left, the item list in the middle, and a login with its one-time code on the right" width="900">
</picture>

</div>

**Veylo is an unofficial, open-source desktop client for Bitwarden and self-hosted Vaultwarden servers on Windows 10 and 11.** This native password manager shows your vault as a dense, sortable list, with search, editing, one-time codes, a generator, Send and password health checks around it. It is written in C# with [AwAUI](https://awaui.com) and published as a single Native AOT program: no web view, and no .NET runtime to install.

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
- **Browser extension.** Fills and saves logins in Chrome, Edge, other Chromium browsers and Firefox.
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

## Documentation

- [Install](docs/INSTALL.md): download Veylo, try it without an account, and add the browser extension
- [Privacy](docs/PRIVACY.md): what Veylo connects to and what it writes on your computer
- [Security](docs/SECURITY.md): how the vault is protected, and where that protection ends
- [Development](docs/DEVELOPMENT.md): build, test and publish Veylo
- [Third-party notices](THIRD_PARTY_NOTICES.md): [Triwarden](https://github.com/sinhong2011/triwarden), which Veylo is a port of, and the other work it builds on
