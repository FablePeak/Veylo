# Open work

The port of [triwarden](https://github.com/sinhong2011/triwarden) to Veylo is done. This page lists only what is missing
or waiting. Remove a line once it is done.

## Not built yet

- **KeePass**: import of `.kdbx`, KeePass XML and KeePassXC CSV files, and export to `.kdbx`.
- **Two-step methods at sign-in**: only codes from an authenticator app work. Email, YubiKey, Duo and security keys do not.
- **Passkeys**: they are shown and kept, but Veylo cannot sign in to a site with one. A Windows passkey provider needs
  Windows 11.
- **Clock notice in the browser extension**: the app warns when this computer's clock is wrong, the extension does not.
- **Palette**: it puts the logins of the open web page first, not those of another desktop app.
- **Send**: a file is chosen with a button and cannot be dropped onto the form.

## Pending: needs an account or a system that is not available

These are built, but not tried live.

- Attachments and file Sends on Bitwarden's cloud, and probably Archive: they need Premium. Attachments and file Sends
  work on Vaultwarden.
- SSO with a real identity provider.
- A live account with V2 encryption, and Veylo's V2 items in another Bitwarden client.
- A passkey stored by Veylo, used on a real site.
- Organizations and accounts: invitation mail, account recovery, emergency access and takeover.

## Not checked yet

- **Locking**: on sleep and on a remote disconnect, with secondary windows open. Hiding from capture over remote desktop.
- **Windows**: start at sign-in, forced colors, a screen reader, Win+V after a copy.
- **Mouse**: dragging rows and right-click menus with a physical mouse.
- **Palette**: over an elevated window, on another virtual desktop, on a monitor of another scale.
- **SSH**: signing in to a real server from an item.
- **QR codes**: one of a real service read from the screen. From a picture file it works.
- **Browser extension**: the connection in Firefox, Chromium, Chrome, Brave and Vivaldi, filling on real sites, and saving
  through a Windows notification. Detecting the open page in Brave and Vivaldi.
- **Import**: fresh exports of the other password managers.

## Not planned

Left out on purpose: the SSH agent, the `tw` command, the secrets agent, typing into other programs, other languages than
English and Vietnamese, and what exists only on macOS (System AutoFill, Shortcuts, Credential Exchange, trackpad swipes, a
Safari extension).
