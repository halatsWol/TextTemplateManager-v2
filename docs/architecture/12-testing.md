# 12. Testing

## The test projects

`tests/TextTemplateManager.Engine.Tests` (xUnit) tests the engine library alone: plain .NET, no WinUI and no app assembly, so it also runs on Linux. `tests/TextTemplateManager.Tests` (xUnit) references the app assembly, and through it the engine library. Run both with:

```bash
pwsh -File tests/run-tests.ps1
```

`run-tests.ps1` runs the engine's tests first, then the app's (`-Filter` applies to both). For the app's it builds the app **unpackaged and self-contained** (`-p:WindowsPackageType=None -p:WindowsAppSDKSelfContained=true`). This isn't optional: the app assembly's module initializer boots the Windows App Runtime as soon as one of its types loads, and built the default way it fails with `REGDB_E_CLASSNOTREG` inside a test host, so every test would fail.

`TestEnvironment` sets `TTM_DATA_DIR` from a module initializer before any test runs, as a safety net, and gives each test its own scratch folder (`NewScratchDir()`); tests create their own `StorageService` / `DataNode` over it, so they run in parallel without sharing files, locks or write signals. It also points `Loc` at `ttm2.pri` next to the tests: the test host isn't `ttm2.exe`, so `ResourceLoader` finds no default file there.

## What is covered

