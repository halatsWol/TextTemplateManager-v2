# 2. Data model and files

![Models](diagrams/class-model.svg)

([source](diagrams/class-model.puml))

## Items

The tree is made of `BaseItem`s: `Folder`s and `Template`s. A folder holds any items; a template is a leaf. A `Template` stores:

- `Content`: HTML as the TipTap editor writes it (callout panels are `div[data-panel-type]`, code blocks `pre > code.language-*`). Early 1.x versions stored RTF; `LegacyRtf.ConvertTree` converts such templates to HTML once, when a file is read, so everything after loading only sees HTML.
- `SingleKeyShortcut`, `MultiKeyShortcut`: cleaned on every set by `Template.CleanShortcut` (trimmed, uppercase, `A-Z` and `0-9` only). `-` and `.` are reserved as the separator between a sync folder's prefix and a shortcut.
- `TagsCsv`, `DefaultPasteMode`.
- `PasteProfile`, `PasteFallback`: the paste profile and what is pasted while it's missing (see [Paste fields](#paste-fields)).
- `Language`, `LanguageId`, `AltLanguages`: the template's languages (see [Languages](#languages)).
- `HasSingleKeyConflict` / `HasMultiKeyConflict` (written to the file, part of the format) and the transient cross-area warnings, all computed by `ShortcutValidator`. Changing them doesn't count as an edit (no `LastChange`, no save).

`LastChange` (`yyyyMMddHHmmss`, local time) is set by `DataNode` whenever a persisted property changes. It decides which side wins in sync merges and in "overwrite only where more recent" imports.

### Identities

| Property | Meaning |
| --- | --- |
| `Id` | The app-wide identity of an item: tree nodes, selection, drafts, connector ids. Unique in the tree. |
| `SyncId` | Only for items inside a synced folder: the item's id inside its sync file. `null` for local items. A synced folder's root is a top-level `Folder` whose `Id` is the `SyncSource.Id` and whose `SyncId` is the file root's id (usually `Guid.Empty`). |
| `ParentId` | Written for the file format (and 1.x), kept up to date on add, move and import, but never relied on: the `Children` collections are the structure. |
| `ItemType` | `Folder` or `Template`; `SyncFolder` exists in the enum for the file format and isn't used. |
| `IsSyncRoot`, `SyncFileMissing` | Transient (`[JsonIgnore]`): the item is a synced folder's root; its file is missing and the cached copy is shown. |

### Areas and shortcuts

An **area** is either "local" (`Guid.Empty`) or one sync source (its `Id`). `DataNode.GetAreaKey` finds an item's area through its top-level ancestor.

- A **single key** may repeat across areas; `DataNode.ResolveSingleKey` picks the local template first, then the sync sources in their configured order (`GetSourcePriority`).
- A **multi key** is compared and typed in its **effective** form: in a synced folder with a prefix, `prefix + separator + key` (for example `TEAM.REL`), or `key + separator + prefix` (`REL.TEAM`) with `SyncSettings.PrefixAsSuffix`; the template itself still stores just `REL` (`DataNode.GetEffectiveMultiKey`).
- `ShortcutValidator.Apply` takes every template with its area and effective multi key (`DataNode.ShortcutEntries()`): the same key twice in one area is a **conflict** (shown in the conflict panel, must be resolved); the same key in different areas is a **cross-area warning** (allowed, dismissible).
- Moving items into another area (`DataNode.MoveItemsAsync`) clears a clashing single key and suffixes a clashing multi key (`MSG` becomes `MSG1`), and drops the moved items' `SyncId`s so the next sync write assigns fresh file ids.

### Languages

A template can hold its text in several languages, one tab each in the editor. The first tab is `Content`, with its language in `Language` (null while unknown). The other tabs are `AltLanguages`, a list of `TemplateLanguage` records (`Id`, `Language`, `Content`) in tab order, null when there are none; the list is always replaced as a whole, so an edit reaches the template's change tracking.

