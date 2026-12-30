# Privacy

Veylo keeps a copy of your vault on this computer, still encrypted, and sends your changes to your server. The master password, keys, tokens, passwords and one-time codes are never logged, and are never written to disk in the clear except in an export you ask for or an attachment you open or save.

No outside party has audited Veylo. [SECURITY.md](SECURITY.md) says how the vault is protected and where that protection ends.

The first two lists below are everything the Veylo app is allowed to do; the browser extension has a part of its own. Anything else needs approval first.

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
| Beside the program | For the browser extension, after Connect: `Veylo.BrowserHost.exe`, which the app carries inside itself, and a small file that names it and the Veylo extensions allowed to start it. They hold nothing about the vault, and Remove deletes them. During an update, the old program until the new one has started |

## The browser extension

The extension talks to the Veylo app on this computer, through the browser's native messaging, and to nothing else. It makes no network connection of its own, has no analytics and no ads, and runs no code from elsewhere. Nothing it handles is sold, given to anyone or used for anything but filling and saving your logins. The app does nothing with it beyond the two lists above.

| What it handles | Why | Where it goes |
| --- | --- | --- |
| The address of the page in the tab you are on, and of a frame with a login form | To find the logins of that site | To the app, when a page has loaded or you switch to its tab, for the right-click menu, and when you use a login field. The app keeps no history of them; only a password you generate on a page is listed with its site in the generator, in memory, until a vault locks |
| The form fields of a page | To find where a username, password or code belongs | Stays in the page |
| A username and password you typed, when you submit the form | To offer to save or update the login | To the app, which keeps them in memory and saves nothing until you answer |
| That you used "Sign in with Google" or a similar button on a site, and the email of the account you picked | To offer to remember how you sign in there | To the app, once you are back on the site |
| Names and usernames of matching logins | To show the suggestions and the right-click menu, and to ask which login a new password is for | From the app into the browser |
| The emails of your unlocked accounts, with their server where two have the same email, and the names of an account's folders | To choose where a new login is saved, and to tell logins of the same name apart | From the app into the browser. Folder names only when you open the list of folders on the card and allow it in the app |
| A username, password or one-time code from your vault | To fill it in | From the app into the page, after you allow it in the app. "Ask before filling" in Settings says how long an answer counts |

The browser keeps two things for the extension, in memory until it closes: the addresses of tabs with a login waiting to be saved, and the "Sign in with" buttons used in the last 10 minutes, with the email if one was picked. Passwords and one-time codes are never among them.

The extension asks for these permissions:

| Permission | Used for |
| --- | --- |
| Read and change data on all websites | A login form can be on any site |
| Communicate with the Veylo app (`nativeMessaging`) | The vault is in the app; the extension holds none of it |
| Right-click menu (`contextMenus`) | Fill a login or copy one of its fields |
| `storage` | The two things above that the browser keeps in memory |

To stop all of it, turn off "Allow the browser extension" in Veylo's settings, or remove the extension from the browser.

Questions about privacy: open an [issue](https://github.com/FablePeak/Veylo/issues), without anything secret in it.
