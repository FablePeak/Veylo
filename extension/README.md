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
write the archives.

## Try it

1. Build, then load `.output/chrome-mv3` in `chrome://extensions` (Developer mode, "Load unpacked"), or
   `.output/firefox-mv3/manifest.json` in `about:debugging` (This Firefox, "Load Temporary Add-on").
2. In Veylo, open Settings, turn on "Allow the browser extension" and press Connect next to the browser.

## Localization

The strings are in `locales/` (`en` is the source of truth, `vi` has the same keys). The extension follows the
browser's language; there is no setting of its own. Call `t('overlay.noLogins')` from `lib/i18n.ts`.

## Errors

When the app cannot be reached, the native host answers with a stable `code` (`app_not_running`,
`connection_disabled`) and an English sentence. The extension shows its own translation of the code, see
`lib/bridge-status.ts`. Other failures show the app's text, which is in the app's language.

## The keys

`wxt.config.ts` holds the public key that fixes the Chrome extension ID, and the Firefox add-on ID. The same values
are in `src/Veylo.Bridge/NativeHost.cs`; a test checks that they agree. The private key is kept outside the
repository and is only needed to publish.
