# Publish the extension in the stores

What the Chrome Web Store and Microsoft Edge Add-ons ask for, ready to paste. The extension is in [Microsoft Edge Add-ons](https://microsoftedge.microsoft.com/addons/detail/veylo/bcmebdfjjbajbojegojenboookcmjmjd) since 2026-12-29, and not yet in the Chrome Web Store. The listing texts are in [listing.en.md](listing.en.md) and [listing.vi.md](listing.vi.md), the pictures in [images](images).

## Order

1. Build the package in `extension/`. It is the release build without the `key` in its manifest, because a store gives the extension an ID of its own:

   ```powershell
   $env:VEYLO_VERSION = '0.5.2'; pnpm zip:store
   ```

   It writes `.output/veylo-extension-0.5.2-store.zip`, for both stores.
2. Upload it to both stores as a **draft**, without submitting it. Each store then shows the extension's ID, 32 letters from a to p. In Edge it is the CRX ID under Extension overview.
3. Add the ID to `StoreExtensionIds` in `src/Veylo.Bridge/NativeHost.cs`, and release Veylo. The one of Edge is there; the one of Chrome is not yet. Without this, the browser refuses to let the store's extension reach the app. A browser that is already connected gets the new IDs when the new version of Veylo starts.
4. Try the published version of Veylo with `--demo` as the notes for the reviewer say.
5. Upload the package of the same version, fill in the forms and submit.
6. Once a store has published it, give the browser its page in `Browsers` in the same file: Settings then shows a button to the store instead of the steps by hand. Change [INSTALL.md](../INSTALL.md) and [the extension's README](../../extension/README.md) too.

Every later upload needs a higher version.

## Update the extension in a store

1. Release Veylo first when the extension uses something new of the app. An older app keeps working with it, without the new part.
2. Build the package of that version from its tag, as in step 1 above.
3. Upload it to the extension that is in the store. In Edge's Partner Center that is under Packages. The listing and the privacy form stay as they are, unless permissions, data use or the listing texts changed.
4. Publish it with the notes for the reviewer below. Edge does not keep the notes of the last time, and wants to know what changed.

## Links

| Field | Value |
| --- | --- |
| Website | `https://github.com/FablePeak/Veylo` |
| Support | `https://github.com/FablePeak/Veylo/issues` |
| Privacy policy | `https://github.com/FablePeak/Veylo/blob/main/docs/PRIVACY.md` |

Category: Tools (Chrome), Productivity (Edge).

## Pictures

| File | Size | For |
| --- | --- | --- |
| `1-suggestions.png` to `4-generator.png` | 1280 × 800 | Screenshots, both stores |
| `logo-300.png` | 300 × 300 | Edge: store logo |
| `tile-440x280.png` | 440 × 280 | Both: small promotional tile |
| `tile-1400x560.png` | 1400 × 560 | Both: large promotional tile, optional |

The icon of 128 × 128 for Chrome is `extension/public/icon-128.png`. The screenshots show the real extension on made-up pages, with made-up logins.

## Privacy form

**Single purpose**

> Fills, saves and generates logins on websites, using the vault of the Veylo desktop app on the same computer.

**Permissions**

| Permission | Justification |
| --- | --- |
| `nativeMessaging` | Connects to the Veylo desktop app, which holds the vault and approves each request. The extension holds no vault of its own and cannot work without the app. |
| `contextMenus` | Adds a right-click menu to fill a login or copy its username, password or one-time code for the current site. |
| `storage` | Keeps short-lived session state in memory: which tab has a login waiting to be saved, and which "Sign in with" button was used in the last 10 minutes. Passwords are never stored. |
| Host access, `http://*/*` and `https://*/*` | Login forms can be on any site. The content script finds their fields, shows the logins for that site and fills the one the user picks. |

**Remote code:** No. All code is in the package.

**Data use.** Tick these. The extension passes them to the app on the same computer only, but both stores ask about data that is handled, so say so:

| Tick | Because |
| --- | --- |
| Personally identifiable information | Usernames are often email addresses, and with several accounts the save card names the account by its email |
| Authentication information | Usernames, passwords and one-time codes |
| Web history | The address of the current page goes to the app, to find its logins |

Leave the others empty. The three statements at the end are true and can be ticked: data is not sold or passed on, not used for anything unrelated, and not used for creditworthiness or lending.

## Notes for the reviewer

Chrome: "Test instructions". Edge: "Notes for certification". Replace the version with the released one. An update begins with what changed; leave that paragraph out for a first upload.

> Update from 0.3.0 to 0.5.2. When a changed password could belong to several saved logins of the site, the card that asks to save it now lists them, by name and username, and the user chooses which one to update or saves a new login. After a failed attempt the card keeps the account and folder that were chosen. Permissions, host access and the categories of data are unchanged.
>
> The extension needs the free, open-source Veylo app for Windows 10 or 11 (64-bit). No account is needed: the app has a demo mode with made-up logins.
>
> 1. Download Veylo-0.5.2-win-x64.exe from https://github.com/FablePeak/Veylo/releases and start it with the argument --demo. The file is not signed, so SmartScreen may warn: choose "More info", "Run anyway".
> 2. In Veylo, open Settings, Browser. Turn on "Allow the browser extension" and press Connect next to your browser.
> 3. Open https://example.com. The state in Veylo changes to "Connected".
> 4. Right-click the page: Veylo, "Copy username". Choose a login and allow it in the Veylo window. The username is on the clipboard. For 10 minutes Veylo then asks again only before a password is replaced.
> 5. To see filling, open any page with a login form and click the Veylo icon beside a field. Search for a login, pick it and allow it in the Veylo window.
> 6. To see saving, submit a made-up username and password in a login form. A card on the page asks to save the login. Click "Folder: No folder", allow the folder names in the Veylo window, choose a folder and press Save. The login is then in that folder in Veylo.
> 7. To see the choice between several logins, add two logins in Veylo (New item, Login) with the same username, different passwords and the address of a page with a login form. Submit that username with a third password there. The card asks which login to update. Choose one, press Update and allow it in the Veylo window.
>
> The extension makes no network requests. It talks only to the app, through native messaging (host io.github.fablepeak.veylo). Source code: https://github.com/FablePeak/Veylo/tree/main/extension
