# Install Veylo

Download Veylo for 64-bit Windows 10 or 11 from the [releases](https://github.com/FablePeak/Veylo/releases):

| File | For |
| --- | --- |
| `Veylo-…-win-x64-setup.exe` | Installs Veylo for your Windows user, without administrator rights, with an entry in the Start menu and an icon on the desktop |
| `Veylo-…-win-x64.exe` | The program itself, without installing: no Start menu entry and no icon. Put it in a folder of your own and start it |
| `Veylo-…-win-x64.zip` | The same program with the license and the notices |

> [!NOTE]
> The files are not signed, so Windows SmartScreen warns when you start one. Each has its SHA-256 beside it.

Then sign in with your account on `bitwarden.com`, `bitwarden.eu` or your own server.

**Try it without an account.** Start the program with `--demo` to look around in sample data. The demo makes no network call and writes no vault file.

**Log in with another device.** Instead of typing your master password, enter your email, press "Log in with another device" and approve the request where you are already signed in, for example in the web vault. Approve it only if both show the same phrase. Veylo then logs in by itself; it waits up to 15 minutes, and asks for your two-step code if the account needs one. The account must have logged in on this computer with its master password once before.

**Your own server.** In Settings › Accounts, add the certificate authority of a server that uses a private one, and the extra headers an access proxy asks for. They are used from the next connection on; you do not have to sign in again. When Veylo says at sign-in that the certificate is not trusted, open the settings with the gear on that page, add the authority, go back and log in again.

**Unlock with Windows Hello.** Turn it on for an account in Settings › Accounts. Windows Hello itself has to be set up first: in Windows, Settings › Accounts › Sign-in options, add a Windows Hello PIN. Keep your master password: you need it again if your Windows sign-in options change.

**Updates.** Veylo looks for a new version once a day, which you can turn off in Settings › About. It installs one only when you press "Update and restart".

**Uninstall.** Remove Veylo in Windows Settings › Apps. You are asked whether the vault copy, the settings and the saved sign-ins go too.

> [!TIP]
> Press <kbd>F1</kbd> for help and <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>/</kbd> for every keyboard shortcut.

## Browser extension

The [extension](../extension/README.md) fills and saves logins in Chrome, Edge, other Chromium browsers and Firefox.

1. Add the extension:
   - **Edge:** install it from [Microsoft Edge Add-ons](https://microsoftedge.microsoft.com/addons/detail/veylo/bcmebdfjjbajbojegojenboookcmjmjd). It needs Veylo 0.2.7 or later, and Edge keeps it up to date. If you added the extension by hand before, remove that one in `edge://extensions`, so that there are not two.
   - **Other browsers:** it is not in their stores yet. Download `veylo-extension-…-chrome.zip` or `veylo-extension-…-firefox.zip` from the [releases](https://github.com/FablePeak/Veylo/releases), and load it as [its README](../extension/README.md#install-it) says.
2. In Veylo, open Settings › Browser and turn on "Allow the browser extension".
3. Press **Connect** next to your browser. It says "Waiting for the extension", with the steps for your browser below, and changes to "Connected" when the extension has reached Veylo. Open any web page if it keeps waiting.

When you select a login field, the logins of that site show above it; turn that off with "Show suggestions when a login field is focused". The Veylo icon beside the field and the right-click menu work either way.

The extension talks to Veylo on your computer only, through a pipe that only your Windows user can open. It suggests names and usernames; Veylo asks you before it fills or copies a secret, and can remember your answer for a time you set. Another program that runs as your Windows user can use the same connection: see [its limits](SECURITY.md#programs-running-as-your-user).
