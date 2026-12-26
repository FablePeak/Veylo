@AGENTS.md

@.agents/awaui/rules.txt

# AwAUI documentation

Veylo's task in AwAUI's guide (<https://awaui.com/docs/build-with-ai>, step 2) is **"New enterprise desktop / DataGrid app"**. Its context is three files in `.agents/awaui`, as published except that `fluent.txt` leaves out the three pages `quickstart.txt` already has (`state`, `mvvm` and `awaui-syntax`). Remove them again after fetching a newer copy.

| File | Size | Load |
| --- | --- | --- |
| `rules.txt` | about 8K tokens | Every session, imported above |
| `quickstart.txt` | about 85K tokens | Before any UI work |
| `fluent.txt` | about 80K tokens | Before any UI work |

**UI work** means `.awaui` files, components, view models bound to a page, styles, or headless UI tests. Before it, read `quickstart.txt` and `fluent.txt` in full, in parts with `offset` and `limit`.

**Other work** (cryptography, API, storage, sync, import and export formats, the browser host) needs neither file.

For the tray, windows, notifications and the clipboard, add single pages of the `platforms` pack; for focus and popups, of the `visuals` pack. Fetch them as raw Markdown, not as a summary:

```powershell
curl.exe -fsSL https://awaui.com/docs/concepts/multi-window.md
```

Order of trust: the installed package 0.3.25, then `AGENTS.md`, then these files. For Veylo this overrides three things in them:

- Veylo uses the Fluent stack. Ignore the Shadcn blueprints and the Shadcn and Charts components.
- No `@using AwAUI.UI` in `.awaui` files, although the `_Imports.awaui` blueprint has it.
- Keep the versions and target framework in `Directory.Build.props`, not the 0.3.6 / `net10.0` of the blueprints.
