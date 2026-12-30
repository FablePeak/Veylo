# Veylo browser extension

WXT and Solid content and background scripts for Chrome, Edge, other Chromium browsers and Firefox. The Veylo app
decides what matches, what needs an approval and what is saved; this package is the page UI and relays the messages.

It is adapted from the extension of [Triwarden](https://github.com/sinhong2011/triwarden) (GPL-3.0), without its
Safari build.

## Build

```powershell
pnpm install
```

```powershell
pnpm test
```

```powershell
pnpm compile
```

`pnpm build` and `pnpm build:firefox` write an unpacked extension to `.output`; `pnpm zip` and `pnpm zip:firefox`
write the archives. `VEYLO_VERSION` sets the version, as the GitHub workflow does.

`pnpm zip:store` writes the package for the Chrome Web Store and Microsoft Edge Add-ons: the same build without the
public key, which a store replaces with its own. [docs/store](../docs/store/README.md) says how to publish it.

## Install it

In Edge, install it from [Microsoft Edge Add-ons](https://microsoftedge.microsoft.com/addons/detail/veylo/bcmebdfjjbajbojegojenboookcmjmjd)
and go on with step 2. For another browser, or for your own build:

1. Take the zip for your browser from a release, or build it.
   - **Chrome, Edge and other Chromium browsers:** unpack the zip into a folder that stays where it is. Open
     `chrome://extensions` (`edge://extensions` in Edge), turn on Developer mode, choose "Load unpacked" and pick that folder (`.output/chrome-mv3`
     for your own build). To update, replace the folder's content and press Reload there.
   - **Firefox 140 or later:** open `about:debugging`, This Firefox, "Load Temporary Add-on" and pick the zip
     (`.output/firefox-mv3/manifest.json` for your own build). Firefox forgets it when it closes, because the add-on is
     not signed by Mozilla.
2. In Veylo, open Settings, turn on "Allow the browser extension" and press Connect next to the browser. It
   shows the same steps and says "Connected" only after the extension has reached Veylo.

## Suggestions

A login field that takes focus asks the app silently for the logins of the site: no window opens, and nothing shows
while the vault is locked. The app's answer says whether its setting "Show suggestions when a login field is focused"
allows the menu. It opens once per focus, above the field when there is room, because the browser's own suggestions are
drawn below it.

A sign-in may ask for the username first and for the password on its next step, as Microsoft and Google do. The username
field then counts when the page marks it `autocomplete="username"`, and an email field when its form or the page's
address says that it signs in. Only the username is filled there; the password and the one-time code wait for the step
that asks for the password.

## Saving a login

After a login is submitted, a card on the page asks whether to save it. For a new login it offers the folders of the
account, once their names are allowed in the app, and with several accounts the account as well. An update stays where
the login is. When several logins of the site could be the one to update, the card lists them (`loginChoices`) and waits
for a choice, or for "Save as new". What could not be saved keeps its account and folder for the next try. The card
tells the app when it is on the screen; the app shows its own notification only for a login that no card has asked about
after three seconds.

The app is updated separately from the extension. Its answer says what it can do (`canChooseFolder`,
`canReportShown`), and with an older app the card leaves these things out.

## Localization

The strings are in `locales/` (`en` is the source of truth, `vi` has the same keys). The extension follows the
browser's language; there is no setting of its own. Call `t('overlay.noLogins')` from `lib/i18n.ts`.

## Errors

When the app cannot be reached, the native host answers with a stable `code` (`app_not_running`,
`connection_disabled`) and an English sentence. The extension shows its own translation of the code, see
`lib/bridge-status.ts`. It does the same for the browser's own message when Connect has not been pressed in Veylo. Other failures show the app's text, which is in the app's language.

## The keys

`wxt.config.ts` holds the public key that fixes the Chrome extension ID, and the Firefox add-on ID. The same values
are in `src/Veylo.Bridge/NativeHost.cs`; a test checks that they agree. The private key is kept outside the
repository and is only needed to publish.
