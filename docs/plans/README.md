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

- **Locking**: on a disconnect of a remote desktop, and with secondary windows open. With only the main window open it
  locks when the screen is locked, when the computer sleeps and when the session at the computer is disconnected.
- **Hiding from capture**: over remote desktop. It works for screenshots.
- **Windows**: a screen reader read aloud. The controls of the main pages and of the settings have names, but the rows of
  the item list do not (see below). High contrast works on the item list, Watchtower and the settings.
- **Mouse**: a physical mouse. With simulated input, dragging a row to a folder and the right-click menus of the tray icon
  and in Chromium work.
- **SSH**: signing in to a real server from an item.
- **QR codes**: one of a real service read from the screen. From a picture file it works, and so does a made-up
  code from the screen.
- **Browser extension**: the connection in Firefox, Chrome, Brave and Vivaldi. In Chromium it works, with filling on one
  real site and saving through a Windows notification; other real sites are not tried. Detecting the open page in Brave
  and Vivaldi.
- **Import**: fresh exports of the other password managers. One from Chrome works.

## Waiting for AwAUI

- **Notifications**: AwAUI 0.3.32 does not register the app's name, pass on clicks or remove a notification, so
  `NotificationName`, `NotificationClicks` and `NotificationHistory` do it. They can go once
  [issue 319](https://github.com/AwAUI/AwAUI/issues/319) is solved.
- **Palette on a monitor of another scale**: it opens in the right place, sharp and with the keyboard, but too large: at
  125% beside a main monitor at 100% it is 969x875 instead of 775x700 pixels.
  [Issue 320](https://github.com/AwAUI/AwAUI/issues/320).
- **Item list with a screen reader**: the rows have no name, and the focus stays on the list as a whole, so a screen
  reader is not told which row is current. The grid also never lets Tab out, which `DragArea` works around: the list is
  one stop for Tab, and the arrows move inside it. [Issue 321](https://github.com/AwAUI/AwAUI/issues/321).

## Known limits

- **Palette over a program that runs as administrator**: after Alt alone was pressed there, the palette opens without the
  keyboard. Windows does not let a program with fewer rights close that program's menu. Without Alt it works.

## Not planned

Left out on purpose: the SSH agent, the `tw` command, the secrets agent, typing into other programs, other languages than
English and Vietnamese, and what exists only on macOS (System AutoFill, Shortcuts, Credential Exchange, trackpad swipes, a
Safari extension).
