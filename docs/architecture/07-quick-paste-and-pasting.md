# 7. Quick Paste and pasting

![Services](diagrams/class-services.svg)

([source](diagrams/class-services.puml))

## From hotkey to paste

![Quick Paste sequence](diagrams/seq-quick-paste.svg)

([source](diagrams/seq-quick-paste.puml))

**Hotkey.** `HotkeyListener` registers the configured combination (`RegisterHotKey`) on a message-only window and raises `HotkeyPressed`. Registration fails when another app owns the combination; the app reports that at startup and in Settings > General. The tour and a restore register `"None"` to switch it off.

**Target.** Before Quick Paste shows, `WindowHelper.CaptureTargetContext()` remembers the foreground window: that is where the paste goes.

**A warm window.** `App` keeps one hidden `PasteWindow`, prewarmed at low priority after launch (UI, tree and the preview WebView), so the hotkey opens it instantly. Esc and the X **hide** it. A paste **closes** it (a hidden window could be reactivated and swallow the `Ctrl+V` into its own search box), and `App` builds a new warm one on `Closed`.

**Alt+Esc.** Windows uses Alt+Esc to switch windows, so it never reaches WinUI. While Quick Paste is open, a low-level keyboard hook (`WH_KEYBOARD_LL`) swallows it and cancels the multi-key entry instead.

## Input: PasteWindow and QuickPasteController

`QuickPasteController` is Quick Paste's input logic without the window (and unit-tested without it): the single-key and multi-key lists (`ShortcutRow`s, local first, then sync order), the highlighted row of each, the active tab, and the multi key typed while Alt is held. `PasteWindow` feeds it keys and focus changes, renders its state, and executes the `PasteRequest` it returns. Screen readers name the tree rows (`TreeViewNode.Content` is the `BaseItem`) and the list rows by `ToString()`, so `BaseItem` returns its title and `ShortcutRow` "title, shortcut key, source" (plus "languages English, German" for a template in several languages).

![Quick Paste input](diagrams/state-quick-paste-input.svg)

([source](diagrams/state-quick-paste-input.puml))

Rules worth knowing:

- Quick Paste opens in **shortcut mode** (the root grid has focus, not the search box), so a single key pastes at once.
- Holding **Alt** switches to the multi-key list; typed characters are accepted only while some effective multi key still starts with them (`IsMultiKeyPrefix`). Releasing Alt pastes the highlighted row when something was typed, otherwise the previous tab comes back.
- **Plain text** is a switch, not a typed character: Shift+- (`_`) in shortcut mode, with or without Alt, flips `QuickPasteController.PlainText` (`TogglePlainText`), and the bar shows the badge while it is on. Typing goes on after it, Backspace takes only typed characters, `Open` turns it off. Every paste from the window without a named mode follows it (single key, multi key, Enter, double-click, the tree, Paste and Paste Language in the right-click menu: `DefaultOrPlain`); Paste As keeps its mode.
- **Languages.** Each row carries `RowLanguages`: the languages it pastes (`TemplateLanguages.Offered`, the default first) and the one chosen. On the multi-key list (Alt held, or its tab shown in shortcut mode) Left/Right switch the highlighted row's language, wrapping at both ends (`StepLanguage`); the row's Language column shows it ("‹ German ›", empty for a template in one language) and Narrator hears the new one (a notification on the list). Moving the highlight, or a new list, puts the row back to its default. `PasteRequest.LanguageId` names the chosen tab and the paste takes `Template.ContentFor(id)`. A double-click on a row pastes its chosen language; a single key and the single-key list always paste the default. Left/Right aren't taken on the single-key list or in the tree (where they collapse and expand).
- **Preview.** It shows the highlighted row of the shown list, in the language that row would paste (`HighlightedRow`); while the search box or the tree has focus no row is highlighted and the preview shows the tree's selection. A template can come from a shared or imported file, so its HTML is untrusted: `EditorPages.PreviewScript` runs it through `HtmlSanitizer` (as the browser connector does), and the page's Content-Security-Policy runs only its own two scripts (a new nonce per page) and loads nothing, no images either. The preview never navigates away; a clicked link opens in the browser (`ExternalLinks.OpenWebLink`).
- **Right-click.** The tree and both shortcut lists share one menu: Paste, Paste As (the profiles as `PasteOptions` lists them), and Paste Language for a template in several languages (the default marked "(default)"), filled when the menu opens from the row it was opened on.
- The search box filters the tree and both lists with the same `TemplateSearch` as the main window; it isn't applied while a multi key is being typed.
- If the window loses focus mid-entry, the Alt release never arrives, so the entry and Alt state are reset (`CancelEntry(altReleased: true)`).
- The tour's own `PasteWindow` (`tour: true`) never pastes and ignores keys.

