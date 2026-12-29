# Privacy

Veylo keeps a copy of your vault on this computer, still encrypted, and sends your changes to your server. The master password, keys, tokens, passwords and one-time codes are never logged, and are never written to disk in the clear except in an export you ask for or an attachment you open or save.

No outside party has audited Veylo. [SECURITY.md](SECURITY.md) says how the vault is protected and where that protection ends.

The two lists below are everything Veylo is allowed to do. Anything else needs approval first.

## Network connections

| Connects to | What for | When |
| --- | --- | --- |
| Your account's server: your own, or `bitwarden.com` / `bitwarden.eu` | Signing in, sync, changes, attachments, Send, live updates, account settings | Signing in, and while signed in |
| The storage address the server hands out (Azure Blob Storage) | Attachment and Send files | When you upload or download one |
| Your account's icon service: your server, or `icons.bitwarden.net` for the cloud | Website icons. The website's domain is sent | While icons are on (the default) |
| `api.pwnedpasswords.com` | Breach check. Only the first 5 characters of each password's SHA-1 are sent | Only when you click the check |
| `api.2fa.directory` | The list of sites that offer two-step login. Nothing about the vault is sent | At most once a week, for Watchtower |
| `api.github.com`, and `github.com` with the storage it names for a download | The latest release of Veylo, and the new program. Nothing about you, the vault or the version you have is sent | Once a day while "Look for a new version once a day" is on (the default), when you click the check, and when you install an update |

Sign-in pages (SSO), websites and Send links open in your browser; the browser makes those connections. An `ssh://` link starts your SSH program. Plain HTTP is allowed on the local network only.

## What is written on this computer

| Where | What |
| --- | --- |
| Veylo's data folder under `%APPDATA%` | Sealed for your Windows user: each account's settings with server and email, the vault, which also needs your unlocked account to read, and the app settings with ids of recent items and search filters. Optional PIN and Windows Hello data. Website icons, encrypted. The two-step site list |
| Windows Credential Manager | The sign-in token, which also needs your unlocked account to read, extra server headers, and the key that encrypts the website icons |
| Where you choose | Exports and saved attachments, **not encrypted unless you choose an encrypted export** |
| Temporary folder | An attachment you open, deleted when the vault locks. File downloads and large uploads also use encrypted temporary files, deleted when closed. Allow about one file’s size per transfer, or two for a rename. The demo holds large files this way until you delete them or exit |
| Clipboard | Copies stay out of clipboard history. Veylo tries to clear them after 30 seconds by default, on lock and on exit. A remote desktop or clipboard tool can still take a copy |
| `HKCU` registry | `Software\Classes\bitwarden` during single sign-on only, then restored. The browser extension's host, when you click Connect next to a browser, removed by Remove. An entry under `Software\Microsoft\Windows\CurrentVersion\Run`, when you turn on "Open Veylo when you sign in to Windows". The name of its notifications, and what Windows calls when you click one, under `Software\Classes\AppUserModelId\Veylo.Desktop`, once you allow the browser extension, removed when you uninstall Veylo |
| Beside the program | For the browser extension, after Connect: `Veylo.BrowserHost.exe`, which the app carries inside itself, and a small file that names it and the one extension allowed to start it. They hold nothing about the vault, and Remove deletes them. During an update, the old program until the new one has started |
