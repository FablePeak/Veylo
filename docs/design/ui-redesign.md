# Veylo interface redesign

The look and the behaviour every screen of Veylo has to have, and the list used to check that none was left out.
Direction: the "switchboard" of [taste-skill](https://github.com/Leonxlnx/taste-skill): one steady scope at the left,
one index in the middle, one record at the right. Quiet neutral surfaces, one accent, few lines, fast answers.

This changes looks and layout only. What the app does, stores and sends stays as it is.

## 1. What is wrong today

- Every button has the same bold label and the same border, so nothing leads. The item pane starts with seven or eight
  equal buttons over three rows, before any data.
- The sidebar mixes filters, tools, types and folders in one list without icons. The selected row is an outlined box.
- The grid has a frame, row lines, stripes and a heavy focus box at once, and scrolls sideways at the default size.
- Menu entries are centred, so a list of eight types has a ragged edge on both sides.
- In Settings the tabs look like buttons, wrap to a second line, and share the accent with "Done". A help text is as far
  from its own option as from the next one.
- Titles touch the controls above and below them. Most pages have no surface: content lies straight on the ground.
- In the dark theme the scroll bar track of the grid is white.
- The toast covers the footer of an open editor.

## 2. Foundations

Put tokens, shared classes and control overrides in one component, `Views/SharedStyles.awaui`, with a `<style global>`
block and no visible content. Show it first in `RootPage`, `PaletteView` and `TrayPanelView`: the palette and the tray
panel are windows of their own, and a style block counts only once its component is shown. Styles of one view stay in
that view. Remove what the shared file replaces; do not keep two versions of a rule.

### Colour

Override Fluent's own tokens, so that every control follows. Names on the right are Veylo's own.

| Role | Token | Light | Dark |
| --- | --- | --- | --- |
| Ground: window, sidebar, toolbar | `--aw-bg` | `#F1F4F4` | `#131819` |
| Panel: list, record, settings page | `--aw-surface` | `#FFFFFF` | `#1B2123` |
| Raised: menu, dialog, toast, tooltip | `--v-raised` | `#FFFFFF` | `#252D2F` |
| Text | `--aw-text` | `#182022` | `#E6EBEB` |
| Secondary text | `--aw-text-muted` | `#566265` | `#9FABAD` |
| Hairline | `--aw-border` | `#DEE4E5` | `#2E3739` |
| Edge of an input | `--aw-input-edge`, `--aw-control-edge` | `#7F8C8F` | `#728083` |
| Accent | `--aw-accent` | `#0E6672` | `#62C3CF` |
| Accent, hover / pressed | `--aw-accent-hover`, `-pressed` | `#0B5661` / `#08464F` | `#83D2DB` / `#4BADB9` |
| Text on accent | `--aw-accent-text` | `#FFFFFF` | `#05262B` |
| Selected row | `--v-selected` | `#D9EBED` | `#1D3F45` |
| Hover on a quiet control or row | `--v-hover` | `rgba(24, 32, 34, 0.06)` | `rgba(230, 235, 235, 0.07)` |
| Pressed quiet control | `--v-pressed` | `rgba(24, 32, 34, 0.11)` | `rgba(230, 235, 235, 0.12)` |
| Danger / success / warning | `--aw-danger`, `-success`, `-warning` | `#B3261E` / `#3F7418` / `#8A5300` | `#FF8A80` / `#94CC6E` / `#F0B35A` |

- The accent is a deep petrol, and the greys lean slightly to it. It is not the blue of the present logo: the logo will
  follow later. Each colour stands in one place, so that a later change is one edit. The success green is kept yellowish,
  so that it is not taken for the accent.
- All text pairs were computed at 4.8:1 or better, input edges at 3:1 or better. Keep them there.
- The accent is only for: the one primary action, the selected tab or row marker, focus, links, a checked box, progress.
- Red is only for an error, a warning about loss, and the final button of an action that deletes.
- High contrast stays with the system: set none of these in `forced-colors: active` or `data-theme="high-contrast"`.
- The dark theme must be right with both ways of choosing it, the system preference and `data-theme="dark"`.

### Type

System font for Fluent and full Vietnamese: `"Segoe UI Variable Text", "Segoe UI", sans-serif`. Codes, passwords, keys
and fingerprints: `"Cascadia Mono", Consolas, monospace`.

| Role | Size / line | Weight |
| --- | --- | --- |
| Page title (Settings, Generator, sign-in) | 20 / 28 | 600 |
| Name of the record, title of a dialog | 18 / 24 | 600 |
| Section heading | 14 / 20 | 600 |
| Body, controls, rows | 14 / 20 | 400 |
| Button label | 14 / 20 | 400; primary 600 |
| Field label, help, status, meta | 12 / 16 | 400, muted |
| One-time code / generated value | 24 / 22 | 500, mono |

Sentence case everywhere. No text under 12 px, no uppercase, no letter spacing.

### Space, shape, depth

- Steps: 4, 8, 12, 16, 24, 32. Label to its field 4, between fields 12, between groups 24, padding of a panel 16.
- Radius: 4 controls and rows, 8 panels, menus, dialogs, toast.
- A panel is told from the ground by its colour and one hairline. A shadow only on what floats: menu
  `0 4px 16px rgba(0,0,0,.14)`, dialog `0 12px 40px rgba(0,0,0,.22)`.
- No panel in a panel, no line where space is enough, no badges, gradients, glow or tinted cards.

### Icons

One component, `Views/AppIcon.awaui`: an inline `svg` with Lucide paths, chosen by an enum, 16 px, stroke 1.75 of 24,
`currentColor`, hidden from accessibility (the control has the name). Paths are constants in one C# file. Lucide is ISC
licensed: add it to `THIRD_PARTY_NOTICES.md`. Replace the glyphs used as icons today (`✕ ⋯ ★ ☆ ✓`).
An icon-only button always has an `AriaLabel` and a tooltip with the same words, plus its shortcut if it has one.

## 3. Controls

| Control | Rule |
| --- | --- |
| Primary button | Filled accent. Exactly one per view, and one in an open dialog. |
| Secondary button | Panel-coloured with a hairline, regular weight. |
| Quiet button (`.quiet`) | No border or fill until hover. For toolbars, rows, cancel, links to other pages. |
| Icon button (`.icon-button`) | Quiet, 28 × 28, icon 16. In a row of a list at least 26 × 26. |
| Danger | Quiet red text in a page; filled red as the last step of a dialog that deletes. |
| Segments (generator modes, Text / File, account pages, tray tabs) | One group on a `--v-hover` track; the chosen one is a panel-coloured tab with accent text. Never filled accent. |
| Text box, number box, combo box, date box, text area | All 32 high (area from 72), panel colour, 1 px `--aw-input-edge` on all sides, radius 4, padding 10. In a dialog the same. No thicker bottom line. |
| Input states | Hover: edge as text colour. Focus: accent edge plus one 1 px outer ring. Error: red edge and a red sentence under it. Disabled: ground colour, muted text, still readable. Read-only: no edge. |
| Password, PIN and secret boxes | Mono when revealed, reveal as an icon button inside the right end where the box already offers it. |
| Search boxes | Search icon in the left end, clear button in the right end when there is text. |
| Number box | Left-aligned digits, width for its value (96), range as help under it. |
| Check box | Text beside it, help directly under the text (gap 2) and indented to it, 12 to the next option. |
| Combo box list, menu | Raised, radius 8, padding 4, entries 30 high, **left-aligned**, hover `--v-hover`, chosen one with a check icon in a fixed 20 px column at the left. Long lists scroll inside. |
| Tooltip | Raised, 12 px, after 400 ms. |
| Info bar | Tinted 8 % with an icon and text, no thick side line. |
| Pointer | A hand over everything a click acts on, its icon and text included. Text boxes keep the text cursor. What is disabled shows the arrow. |
| Focus | One 2 px accent ring, offset 1, only for keyboard focus. |
| Scroll bar | Thin, transparent track, thumb `rgba(128,128,128,.5)`, in both themes, the grid too. |

## 4. Smoothness

- Feedback within one frame: hover and pressed states on every control. A click changes something at once; work over
  about 300 ms shows a ring in the control that started it, without moving its neighbours.
- Motion: hover colours 100 ms; menu, combo list and tooltip fade with a 4 px slide in 120 ms; dialog and its shade
  160 ms; toast 160 ms. `ease-out`, only `opacity` and `transform`, and only on entering. None on switching items,
  pages or sidebar entries, on grid rows, or on layout sizes. All off with reduced motion.
- Nothing jumps: space for scroll bars, counts, the seconds of a code and the busy ring is reserved; digits are mono;
  a ticking code changes only its text and ring.
- Lists stay virtual. No per-row `style`, `opacity`, `transform` or `id`, no broad ancestor `:hover`. Actions of a row
  are always there, quiet, not made on hover.
- Choosing another item puts the record at its top. Coming back to a list keeps its scroll place and selection.
- Focus goes into an opened dialog and back to the control that opened it. Escape closes the top layer only.
- At the smallest window size nothing overlaps or is cut without an ellipsis. Vietnamese labels are longer: check both.

## 5. Main window

`toolbar 48 | sidebar 224 | list, flexible | record 360 | status 28`

**Small windows.** The window is at least 880 × 560. Below a width of 1100 the sidebar is 200 and the record 300. The list
never scrolls sideways: under 570 wide it leaves out Folder, under 450 also Website. Name, User name and Changed always
stay. The limits are the width of the list, not of the window, and a column left out no longer sorts the list.

- **Toolbar.** Left: search (from the sidebar's right edge, 360 wide), Filters (quiet, funnel icon, count). Right: pending
  logins (secondary with count), Sync, Search and commands (icon and `Ctrl+K`), Lock, Add account, Settings as icon
  buttons. **New item** is the page's primary button, with a plus, at the top of the sidebar column in the same line, so it
  stays in place on every page. In the Sends page "New Send" is the primary one and New item is secondary.
- **Sidebar.** On the ground, no frame. Rows 30 high, icon 16, text, count at the right in muted digits. Selected: filled
  `--v-selected`, text in text colour at 600, icon in accent. 12 px of space before the tools (Sends, Generator, Watchtower),
  the types, Folders, Collections and Archive. Children are indented 16 per level; a row without children has no empty
  arrow column. "New folder" is a quiet button with an icon under the tree; rename and delete are icon buttons beside it
  while a folder is chosen; "Leave organization" is a quiet button.
- **Grid.** One panel, no stripes, hairlines between rows, rows 34, header 32 in muted 12 px. No sideways scrolling at any size (see Small windows).
  Every cell ends in an ellipsis. The name cell has a 16 px site icon, or the icon of the item's type. Selected:
  `--v-selected`; the current cell has no box of its own except for keyboard focus. Name in text colour, the other columns
  muted. An empty list says why and offers the next step (clear filters, or new item).
- **Record.** One panel. Header: type or site icon 32, name (two lines at most, then an ellipsis; a tooltip has all of a long one), type and folder under it in muted text.
  Actions in one row: `Edit` (secondary, with text), then icon buttons Favorite (filled star when on), Move to folder,
  Share by link, and More. More holds Clone, Archive or Unarchive, Move to organization or Collections, Move to Trash.
  In the trash: Restore (secondary) and Delete forever (danger).
  Then the one-time code, large, with its ring and Copy; then fields as rows: label over value, icon buttons at the right in
  a fixed order (Reveal, Large type, Open, Copy), Copy always last and in the same column. A hairline between rows. Notes,
  attachments, finding, history, dates follow as groups with 24 between; dates as one quiet block at the end.
  Nothing chosen: a muted icon and one sentence in the middle of the panel.
- **Status.** 12 px muted. Toast: raised, above the status line, centred, above dialogs' footers but never over their buttons.

## 6. Checklist of every screen

A row is done when it follows sections 2 to 4 and its own note, in light and dark, in English and Vietnamese.

### Before the vault

| # | Screen | View | Note |
| --- | --- | --- | --- |
| 1 | Sign in, with server choice, self-hosted address, another device, passkey or SSO if offered | `SignInView` | One 400 wide panel in the middle: mark (a V in `--aw-accent-text` on `--aw-accent`, one component `Views/AppMark.awaui`, so that a new logo replaces it in one place), title, fields. Primary button over the full width, other ways to sign in as secondary, "Forgot password?" as a link at the label. Settings as an icon button in the window's top right corner. |
| 2 | Two-step code and choice of method | `SignInView` | Code box in mono 20. Back is quiet. |
| 3 | New device check | `SignInView` | As 2. |
| 4 | SSO master password | `SignInView` | As 1. |
| 5 | Waiting for another device, fingerprint phrase | `SignInView` | Phrase in mono, ring, cancel. |
| 6 | Unlock with master password, PIN or Windows Hello | `UnlockView` | As 1. Unlock primary over the full width; the other way secondary; Log out and Add account quiet in one line at the foot. |

### Vault

| # | Screen | View | Note |
| --- | --- | --- | --- |
| 7 | Toolbar, sidebar, status line | `VaultView`, `DropRow` | Section 5. A drop target shows an accent outline while items are held over it. |
| 8 | Search suggestions, filter chips | `VaultView` | Suggestions look and behave as a menu. Chips: 24 high, `--v-hover`, cross icon; clear all is quiet. |
| 9 | Item list with and without site icons, empty, no match | `VaultView`, `NameCell`, `SiteIcon`, `VaultColumns` | Section 5. |
| 10 | Record of each type, trash, archive, offline, protected | `DetailView` | Section 5. |
| 11 | Several items selected | `SelectionView` | Same panel: count as the title, actions as a list of quiet buttons with icons; trash last. |
| 12 | One-time codes | `CodesView`, `CodeRow` | Rows 52: favourite, name over user, code 20 mono, ring with seconds, Copy, Open. Columns line up; the code sits at the right beside its actions, not in the middle of nowhere. |
| 13 | Sends: list, empty, filters | `SendsView` | List panel 360 beside a record panel, rows as in the grid with name over date and a selected fill, never a filled accent button. |
| 14 | Send record | `SendDetail` | Same field rows as 10. Copy link is its primary button. |
| 15 | Generator: password, passphrase, user name, PIN, SSH key, history | `GeneratorView` | Two panels: value and options; history. Value 22 mono in its own row with regenerate as an icon button and Copy primary; strength bar 4 high in success, warning or danger with its words. Options in a two-column form. |
| 16 | Watchtower: score, checks, empty, busy, failed | `WatchtowerView` | Header panel: number inside the ring (64), sentence, one primary button. Groups with a heading and one line of advice. |
| 17 | Watchtower rows, reused groups, cleaning up | `WatchtowerRowView` | First action secondary, the others icon buttons; a row being cleaned up keeps its height. |
| 18 | Error and warning bars, notice, toast with undo | `VaultView`, `RootPage` | Info bar rule. The notice does not cover the status line for good. |

### Dialogs over the vault

A dialog: raised, 440 wide, padding 24, title 18, text, fields, footer with the buttons at the right, cancel quiet, primary last.
Forms are 600 wide with a fixed header and footer; only the body scrolls, with a hairline above the footer while it can.

| # | Screen | View | Note |
| --- | --- | --- | --- |
| 19 | New, edit and clone an item, each type | `EditorView` | Groups with headings: item, sign-in, websites, custom fields, notes, files, options. Short pairs side by side (month and year, city and postcode). Remove as an icon button. |
| 20 | Generator inside the editor | `GeneratorView` | One group with a hairline above and below, no box in the box; "Use password" is secondary there, Save stays the primary. |
| 21 | Unsaved changes, save conflict, failed save | `EditorView` | The reason stands in the footer beside the buttons. Typed data stays. |
| 22 | New and edit Send, text and file | `SendEditorView` | As 19. Time boxes beside the date. |
| 23 | Import: choose, preview, password, busy, result | `ImportView` | Drop area with a dashed hairline and icon; counts as rows. |
| 24 | Export: formats, passwords, warning | `ExportView` | Warning as an info bar above the button. |
| 25 | Confirm | `DialogView` | Says what will happen; danger button when it deletes. |
| 26 | Master password again | `DialogView` | |
| 27 | New folder, rename folder | `DialogView` | |
| 28 | Move to organization, collections | `DialogView` | List of check boxes scrolls inside. |
| 29 | Large type | `DialogView`, `LargeTypeView` | Characters in even cells, digits and symbols told apart by colour **and** position number. |
| 30 | Send created, Send download | `DialogView` | Link and passphrase as field rows. |

### Settings

Navigation at the left (200: same rows as the sidebar, keeps `Id`s `tab-…`), page at the right in one 640 wide panel, title on
top. "Done" becomes a quiet button with a back arrow above the navigation, same `Id`. Setting rows: label and help at the left,
control at the right, where it is a combo box; check boxes as in section 3.

| # | Screen | View | Note |
| --- | --- | --- | --- |
| 31 | General, with import and export | `SettingsView` | |
| 32 | Accounts, PIN and Windows Hello | `SettingsView` | One group per account, divided by a hairline. |
| 33 | Security | `SettingsView` | |
| 34 | System-wide shortcuts, recording, taken | `SettingsView` | Shortcut as a secondary button in mono 12, clear as an icon button. |
| 35 | Server, certificates, extra headers | `ServerSettingsView`, `HeadersEditor` | A question about removing stands in the row it is about. |
| 36 | Browser extension | `BrowserSettingsView` | Rows: name over state, one button that fits the state. |
| 37 | About | `AboutView` | The same mark, name, version, then plain lines. |
| 38 | Help, with search | `HelpView` | Reading width 640, line height 22. |
| 39 | Keyboard shortcuts, with search | `KeyboardShortcutsView` | Keys in small key caps: hairline, radius 4, mono 12. |

### Account pages

| # | Screen | View | Note |
| --- | --- | --- | --- |
| 40 | Account frame, locked, busy | `AccountView` | Same frame as Settings; its pages are segments. |
| 41 | Security, two-step, keys, devices | `AccountSecurityView` | Setting rows. "Sign out everywhere" is danger. |
| 42 | Emergency access | `EmergencyView` | People as rows with one main action and a More menu if there are three or more. |
| 43 | Sites that share sign-ins | `DomainsView` | |
| 44 | Event log, filters, more | `EventLogView` | Rows with time in a fixed column. |
| 45 | All 13 dialogs: confirm, turn off, recovery code, authenticator, email code, change password, key settings, sign out everywhere, add contact, confirm contact, accept invite, take over, their vault | `AccountDialogView`, `TheirVaultList` | Dialog rule. Phrases and codes in mono on `--v-hover`. |

### Questions from outside and own windows

| # | Screen | View | Note |
| --- | --- | --- | --- |
| 46 | Browser or program asks | `BrowserApprovalView` | Who asks and for what site as the two strongest lines. First focus stays on Deny. |
| 47 | Sign-in on another device | `SignInPromptView` | Phrase on `--v-hover`, warning under it, Deny and Approve equal in weight. |
| 48 | Logins to save | `PendingSavesView` | Rows; Close quiet. |
| 49 | Palette: results, item actions, commands, generated value, large type, nothing found | `PaletteView` | Search 44 high without a box, hairline under it. Rows 36 with icon; selected `--v-selected`. Key hints as key caps in the foot. |
| 50 | Tray panel: favourites, codes, recent, generator | `TrayPanelView` | Search button looks like a search box. Rows with icon buttons for user name, password, code. |

### Popups

| # | Popup | Where |
| --- | --- | --- |
| 51 | Filters; New item | toolbar |
| 52 | Move to folder; More | record, several items |
| 53 | Leave organization | sidebar |
| 54 | Scan QR code | editor |
| 55 | Every combo box list and both date pickers | forms, Settings |
| 56 | Tooltips of all icon buttons | everywhere |

## 7. What must not change

- Every `Id`, every `AriaLabel`, roles, keyboard ways and focus order. New controls get a name too.
- Every function keeps a visible control. A menu counts, a shortcut alone does not.
- Secrets stay masked until revealed, and protected items still ask first.
- Wording stays, except where a control needs a new name. New words go to both languages.
- `ReduceMotion` and `ReduceTransparency` keep working.
- `AGENTS.md`, `README.md`, `docs/plans` and the extension are not part of this work.