## PasteService: clipboard and Ctrl+V

`PasteService.HandlePaste(content, paste)`, where `paste` is the template's `PasteChoice` ([2](02-data-model-and-files.md)), or the profile of the mode picked in Paste As or the plain-text switch:

1. Snapshots the user's clipboard (all global-memory formats; GDI-backed formats are skipped).
2. Prepares the content: template variables (`VariableHelper`: `$[DATE]`, `$[TIME]`, `$[YEAR]`, `$[DATE(YYYY-MM-DD)]`, `$[TIME(HH:mm)]`, `$[DATETIME(...)]`), colours normalised to hex, leading empty lines removed.
3. Renders it with the choice's profile from `PasteService.Profiles` (`Render`; a profile that isn't installed pastes its fallback, else Auto), builds the clipboard formats from the `PasteOutput` (`BuildFormats`, below) and writes them with Win32 (eager, a correctly built `CF_HTML` header), marked **transient** so they stay out of Win+V history, the cloud clipboard and clipboard managers.
4. Brings the target window back (`ForceWindowToFront`), waits until Alt/Ctrl/Shift/Win are physically released (a multi key fires on the Alt release), waits until the target really is in front, and sends `Ctrl+V` with `SendInput` in one call.
5. Restores the snapshot in the background after a delay, so the target has read the pasted content first; an empty snapshot leaves the paste on the clipboard.

| Paste mode | Profile | Clipboard formats |
| --- | --- | --- |
| Auto | `marflow.auto` | `HTML Format` (panels as styled boxes) + `Rich Text Format` + Unicode text (plain, or Markdown when Settings ▸ General says so) |
| HTML | `marflow.html` | `HTML Format` (panels as styled boxes) + Unicode text |
| HTML/Atlassian | `marflow.html-atlassian` | `HTML Format` with `data-panel-type` panels Jira turns back into native panels, no RTF + Unicode text |
| RTF | `marflow.rtf` | `Rich Text Format` + Unicode text |
| Markdown | `marflow.markdown` | Unicode text with Markdown source |
| Plaintext | `marflow.plaintext` | Unicode text |

Any other profile fills its own slot, with Unicode text from `marflow.plaintext` next to HTML or RTF. A composite fills each slot it names from its part (`ProfileSet.Render`); a part that isn't installed, or fills another slot, gives way to the part's fallback, else to what Auto puts in that slot (`ProfileSet.MissingParts` names such parts). Its text is always filled, from `marflow.plaintext` when it has no text part; a slot it doesn't name stays empty, and the connector gets its HTML, else its text. `PasteService.Profiles` is the bundled set until `App.LoadProfiles` has loaded the installed ones at start, through `ProfileLibrary` (both stores, the importer, what didn't load), which stays as `PasteService.Library`. `PasteService.ReloadProfilesAsync` reads both stores again off the UI thread after a change in Settings and raises `ProfilesChanged`, on which `MainViewModel` has every tree node work its badge out again. Names come from `PasteOptions.Name`: a custom profile named like one that isn't custom (the Plaintext and Auto labels included, ignoring case and spaces) gets " (custom)", worked out on every call and never stored; the browser connector uses the same set. When a paste or copy uses a profile that isn't installed, or a composite with missing parts, `PasteService.ProfileMissing` is told the first time in a session for that profile (`MissingProfileNotices`), and `App` shows it as a tray notification. Auto's text comes from `PasteService.AutoText`, which `App` points at `AppSettings.AutoTextFormat`, so a change in Settings counts from the next paste or copy; the connector sends Auto's HTML only, so the setting doesn't touch it.

Conversions, in the engine library (`src/TextTemplateManager.Engine`, no WinUI): `PanelHtml` (callout panels per target), `HtmlToRtfHelper` (paragraphs, headings, lists, emphasis, code blocks; non-cp1252 characters as `\uN?`), `HtmlToMarkdown` (headings, emphasis, code, links, nested lists, GitHub tables, panels as labelled blockquotes), `HtmlUtils` (plain text, colours). The core profiles run them through `BuiltinConverters`; `marflow.html-atlassian` runs on the html engine instead of `PanelHtml`.

`PasteService.CopyToClipboardAsync` (tree "Copy" / "Copy As", Ctrl+C) puts the same formats on the clipboard without pasting; these copy the first tab (the default language). A template with more than one language that is pasted (`TemplateLanguages.Offered`) also gets "Copy Language" in its menu: one entry per such language, the first marked "(default)", each copying that tab's text in the default paste mode. The browser connector renders through `ConnectorProfiles` ([8](08-browser-connector.md)).

---

[← 6. Main window](06-main-window.md) · [Contents](README.md) · [8. Browser connector →](08-browser-connector.md)
