# Veylo security

Veylo is a client of Bitwarden-compatible servers. This page says what it stores, what it connects to and where its protection ends. It describes the code; no outside party has audited it.

## What protects the vault

The server and the disk hold the vault encrypted with keys that come from your master password. On the disk, the vault as a whole and the refresh token are sealed once more with a key made from your account key, so that only an unlocked Veylo reads them. The settings and each account are also sealed as whole files with Windows DPAPI for your Windows user, and so is each vault, by way of a key that DPAPI seals. Veylo decrypts it in memory and drops the keys and the decrypted items when it locks: after the set time without activity, when Windows locks or sleeps, when the console or a remote session disconnects, and on the Lock button.

## What is stored, and where

| Where | What | How it is protected |
| --- | --- | --- |
| `%APPDATA%\Veylo\settings.json` | Settings, the search filters, the ids of recently used items | Sealed with Windows DPAPI for your user |
| `%APPDATA%\Veylo\Accounts\<id>\account.json` | Email, server addresses, key derivation settings, the encrypted account keys | Sealed with Windows DPAPI for your user; inside, the keys are encrypted with your master password |
| `%APPDATA%\Veylo\Accounts\<id>\vault.json` | The vault as the server sent it | Encrypted with AES-256-GCM under a random key, new at each save, which is in the file sealed with Windows DPAPI for your user; inside, the whole file is sealed with AES-GCM under a key made from your account key, and the items in it are encrypted as the server sent them |
| `%APPDATA%\Veylo\Accounts\<id>\pin.json` | Only with a PIN that survives a restart: the user key under the PIN and a random secret | The secret is sealed with Windows DPAPI for your user; five wrong PINs turn the PIN off |
| `%APPDATA%\Veylo\Accounts\<id>\hello.bin` | Optional Windows Hello enrollment for a saved account, including the encrypted user key | Veylo derives an AES-GCM key from a Windows Hello signature with HKDF-SHA256. The challenge includes the account ID, a random salt and the protected user key. Veylo wraps the file with current-user DPAPI. |
| `%APPDATA%\Veylo` | A cache of the two-step login directory, and website icons | Icons are encrypted |
| Windows Credential Manager | The refresh token, extra request headers, the key of the icon cache | As Windows protects your credentials; the refresh token is also sealed with a key made from your account key |
| `%TEMP%\Veylo\Attachments` | Attachments you opened, **decrypted** | Deleted on lock, on start and when the app closes |
| Files you choose | Exports, saved attachments, downloaded Sends | Only a password-protected export is encrypted |
| Clipboard | What you copy | Left out of the clipboard history. Veylo tries to clear its copy after the set time, on lock and on exit |
| `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` | The path of the program, when "Open at sign-in" is on | |
| `HKCU\Software\…\NativeMessagingHosts` and the host with its manifest files beside the program | The browser connection, after you click Connect | Removed by Remove and by uninstalling |
| `HKCU\Software\Classes\bitwarden`, with `sso-registration.txt` as backup | Only while a single sign-on runs | The earlier value is put back |

The DPAPI seal keeps the files from other Windows users and from someone who has only the disk, as far as your Windows password holds. It does not keep them from programs that run as you. The files open only for the same Windows user on the same computer: after a copy to another computer, or after someone else reset your Windows password, the settings start over and you sign in to your accounts again. Nothing on the server is lost.

Versions before the seal wrote these files readable. Veylo seals them with DPAPI at its first start, and an account's vault and refresh token with its key when you first unlock it; traces of the old ones can stay in unused parts of the disk, in backups and in restore points. An older version cannot read sealed files: it starts with default settings and no account. Up to 0.2.0, DPAPI sealed the vault file as a whole; Veylo saves such a file in the new form when you unlock the account. Version 0.2.0 cannot read the new form and downloads the vault again.

The name of an account folder is a shortened SHA-256 of the server address and the email. It does not show them, but someone who guesses both can confirm the guess.

Deleting an account (log out) removes its folder and its Credential Manager entries. Uninstalling keeps them unless you choose to delete them. The master password is never written.

The browser extension keeps nothing on disk. It holds, in the browser's session storage, the addresses of pages with a waiting "Save login?" card and of "Sign in with" attempts.

## Network connections

| To | When |
| --- | --- |
| Your server, or `api.`, `identity.` and `notifications.bitwarden.com` / `.eu` | Signing in, syncing, every change, live sync |
| Addresses your server names for attachment and Send files | Uploading and downloading them |
| `icons.bitwarden.net`, or your server's icon service | Website icons, unless turned off. The service learns the host names of your logins |
| `api.pwnedpasswords.com` | Only when you run the breach check. The first five characters of each password's SHA-1 hash are sent |
| `api.2fa.directory` | Opening Watchtower, at most once a week |
| `api.github.com`, `github.com` and the storage GitHub names for a download | Once a day unless turned off in Settings › About, on "Check for updates", and to download an update. The request names the app and nothing else |

Other pages are opened in your own browser: single sign-on, the web vault, saved websites, Send links and Veylo's source. `ssh.exe` connects to a server when you ask it to. The browser connection is a named pipe on this computer.

Authorization and extra headers go only to your server's own address. A certificate that does not match the server's name is always refused. Plain `http` is refused except to local network names and private addresses, where tokens, the password hash and extra headers travel unencrypted.

## Limits

### Programs running as your user