| Area | Tests |
| --- | --- |
| File formats | `FileFormatTests` (data, settings and sync files byte-for-byte against fixtures, a file from a newer version), `PasteFieldsTests` (the mode read by its number, profiles stored only when the mode doesn't say them, a mode changed by an older version wins and the file is written back unchanged, the defaults for new templates, and every copy, import, restore, sync and merge path carrying the three fields as one), `UnknownFieldsTests` (a newer version's fields through sync, import, export, restore and copies), `StorageServiceTests` (atomic writes, unchanged skips, unreadable files set aside, write signals) |
| Store | `DataNodeTests` (add, delete, move, import, export, save suppression, shortcut clash resolution), `TreeWalkTests`, `ItemTitlesTests` |
| Sync | `SyncEngineTests` (merge rules, identity reuse, order) |
| Shortcuts and search | `ShortcutValidatorTests`, `TemplateShortcutTests`, `ShortcutRowTests`, `ConflictReportTests`, `TemplateSearchTests` |
| Backups and restore | `BackupServiceTests`, `BackupSchedulerTests` (with an injected clock), `RestoreServiceTests` (parts, 1.x settings, sync file placements, rollback, recovery) |
| Editing | `ItemDraftTests`, `MultiSelectionTests`, `TemplateTabsTests` (language tabs: add, move, rename, delete, a translation added as a tab, the rules for the first tab, the draft's per-tab baselines, the language picker's lists, the detected language and the detection candidates), `FirstLanguageDetectionTests` (a new template's first language: detected once it has text, once, never for other templates, a language given meanwhile kept, the draft unedited) |
| Quick Paste | `QuickPasteControllerTests` (including a row's language: Left/Right, the reset when the highlight moves, the paste request), `PasteWindowNavigationTests`, `PasteClipboardTests`, `SendInputTests`, `HotkeyListenerTests` |
| Conversions | `HtmlToRtfTests`, `LegacyRtfTests`, `PasteGoldenTests` (every paste mode for the templates in `Fixtures/Paste/input`: the clipboard payloads of a desktop paste and the browser connector's rendering, byte for byte against `Fixtures/Paste/expected`; `TTM_UPDATE_GOLDEN=1` records the current output instead, only for an intended change; the profiles replacing the modes (the core ones and marflow.html-atlassian for HTML/Jira) and Auto with plain text are held to the same recordings and never record) |
| Translation | `TranslationChoicesTests` (the Translate menu's sources, targets and remembered languages), `TranslatedCopyTests` (title and multi-key shortcut of a translated copy), `TranslationUpdaterTests` (when the daily check runs, offline while off, notice or install, retries), `ModelCatalogTests` (which records are offered: versions, sizes, Android and Nightly filters, complete pairs, languages and names), `ModelStoreTests` (install from a fake server with both hashes checked, failed and cancelled downloads, updates, remove, export and import, damaged or unsafe zips, whether a download runs, for the exit question) |
| Connector | `BrowserConnectorTests` (routing, token, origins, busy, create, protocol 2 replies unchanged without the header, protocol 3 languages), `ConnectorLanguagesTests` (which languages are served, a new template's languages, writes never touching the default) |
| Platform and 1.x | `AppEnvironmentTests`, `LegacyAppTests`, `LegacyAutostartTests`, `AppInfoTests`, `UnexpectedErrorHandlerTests` |
| Updates | `UpdateServiceTests` (check, background download, updates the source doesn't name (the Store's way: downloaded by the source's word, switch counted by a newer running version), download under the Store policy (on its own with automatic updates on, from Check for updates and from Download, over the app's window), a failed download and Try again without a new check, a known update downloaded inside the Store's 30 minutes, the Windows Update hint, a version Windows Update staged (ready without asking the Store), staged-version log texts (real AppX log lines), automatic updates off and the policy that locks them, notice only with an update already staged, a policy set before a switch, policy values, the switch and its attempt record, two failures, idle install conditions, the Store's check limits and the check times across restarts, a check the Store refused and its logged refusal (real log texts), the update log) over a stand-in Store and package switch |
| Tour and startup | `TutorialTests` (sample store, card placement, tour offer and What's new, every release's `release.md`, the notes for the app version and language, notes in every UI language in the newest release) |
| Release texts | `StoreTextTests` (every UI language has a Store listing in the newest release; every `store.md` within Partner Center's limits: name, short description, description, What's new, features, search terms, captions; as many features and captions as en-US) |
| UI text | `LocalizationTests` (every `x:Uid`, every `Loc` / `Loc.Tour` / `Loc.Editor` key and every `t` / `tp` key in the editor's script has en-US text in its file, the editor page gets its text, title and language ahead of its scripts, en-US has no unused keys, every other language has the same keys and placeholders and leaves no English text empty, `Loc`, `Loc.Plural` and `Loc.Tour` read the text, no literal UI text in XAML) |
| Paste profiles | `ProfileLoaderTests` (engine: the spec's examples load; required, unknown and repeated fields; id rules, kind vs id form vs fields, reserved id and names; plain semver; newer format or app refused with only that reason; fallbacks per kind; output slot, engine, templates and their placeholders, options, which output fields a builtin and the html engine take, closed slice, text colour palettes; the bundled marflow.html-atlassian; escape rules and codepoint ranges; composite slots, parts and part fallbacks; every error named with its field), `ProfileSchemaTests` (engine: `profile.schema.json` is a valid draft 2020-12 schema with the loader's fields, keys and placeholders; every profile the loader accepts passes it, and every file it forbids the loader refuses too; checked with JsonSchema.Net, a test-only package), `ProfileRendererTests` (engine: the bundled core profiles load and wrap their converter; each gives what its converter gives; marflow.html-atlassian gives what `PanelHtml.Prepare` gives; plain text merges or keeps blank lines by its blankLines; header, footer and blank lines applied after a converter; Auto with either text format; text next to HTML or RTF from marflow.plaintext; content type per output), `HtmlEngineTests` (engine: HTML without templates goes out unchanged; only elements with a template change; attribute-encoded values; panels; the closed slice around header, content and footer; palette snapping; marflow.html-atlassian equals `PanelHtml.Prepare` for panels of every type, bare panel text, colours near and far from the palette, marks and mixed content), `EscaperTests` (engine: one pass, so a replacement is never escaped again; longest match first; own rules over the base set; line-start rules, removals, codepoints; the markdown, html, xml and rtf base sets, including the built-in list-number rule), `RulesEngineTests` (engine: blank lines kept or merged, line-start escapes decided by where the text lands, template text never escaped, url/attribute/code contexts, line prefixes for quotes and panels (nested, blank lines, escapes after the prefix), fallback to content, headings, lists, panels, colours, header and footer, default escapes per slot, text colours snapped to a palette), `ProfileNamesTests` (the names reserved for Auto are the app's Auto label in every UI language) |
| Smoke | `SmokeTests` |

The editor's JavaScript has its own tests (`src/editor/test`, Node's test runner), run from `src/editor`:

```bash
npm test
```

They cover the placeholder masking, the repair of tags the engine doubled, formal German (greetings in and out, which paragraphs are translated again, when the first translation stays), the language routing and the language detection. `engine.test.mjs` also runs the real engine from `Assets/translator` on English-German models when `TTM_TEST_MODELS` points to a folder laid out like `TranslationModels` with `en-de` and `de-en`; without it, that test is skipped.

Logic that needs no window lives outside the windows on purpose (`QuickPasteController`, `ItemDraft`, `MultiSelection`, `ConflictReport`, `StartupGreeting`, `WhatsNew`, `TutorialOverlay.Beside`), so it can be tested here.

## UI checks

What needs a running window (XAML rendering, focus, real keyboard and mouse input, WebView2, the packaged app) is checked by driving the app with UI Automation from PowerShell scripts against throwaway data (`TTM_DATA_DIR`), and the packaged app on a test VM. Those scripts are developer tooling and aren't part of this repository. The update switch itself (staging, the forced register, the restart, the watchdog) is checked there with sideloaded test-signed packages and `TTM_UPDATE_SOURCE`.

---

[← 11. Platform, build and release](11-platform-build-release.md) · [Contents](README.md) · [13. In-app updates →](13-updates.md)