- **Ids.** Every tab has a 4-character lowercase hex id, unique only within its template: `LanguageId` for the first tab, `TemplateLanguage.Id` for the others. Moving a tab to the front swaps it into `Content`, `Language` and `LanguageId`, so a tab keeps its id. `LanguageId` exists only while there are other tabs.
- **Codes.** `TemplateLanguages.NormalizeCode` stores a code in one form: lowercase language, title-case script, uppercase region (`de`, `zh-Hant`, `pt-BR`), legacy codes replaced (`iw` is `he`, `in` is `id`, `no` is `nb`).
- **Repair at load.** `TemplateLanguages.Repair` runs on every loaded tree, after `UnknownFields.Clean`: codes normalized, a missing, malformed or repeated id replaced, a `LanguageId` without other tabs dropped. A file already in order is left exactly as it was; a repaired one is written in its new form at the next save, without a new `LastChange`.
- **Pasting.** The first tab always pastes, whether its language is known or not. Of the others, `TemplateLanguages.Offered` lists those with a language no earlier tab has; `Template.ContentFor(id)` gives a tab's text (the first tab's for null or an unknown id).
- **Editing.** `TemplateTabs` adds, moves, renames and deletes tabs (see [6](06-main-window.md#language-tabs)). A second tab needs the first tab's language, which can then be changed but not removed; the first tab always has a language while there are others. A template added in the main window gets its first language detected from its text when it is first saved with text; no other template's language is ever set without the user.
- **The same language twice** stays in the data, but only the first such tab is offered; `Template.HasLanguageConflict` (transient) flags it, and the conflict panel lists it under its own heading ("German on more than one tab in template:", then the templates).

### Search

`TemplateSearch.Matches` is used by both windows:

- **Normal**: every word of the query must appear in the item's title or tags (and, with `SearchInContent`, its plain text, in any of its languages), in any order; a word's letters only have to appear in order (`mtg` finds *Meeting*).
- **Strict** (`StrictSearch`): the query is one phrase as typed, matched against each field on its own (title, tags, text), case ignored; `*` matches any characters, `.` exactly one, a backslash escapes. In the tags the words may come in any order, each in one of the tags.
- `TemplateSearch.Prune` cuts a tree down to the matches and their ancestors.

## Files

All files are UTF-8 JSON without BOM (a BOM is accepted when reading), written indented, `null` values omitted, with relaxed escaping so HTML stays readable. Serialization uses compile-time metadata (`StorageJsonContext`). The exact format is pinned by `FileFormatTests` and fixtures in `tests/.../Fixtures/`: sync files are shared with other versions, TextTemplateManager 1 included, and an unchanged tree must serialize to the same text, or two writers keep rewriting the file against each other. New fields follow the rules under [Fields of newer versions](#fields-of-newer-versions).

| File | Type | Where |
| --- | --- | --- |
| `data.ttmdata` | `Folder` (the root, `Id = Guid.Empty`, title "Root") | Data folder |
| `settings.ttmsettings` | `AppSettings` | Data folder |
| `sync.ttmsettings` | `SyncSettings` | Data folder |
| `ui-language.txt` | Text: the language chosen in Settings ▸ General (absent: the Windows language); per device, in no backup (see [11](11-platform-build-release.md)) | Data folder |
| `crash.log` | Text, appended | Data folder |
| `SyncState\<source id>-<path hash>.json` | `Folder`: a sync file as last read or written here, what the sync merge compares both sides with (see [4](04-sync.md#applying-sync)); per device, in no backup | Data folder |
| `PasteProfiles\Official\<id>\current` and `previous` | An installed official paste profile and the version before it (see [Official paste profiles](#official-paste-profiles)); per device, in no backup | Data folder |
| `PasteProfiles\Catalog\catalog.json`, `catalog.signature.json`, `revoked-keys.json`, `skipped.json` | The last profile catalog accepted, every key revoked so far, and per id the version the user went back from (see [Official paste profiles](#official-paste-profiles)); per device, in no backup | Data folder |
| `update.log`, `update-checks.txt`, `update-attempt.json`, `update-watchdog.ps1` / `.xml` | The updater's log, its check times (Store limits), the switch in progress, the watchdog task (see [13](13-updates.md)) | Data folder |
| sync file (`*.ttmdata`) | `Folder` root as written by `DataNode.BuildFileTree` | Anywhere (OneDrive, share) |
| exported file (`*.ttmdata`) | `Folder`: a folder export has that folder as root, a full or multi-item export a plain root (multi-item: tree order, folder copies down from the shared level, `DataNode.ExportTree`); no `SyncId`s | Anywhere |
| backup (`ttm-backup-*.zip`) | Zip with the files above and `manifest.json` | Backups folder (see [5](05-backups-and-restore.md)) |

A tree file looks like this (polymorphism through the `$type` discriminator, `Title` written last):

```json
{
  "Id": "00000000-0000-0000-0000-000000000000",
  "ItemType": 0,
  "LastChange": "20260101120000",
  "Children": [
    {
      "$type": "folder",
      "Id": "11111111-1111-1111-1111-111111111111",
      "ParentId": "00000000-0000-0000-0000-000000000000",
      "SyncId": "99999999-9999-9999-9999-999999999999",
      "ItemType": 0,
      "LastChange": "20260101120001",
      "Children": [
        {
          "$type": "template",
          "Content": "<p>Hello <strong>world</strong></p>",
          "SingleKeyShortcut": "G",
          "MultiKeyShortcut": "MSG",
          "TagsCsv": "mail, hello",
          "DefaultPasteMode": 2,
          "HasSingleKeyConflict": false,
          "HasMultiKeyConflict": false,
          "Id": "22222222-2222-2222-2222-222222222222",
          "ParentId": "11111111-1111-1111-1111-111111111111",
          "ItemType": 1,
          "LastChange": "20260101120002",
          "Children": [],
          "Title": "Greeting"
        }
      ],
      "Title": "Team"
    }
  ],
  "Title": "Root"
}
```

`data.ttmdata` also holds each active synced folder (a top-level folder with a `SyncId`) as a **cached copy**: it is what the folder shows while its sync file is missing, and what a restore can put back.

`DefaultPasteMode` is stored as a number: `Plaintext` 0, `Markdown` 1, `RTF` 2, `HTML` 3, `Auto` 4, `Jira` 5 (shown as "HTML/Atlassian", the name of its profile).

### Paste fields

A template pastes with a paste profile (see the engine's `Profiles`). Three fields store it, handled as one `PasteChoice` (`Template.Paste`): `DefaultPasteMode`, which older versions use, and `PasteProfile` and `PasteFallback` (orders 5 and 6), written only when the mode doesn't already say them (`PasteFields`). The mode numbers are frozen and map permanently: 0 to 3 to the core profiles (`marflow.plaintext`, `.markdown`, `.rtf`, `.html`), 4 and any unknown number to `marflow.auto`, 5 to `marflow.html-atlassian` with fallback `marflow.html`. So data from before profiles, and every template using one of these, keeps its exact format. Another profile is stored beside the mode older versions handle best: a composite with `Auto`, any other with its fallback's mode. A stored profile counts only while the mode is still the one it gives: a different mode was chosen by a version that doesn't know profiles, so the mode wins, and the stale fields are written back unchanged (no rewrite loop with that version). Choosing another mode here drops them (`Template.OnDefaultPasteModeChanged`). Every copy, import, restore and sync path, and the sync merge, takes the three fields together. Pastes still use the mode until the paste service switches to profiles.

`AppSettings` fields are listed in the class diagram. Besides user choices it holds this installation's state: `LegacyRemovalOffered`, `TutorialOfferDone` and `LastRunVersion` (see [9](09-lifecycle.md)); a restore keeps the latter two from the current settings. The update switches `IdleInstall` and `NoAutomaticUpdates` (automatic updates off, stored inverted) are written only when on (`JsonIgnoreCondition.WhenWritingDefault`), so settings files without them keep their format. A `KeepUpdatingDespiteStorePolicy` left by 2.2 is ignored. `TranslateFrom` and `TranslateTo`, the Translate menu's last languages, are null until chosen and then not written, and `TranslateFormal`, `TranslationAutoCheck` and `TranslationAutoInstall` are written only when on and `TranslationLastCheck` only after a first check, for the same reason. `AutoTextFormat`, the text Auto puts next to HTML and RTF (`Plaintext` 0, `Markdown` 1), is written only when Markdown.

`SyncSettings` holds the sources in priority order (index 0 first) and the `Separator` (`-`, `.` or empty; anything else is migrated to `-` on load), then `PrefixAsSuffix` (written only while `true`, so files without it stay byte-identical). A source's `DefaultPasteMode` is likewise written only while set; null takes the app's default. `AppSettings` and each source carry `DefaultPasteProfile` and `DefaultPasteFallback` beside their default mode, by the same rule as a template's paste fields (`DefaultPaste`).

### Official paste profiles

An official profile is a package of files: `profile.json`, optional others, `manifest.json` (`{ "id", "version", "files": { "<path>": "<SHA-256, lowercase hex>" } }`, every file but itself and the signature) and `signature.json` (`{ "keyId", "signature" }`: base64 of the 64-byte ECDSA P-256 / SHA-256 signature, r and s, over the manifest's exact bytes). `ProfilePackage.LoadOfficial` accepts it only with a good signature by a trusted key, exactly the listed files with their hashes, plain relative paths, a `marflow.` id, and the same id and version in manifest and profile. It parses the bytes it checked, so a file can't change in between. Nothing of the manifest is read before its signature is good.

A package can carry its own tests: `tests/NAME.html` is the input, `tests/NAME.expected.html` (`.txt` or `.rtf` for a profile that fills that slot) the output. A composite is tested on any slot it fills, one expected file per slot, with the bundled profiles as its parts; a part that isn't bundled fails the check. `ProfilePackage.CheckContent` runs them, ignoring line endings, and is the check before signing. The packages in `Profiles/Core/` and `Profiles/Official/` are excluded from git's line-ending conversion (`.gitattributes`), which would break their signatures.

`ProfileTrust` holds the trusted public keys and what is revoked: a revoked key fails every install and load, a revoked version only an install. Any trusted key can revoke versions, but only the offline backup key (`MayRevokeKeys`) other keys, so a stolen main key can't revoke it first; a leaked backup key is removed by an app release. An untrusted or revoked key revokes nothing. `KeepRevokedKeys` adds the keys the app kept from earlier catalogs. `ProfileTrust.App` holds the main and the backup key; revocations come from the catalog.

`ProfileCatalog` reads the catalog of official profiles, `catalog.json` beside `catalog.signature.json` ({ keyId, signature } over its exact bytes, like a manifest), published at `https://software.kmarflow.com/TextTemplateManager-v2/profiles/`. Its fields are `formatVersion` (a newer one is refused as too new), `published` (UTC; a catalog older than the last one accepted is refused, so hosting can't serve an old one to hide updates or bring back revoked versions), `profiles` (id, name, description, targets and `versions`, each with version, formatVersion, minAppVersion, size, sha256 of the .ttmprofile, an https `url` and releaseNotes), `revoked` ({ id, version }) and `keys.revoked`. Nothing is read before the signature is good; anything malformed refuses the whole catalog, fields it doesn't know are skipped. `Apply` adds its revocations to a trust as far as its signing key may revoke (`ProfileTrust.Revoke`). `Installable` gives the newest version the app can install (a format it reads, its minAppVersion met, not revoked), `Newest` the newest not revoked, for "requires TTM x.y". `CheckDownload` checks a downloaded .ttmprofile: size and hash as listed, a signed package that loads, and the id and version the catalog names. A catalog lists every revocation still in force, not only new ones, since only the last one is kept.

`ProfileLibrary` keeps the last catalog accepted in `PasteProfiles\Catalog` and checks it again at each start, so its revocations count offline too. It also keeps every key revoked so far in `revoked-keys.json`: the next catalog is signed by another main key, which can't revoke keys, so the backup key's revocation would otherwise end with the catalog that carried it. Its `Trust` is the app's keys with all that, and the stores are made anew with each catalog it accepts (`AcceptCatalog`, refused when older than the kept one, except when it revokes the key the kept one was signed with: a stolen key could have dated its catalog far ahead). `Skip` remembers per id the version the user went back from (Use x.y to an older version, Reset); an update started by hand forgets it. `ProfileUpdater` (`Services/Pasting`, started by `App` like the translation updater) checks once a day when `AppSettings.ProfileAutoCheck` is on (off by default, nothing goes online while it is, nor while an administrator's `PasteProfileDownloads` = `0` turns downloads off: `ProfilePolicy.Downloads`, read again before every tick, check and download, so `CheckAsync` and `InstallAsync` return the policy's sentence without a request and Settings locks the switches and hides Check now and the downloads), the first time three minutes after the start: it fetches the signature and the catalog from `software.kmarflow.com/TextTemplateManager-v2/profiles/` (each with a size limit, also when no length is sent), and `Plan` lists, for the official profiles in use, the newest version the app can install when it is newer. Updates within the same major version (the same minor one for 0.x) and above a version gone back from are installed on their own with `ProfileAutoInstall`; everything else is told in a tray notification. For Settings, `Offers` lists per catalog profile the version an update or download would install and a newer one that needs a newer app; `IsMajorStep` is the rule both use for a major version. A download is installed only after `CheckDownload` and the store's own check; a failed check is tried again at the next hourly tick.

`OfficialProfileStore` checks on every install and every load. A new version is written to `incoming` and swapped in by renames, with the replaced one kept as `previous` if it still loads; an install cut off between the renames is finished at the next load. `SwapPrevious` makes `previous` the current version and the current one `previous` (the same call undoes it; refused for a version that doesn't load or is revoked), and `Remove` deletes both versions; a bundled profile then comes back from the package, which is why Settings resets a bundled profile instead of removing it and never goes back below its bundled version. At each start (`App.LoadProfiles`) the signed profiles in the package are copied in when they aren't installed, are newer than the installed version, or the installed one no longer loads. An installed core profile counts only when it loads and is newer than the bundled one. `ProfileSet.From` makes the set the app uses. A bundled profile that couldn't be installed, for example because the folder can't be written, is used from the package.

### Custom paste profiles and import

Profiles move between PCs only as single `.ttmprofile` files, which the package registers (opening one imports it, see [4](04-sync.md#opening-a-ttmdata-file)): a zip of the package's files (`ProfilePackage.ReadZip` / `WriteZip`). Reading refuses anything that isn't plainly one: a path that isn't plain and relative, a name twice, more than 256 files, a file over 4 MiB or more than 16 MiB in all, counted while reading since a zip's own sizes can lie. Export writes an installed package as it is, so an official profile keeps its signature and imports on another PC as official.

`CustomProfileStore` keeps one folder per id with its files, no previous version. A custom profile is never signed and never has a `marflow.` id (`ProfilePackage.LoadCustom`), and `ProfileSet` leaves out a custom profile with such an id, so one can't stand in for an official profile. A new version is written to `<id>~incoming` and swapped in by renames (`~` can't appear in an id, so these folders never pass for a profile); an install cut off between them is finished at the next load. A profile in another id's folder, or one that no longer loads, is listed as broken with the reason.

`StarterProfile` holds the custom profiles Settings exports as a start for an own one, one per `StarterKind`, each from `Profiles/Starter/<kind>/`, embedded in the engine and not signed: Plaintext (`my.starter-plaintext`, rules, text slot), Markdown (`my.starter-markdown`, rules with every block, inline and escape key), HTML (`my.starter-html`, html engine with `closedSlice`, `p:empty`, `panel` and `panel:lead`), RTF (`my.starter-rtf`, rules writing RTF with a header and footer) and Composite (`my.composite.starter`, html, rtf and text from the core profiles, fallback `marflow.auto`). Each has a comment on every key (the loader skips comments), the `$schema` link and one test on the same `tests/example.html`. Engine tests keep them loading, passing their tests and valid against the schema, the Markdown one using every rules key.

`ProfileImporter` is the one way in. A package with a manifest or signature must load as official or is refused; the signature, not a field, decides the store. `Check` reads and checks the file without writing anything: the zip, then the profile (schema, id rules, kind vs id, names, fallbacks, composite fields; for an official one after its signature, since nothing of a signed package is read before it), a revoked version, a composite's installed parts against their slots, and a part against installed composites that use it for another slot. Its `ImportAction` comes from the version against the installed one: `Install`, `Update` (newer), `Skip` (same version, same files; an official one by its version), `Conflict` (same version, other files: keep mine, replace, or a copy) and `Downgrade` (older, after a confirmation). `Apply` installs it; a copy gets a new id that mustn't be taken and must match its kind, written into `profile.json` in place (`ProfilePackage.WithId`) so comments and layout stay. `Duplicate` makes an official profile (installed or bundled, checked by its signature) a custom one under a new id with the same rules: `ProfilePackage.AsCustomCopy` drops the manifest and signature and sets `id`, `basedOn: { id, version }` and, for a core profile that has none, `fallback` to the original, each in place (an added field goes right after the last value, never into a comment after it). The copy never follows the original; Settings only notes when the original has a newer version. `ProfileSet.From` takes the custom profiles next to the official ones, and `IsCustom` tells them apart. An administrator's `CustomPasteProfiles` (`ProfilePolicy`, read again at every `ProfileLibrary.Load`) limits the custom store: `0` loads none (they stay on disk and aren't listed as broken either), `1` keeps the installed ones but builds the importer with `newCustom: false`, so `Check`, `Apply` and `Duplicate` refuse any custom profile with `BlockedByPolicy` while signed ones still come in. `OfficialPasteProfileImport` is reserved under the same key for blocking signed imports; nothing reads it yet.

### Fields of newer versions

`BaseItem.UnknownFields` (`[JsonExtensionData]`) holds the fields this version doesn't know, on templates, folders and the root, and writes them back behind `Title`; `TemplateLanguage.UnknownFields` does the same for a language tab, behind its `Content`. A tree file from a newer version therefore loads and saves byte-identically (`format-future.ttmdata`). It is a `Dictionary<string, JsonElement>`: a `JsonObject` writes a keyless nested object on .NET 8. Settings files don't keep unknown fields; they stay on one PC. 1.x and 2.6.x don't keep them either and drop them when they write.

`UnknownFields.Clean` runs on every loaded tree and drops what can't be kept, so a file can never stop the app from saving: a value the JSON writer refuses (a lone surrogate escape) or one nested more than 32 levels (a cached or imported copy sits deeper in its file than the original did), and a `$` name on a root. The rest of the item stays, and the next write of the file leaves them out.

Whatever copies an item's fields carries them: `SyncEngine.Merge` (items and the root), `DataNode.BuildFileTree`, the root in `DataNode.InitializeAsync`, the folder copies of an export, `RestoreService.MixData` (the root of the side the local items come from) and `BaseItem.DuplicateAs` (its own dictionary).

- **The whole item wins.** The winner of a sync merge, an import overwrite or a restore merge overwrite brings its unknown fields, or none if it has none: overwriting from an old file clears them.
- **A folder matched by name in an import or restore merge** keeps its own, like its other fields.
- **`TranslatedCopy.Of` doesn't take them**: they may describe the original's language. It doesn't take the original's languages either; the copy's `Language` is the target language.
- **`ItemDraft` doesn't need them**: the draft is never saved, `Commit` copies the edited fields onto the item.

Rules for every new field in a tree file:

- It gets a `JsonPropertyOrder` above all existing ones (`Title` is 1). Unknown fields are always written last, so an older version then writes it exactly where the newer one does.
- Fields are only added: never removed, renamed or retyped. A removed field would become an unknown one in the newer version and move to the end.
- No new `$type`: `BaseItem` is abstract, so an unknown discriminator makes older versions fail on the whole file. New data becomes fields on existing items.
- No name starting with `$`: on an item it makes the whole file fail to load, on a root it is dropped.
- No name of a `[JsonIgnore]` property (`IsSyncRoot`, `SyncFileMissing`, the cross-area warnings, `HasLanguageConflict`, `LanguagesKeptLocally`, ...) and not `UnknownFields`: the serializer takes those as its own, so older versions don't keep them.
- Values stay within 32 levels of nesting.
- No derived or cached values: an older version that edits `Content` bumps `LastChange` and writes the unknown fields back unchanged, so they must stay valid.
- It must make sense on a duplicate. If it must not be copied, the newer version notices the duplicate and fixes it on its side.

---

[← 1. Overview](01-overview.md) · [Contents](README.md) · [3. Storage and saving →](03-storage-and-saving.md)