Veylo does not protect you against malware that runs under your Windows account. Such a program can read the app's memory, record keys, read the clipboard and press the app's buttons through UI Automation. In particular:

- Masked fields give UI Automation only dots, since AwAUI 0.3.25 ([AwAUI issue 264](https://github.com/AwAUI/AwAUI/issues/264)). What the app shows on screen, such as a revealed password, can be read that way.
- The Credential Manager entries can be read, so extra headers and the key of the icon cache can be taken, and the icons show which websites you have logins for. The refresh token is sealed: while the vault is locked it is of no use.
- The DPAPI seal of the settings, accounts and vault files opens for such a program. It can then read what is listed under "Readable after locking". The vault file and the refresh token stay sealed until you unlock; a program that waits for that can read them from memory.
- A PIN that survives a restart can be attacked: the program can unseal the DPAPI secret, or reset the count of wrong tries.
- Veylo asks Windows to sign the same challenge when unlocking an enrolled account. Treat the signature as secret. Only approve prompts you initiated. Disabling Hello or signing out removes the local enrollment and requests deletion of the Windows credential. If the file is unreadable or Windows cannot remove the credential, an unused credential may remain on the device.
- With the browser connection on, a program can start `Veylo.BrowserHost.exe` itself. Without any question in the app it can then list the names and user names of the logins for any site, see the emails of unlocked accounts, get generated passwords, change the generator settings within their limits, and queue and save a **new** login. It cannot get a saved password or code, the names of your folders, or change an existing password, without your approval.
- The name of the browser in an approval comes from the program that started the host. A program can pretend to be your browser and use an approval that browser still holds.

### Updates

- An update is installed only when you press the button. The program comes over HTTPS from the releases of `FablePeak/Veylo` only, and is compared with the SHA-256 that GitHub names for the file before anything is replaced.
- **The files are not signed.** The hash comes from GitHub as well, so it finds a damaged download but not a release that was put there by someone who took over the GitHub account or its build. Whoever can publish a release there can change the program you get.
- The program lies in a folder your Windows user can write to, as every program installed without administrator rights. Malware that runs as you can replace it.

### In the browser

- An approval is remembered for the browser, not for the page, for the time you set (10 minutes by default, or every time, or until the vault locks). Replacing a saved password is asked about every time, whatever you set, and allowing it allows nothing else.
- If Veylo cannot identify the browser, each fill requires approval and the site cannot be added from a fill. The one-minute permissions for revealed codes and adding a site apply only to the same browser, scheme, host and port. Adding a site also requires the same account and login and works once.
- A page over plain `http` outside the local network never uses a remembered approval for a login that was not saved for `http`: each fill, and each copy or showing of a secret, is asked about and the question says that the connection is not encrypted.
- A login matches the subdomains of its site only while one owner has them, by the Public Suffix List: one saved for `duckdns.org` or `github.io` is not offered on names that others registered below it. The list is part of the program and is as old as the release. **Regular expression** websites are compared as written.
- The extension does nothing in a sandboxed frame, whatever address it shows.
- While an approval is remembered, the page's own menu is the only thing between a site and a fill. A page can cover or move things around that menu (clickjacking). It cannot read the menu or press its buttons, and key presses that its scripts make up are ignored.
- A login saved from the page's card is written when you press Save there, to the account and folder chosen on the card; the app does not ask again. Replacing a password asks every time. Showing the names of the folders on the card asks too, unless an approval is still remembered.
- When several logins could be the one whose password changed, you choose. Veylo does not take the first one, and it does not make a new login of an update whose login was changed or removed meanwhile. To tell logins of the same name apart, the card shows their username, account, the day they were edited and, where that is not enough, a few characters of the item's id; never a password or the name of a folder.
- What cannot be saved, for example while offline, waits with the account and folder you chose, in memory. It is not sent to another account by itself. Locking any account drops every login that waits.

### In the app

- Secrets are .NET strings and cannot be reliably wiped from memory.
- "Ask for master password" on an item is a check in the app, not extra encryption. Its one-time code and notes show without it.
- Even with the timer set to Never, locking any account or closing Veylo clears the last copy if the text still matches. A busy clipboard can prevent clearing even after retries. A remote desktop client can copy the text elsewhere and drop the mark that keeps it out of the history.
- An attachment you open or save is marked as coming from the internet, so Windows warns before it runs. A drive without NTFS, such as most memory sticks, does not keep the mark. Your own Sends and exports are not marked.
- An attachment that another program holds open, or that a killed process left behind, stays decrypted in `%TEMP%` until the next lock or start.
- Readable after locking, until you log out, for programs that run as you: your email, the server address and the extra headers, which Veylo needs before you type the password, and the settings, with ids of recent items and the name of a folder you filter by.
- A plain export holds every password. A CSV export does not protect cells against spreadsheet formulas: do not open one from a vault others can write to in a spreadsheet.
- Hiding from screen capture is a Windows window setting. It does not stop a camera or a program with higher rights.
- Certificates you add are trusted for every server, including Bitwarden's own, without a revocation check.

### What the server is trusted with

The server cannot read your vault. These follow from the Bitwarden protocol, and a malicious server could use them:

- "Log in with device" accepts the key that the server relays.
- Organization keys are encrypted to your public key but not signed, so a server could add an organization and read what you then save into it.
- The equivalent domain rules decide which sites a login matches, and are not encrypted.
- On items without the newer item encryption, nothing ties an encrypted value to its field.
