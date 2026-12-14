# Paste profile guide

A paste profile decides how TextTemplateManager formats a template when it pastes it: which clipboard format it fills and how every heading, list, table, link and panel is written. The paste modes Plaintext, Markdown, RTF and HTML are profiles too. This guide explains how a profile is built and how to make your own, for an editor that none of the official profiles fits.

The official profiles can also be downloaded as files on the [paste profiles](paste-profiles.md) page. If you'd rather have an official profile for a service, [request one](paste-profiles.md#requesting-a-profile): the request asks for what's needed to build it.

## Getting started

1. In the app, open **Settings ▸ Paste profiles**, choose **Export starter profile** and the kind you need. It saves a `.ttmprofile` with the settings of that kind, an example and a comment for each, and one test.
    - **Plaintext**: text without marks, the `rules` engine.
    - **Markdown**: text with marks, the `rules` engine with every key it has.
    - **HTML**: the `html` engine, which changes only the elements you give a template.
    - **RTF**: Rich Text Format written by the `rules` engine.
    - **Composite**: each clipboard format from another profile, like Auto (see [Composites](#composites)).
2. Choose **Import…** and pick that file. The profile appears under **My profiles**, for example as *Starter Markdown (custom)*.
3. Choose **Edit**. Its `profile.json` opens in the app Windows uses for `.json` files. Change the `id` and `name` first, then what your target needs, and delete the rest.
4. Save the file and choose **Reload**. The profile is now in the paste menus and in each template's paste mode list; paste a template to see the result.

To start from an official profile instead, choose **Duplicate…** next to it: the copy is yours to edit, and it remembers which version it was based on.

An editor that reads `$schema` (for example Visual Studio Code) checks the file as you type and suggests every key with a short description. The app checks more than the schema does, and **Reload** names the problem: a profile that doesn't load is listed with the reason.

## The profile file

A profile is a folder with a `profile.json` and, optionally, a `tests` folder. Packed as a zip with the extension `.ttmprofile`, it moves between PCs (see [Packaging](#packaging-and-sharing)). `profile.json` is JSON; comments (`//` and `/* */`) and trailing commas are allowed.

```json
{
  "$schema": "https://software.kmarflow.com/TextTemplateManager-v2/profiles/profile.schema.json",
  "id": "my.wiki",
  "kind": "single",
  "name": "Wiki markup",
  "description": "Wiki markup for the Example Wiki editor.",
  "targets": ["Example Wiki"],
  "version": "1.0.0",
  "formatVersion": 1,
  "minAppVersion": "2.10.0",
  "fallback": "marflow.plaintext",
  "output": { … }
}
```

| Key | Required | Meaning |
| --- | --- | --- |
| `$schema` | no | The address of the schema, for editors that check the file. The app ignores it. |
| `id` | yes | The profile's identity: templates store it, an import compares by it. See [Ids and names](#ids-and-names). |
| `kind` | yes | `single`: one output. `composite`: several clipboard formats, each from another profile (see [Composites](#composites)). |
| `name` | yes | Shown in the paste menus; your own profiles get *(custom)* after it. |
| `description` | no | One line, shown in Settings. |
| `targets` | no | The services or apps it is made for, by their official names, for example `["Atlassian Jira Cloud"]`. |
| `version` | yes | The profile's own version, `MAJOR.MINOR.PATCH`. See [Versions](#versions). |
| `formatVersion` | yes | The file format: `1`. |
| `minAppVersion` | yes | The oldest TextTemplateManager that may use it. Older versions refuse the file and say which version it needs. |
| `fallback` | yes | What is pasted on a PC that doesn't have this profile. See [Fallbacks](#fallbacks). |
| `output` | single | What it writes. See [Output](#output). |
| `compose` | composite | Its parts. See [Composites](#composites). |
| `basedOn` | no | Written by **Duplicate…**: the official profile and version it was copied from. Leave it as it is. |

### Ids and names

- An id is two parts joined by a dot: your own prefix and a name, each of lowercase `a`–`z`, `0`–`9` and `-`. For example `my.wiki` or `acme.helpdesk`.
- A composite's id has `composite` in the middle: `my.composite.helpdesk`.
- The prefix `marflow` is reserved for official profiles; an import refuses it.
- Keep the id once you've shared the profile. Templates store it, so a new id is a new profile for them.
- `name` can be anything except *Auto*, in any letter case and any of the app's languages, since Auto is the paste mode that fills every format.

## Output

```json
"output": {
  "slot": "text",
  "engine": "rules",
  "blocks": { … },
  "inline": { … },
  "escapes": { … },
  "blankLines": "merge",
  "header": "",
  "footer": ""
}
```

`slot` is the clipboard format the profile fills: `text`, `html` or `rtf`. Next to HTML or RTF the app always puts plain text on the clipboard too, for apps that only take text. The browser extension gets the HTML or text, never RTF.

`engine` decides how the output is written:

| Engine | Slot | What it does |
| --- | --- | --- |
| `rules` | any | Writes every element through your templates. For text markups (wiki syntax, Markdown dialects, chat formatting) and for HTML that has to look quite different. |
| `html` | `html` | Keeps the template's HTML as it is and replaces only the elements you give a template. For an HTML editor that needs a few things done its way. |
| `builtin:plaintext`, `builtin:markdown` | `text` | The app's own Plaintext and Markdown converters. |
| `builtin:rtf` | `rtf` | The app's RTF converter. |
| `builtin:html` | `html` | The app's HTML converter, the one the HTML paste mode uses (panels as coloured boxes). |

The `builtin:` engines take no templates or escapes; with them a profile can only add `header`, `footer` and, for the text ones, `blankLines`. They exist so a composite or a duplicate can use the app's converters under its own name.

### What the engines read

Every engine gets the template's HTML as the template editor saves it, with the variables already filled in. These are the elements a profile can change:

| Element | Block or inline key |
| --- | --- |
| `<p>` | `p`, `p:empty` for one without text |
| `<h1>` to `<h6>` | `h` |
| `<li>` in `<ul>` or `<ol>` | `li:ul`, `li:ol` |
| `<blockquote>` | `blockquote`, `blockquote:line` |
| `<pre>` | `pre` |
| `<table>`, `<tr>`, `<td>`, `<th>` | `table`, `tr`, `td`, `th` |
| `<hr>`, `<br>` | `hr`, `br` |
| `<div data-panel-type="info">` (also `note`, `success`, `warning`, `error`) | `panel`, `panel:line`, `panel:lead` |
| `<strong>`, `<b>` | `strong` |
| `<em>`, `<i>` | `em` |
| `<u>` | `u` |
| `<s>`, `<del>`, `<strike>` | `s` |
| `<code>` | `code` |
| `<a href="…">` | `a` |
| `<span style="color: #rrggbb">` | `color` |
| `<span style="background-color: #rrggbb">`, `<mark>` | `background` |

An element without a template keeps only its content in the `rules` engine, and stays as it is in the `html` engine.

### Block templates

`blocks` has a template per block element. `{content}` is the element's inside, already written through the other templates.

| Key | Placeholders | Notes |
| --- | --- | --- |
| `p` | `{content}` | |
| `p:empty` | none | A paragraph without text, which the editor uses for a blank line. Without this key it is written as an empty `p`. |
| `h` | `{content}`, `{level}`, `{hashes}` | `{level}` is 1 to 6, `{hashes}` as many `#`. |
| `li:ul`, `li:ol` | `{content}`, `{indent}`, `{n}` | `{indent}` is two spaces per nesting level, `{n}` the item's number (from the list's `start`). Nested lists follow their item one level deeper; several paragraphs in one item are joined by a line break indented to the next level. |
| `blockquote` | `{content}` | |
| `blockquote:line` | none | `rules` only: written at the start of every line inside the quote, for example `"> "`. Nested quotes nest it; on an empty line its trailing spaces are dropped. |
| `pre` | `{content}` | The code as it is, with its line breaks. |
| `table`, `tr`, `td`, `th` | `{content}` | |
| `hr`, `br` | none | |
| `panel` | `{content}`, `{type}`, `{emoji}`, `{background}`, `{accent}` | `{type}` is `info`, `note`, `success`, `warning` or `error` (an unknown one is `info`), `{emoji}` its symbol, `{background}` and `{accent}` the colours the HTML paste mode gives it. |
| `panel:line` | none | `rules` only: like `blockquote:line`, for the panel's lines. |
| `panel:lead` | `{type}`, `{emoji}`, `{background}`, `{accent}` | `html` only, with a `panel` template: written at the start of the panel's first paragraph, for example `"{emoji}&nbsp;"` where the HTML paste mode puts the symbol. |

### Inline templates

`inline` has a template per inline mark. `{content}` is the marked text.

| Key | Placeholders |
| --- | --- |
| `strong`, `em`, `u`, `s`, `code` | `{content}` |
| `a` | `{content}`, `{href}` |
| `color`, `background` | `{content}`, `{color}` (as `#rrggbb`) |

When one element carries both colours, the background goes outside and the text colour inside. In the `rules` engine, spaces at the edges of a mark move outside it (Markdown ignores `** bold**`), and a mark around nothing but spaces is left out.

A placeholder a key doesn't have is refused, so a typo shows up on **Reload**.

### Blank lines, header and footer

- `blankLines` (`rules` and the text `builtin:` engines): `keep` leaves blank lines as they are, `merge` turns every run of them into one. With `merge`, a block template can simply start and end with a line break, and blocks end up one blank line apart.
- `header` and `footer`: text written before and after the whole output, without placeholders. Not with `builtin:rtf`, whose output must stay one RTF document.
- The `rules` engine drops line breaks at the very start and end of the output before it adds the header and footer.

### Text colours

Some editors take only the colours of their own palette. `textColors` maps every text colour to the nearest one of `palette` (by how alike they look, not by their numbers); a colour nearer to one of `neutral` gets no `color` template at all, so it pastes as default text.

```json
"textColors": {
  "palette": ["#bf2600", "#006644", "#0747a6"],
  "neutral": ["#000000", "#172b4d"]
}
```

## The rules engine

The `rules` engine builds the output only from your templates. Text from a template is written exactly as it is; text from the template's content is escaped (see [Escapes](#escapes)), after the whole output is put together, so a rule for the start of a line sees where the text really lands.

A complete profile for a wiki markup:

```json
{
  "$schema": "https://software.kmarflow.com/TextTemplateManager-v2/profiles/profile.schema.json",
  "id": "my.wiki",
  "kind": "single",
  "name": "Wiki markup",
  "description": "Wiki markup for the Example Wiki editor.",
  "targets": ["Example Wiki"],
  "version": "1.0.0",
  "formatVersion": 1,
  "minAppVersion": "2.10.0",
  "fallback": "marflow.plaintext",
  "output": {
    "slot": "text",
    "engine": "rules",
    "blocks": {
      "p": "\n{content}\n",
      "h": "\n{hashes} {content}\n",
      "li:ul": "{indent}* {content}\n",
      "li:ol": "{indent}# {content}\n",
      "pre": "\n{{{\n{content}\n}}}\n",
      "br": "\n",
      "hr": "\n----\n",
      "panel": "\n'''{type}:'''{content}\n"
    },
    "inline": {
      "strong": "'''{content}'''",
      "em": "''{content}''",
      "code": "{{{{content}}}}",
      "a": "[{href} {content}]"
    },
    "escapes": {
      "extends": "none",
      "text": [
        { "match": "''", "replace": "'<nowiki/>'" },
        { "match": "*", "replace": "<nowiki>*</nowiki>", "atLineStart": true },
        { "match": "#", "replace": "<nowiki>#</nowiki>", "atLineStart": true }
      ],
      "url": [{ "match": " ", "replace": "%20" }]
    },
    "blankLines": "merge"
  }
}
```

A word in braces, like `{content}`, is always read as a placeholder, and one the key doesn't have is refused. Other braces, like the wiki's `{{{`, are written as they are.

## The html engine

The `html` engine keeps the template's HTML and replaces only the elements that have a template. `{content}` is the element's inner HTML, already written through; the other placeholders are written HTML-safe (`&`, `<`, `>` and `"` encoded), so they can go into attributes. There are no escapes: the HTML is already escaped. `blankLines`, `blockquote:line` and `panel:line` mean nothing here and are refused.

The official HTML/Xurrent profile is an example: blank lines as `<p><br></p>`, which the Xurrent editor keeps, panels as a one-row table with the panel's symbol in a narrow header cell (Xurrent has no panels, and its tables keep no colours), and highlights as the `<span>` the Xurrent editor writes itself:

```json
"output": {
  "slot": "html",
  "engine": "html",
  "blocks": {
    "p:empty": "<p><br></p>",
    "panel": "<table><tr><th data-colwidth=\"32\"><p>{emoji}</p></th><td>{content}</td></tr></table>"
  },
  "inline": {
    "background": "<span style=\"background-color: {color}\">{content}</span>"
  }
}
```

For an editor that keeps colours, a panel can stay a coloured box like in the HTML paste mode: build it from `{background}` and `{accent}`, and put the symbol at the start of its first paragraph with `"panel:lead": "{emoji}&nbsp;"`.

`closedSlice` is for editors built on ProseMirror (Jira, Confluence and others): they unwrap a block at the very start of a paste, so a leading panel loses its frame. `withPanels` wraps the output in `<div data-pm-slice="0 0 []">` when it has a panel, `always` every time, `never` (the default) not at all.

## Escapes

Text from a template's content can contain characters that mean something in the target, like `*` in Markdown or `<` in HTML. `escapes` decides how they are written; the profile's own template text is never escaped.

```json
"escapes": {
  "extends": "markdown",
  "remove": ["<"],
  "text": [
    { "match": "(c)", "replace": "©" },
    { "match": "=", "replace": "\\=", "atLineStart": true }
  ],
  "url": [{ "match": "\"", "replace": "%22" }],
  "attribute": [],
  "code": [{ "match": "\t", "replace": "    " }],
  "codepoints": [{ "range": "U+2192-U+2192", "format": "->" }]
}
```

- `extends` is the built-in set to start from:
    - `none`: nothing.
    - `markdown`: in text, a backslash before `\`, `*`, `_`, `` ` ``, `[`, `]`, `<`, `~` and `|`, and at the start of a line before `#`, `-`, `+`, `>` and the mark of a list number like `1.` or `1)`; in links, space, `(`, `)`, `<` and `>` as `%20`, `%28` and so on.
    - `html`: `&`, `<` and `>` everywhere, and `"` and `'` in links and attributes.
    - `xml`: like `html`, with `&apos;` for `'`.
    - `rtf`: `\`, `{`, `}`, line breaks and tabs, and every character above U+007F as `\uN?`.

    Without `escapes`, a text profile escapes nothing, an HTML profile uses `html` and an RTF profile `rtf`.

- `remove` drops rules of the set by their `match`; the Markdown list-number rule by `"1."` or `"1)"`, a codepoint rule by its range.
- `text`, `url`, `attribute` and `code` add own rules for each place: `text` for ordinary text, `url` for `{href}`, `attribute` for `{color}`, `code` for `<code>` and `<pre>`. A rule replaces the literal text in `match` with `replace`; with `"atLineStart": true` it only applies at the start of a line, also right after a `blockquote:line` or `panel:line` prefix. An own rule with the same `match` replaces the set's.
- `codepoints` writes characters by number: `range` is `U+XXXX-U+YYYY`, `format` uses `{char}` (the character), `{dec}` and `{hex}` (its number).

Escaping is one pass over the text: at every position the longest matching rule wins, and what a rule writes is never escaped again. So `"&"` → `"&amp;"` and `"&amp;"` → `"&amp;amp;"` don't build on each other.

In JSON a backslash is written `\\` and a line break `\n`: `"replace": "\\*"` writes `\*`.

## Composites

Some apps read more than one clipboard format, for example HTML in a rich editor and text in a plain field. A composite fills each slot from another profile:

```json
{
  "id": "my.composite.helpdesk",
  "kind": "composite",
  "name": "Helpdesk",
  "version": "1.0.0",
  "formatVersion": 1,
  "minAppVersion": "2.10.0",
  "fallback": "marflow.auto",
  "compose": [
    { "slot": "html", "from": "marflow.html-atlassian", "fallback": "marflow.html" },
    { "slot": "text", "from": "my.wiki", "fallback": "marflow.plaintext" }
  ]
}
```

- Every part names a `slot` and the single profile it comes `from`; each slot once. A part can't be a composite or Auto.
- The part's profile must fill that slot. A core profile used as a part (`marflow.plaintext`, `marflow.markdown`, `marflow.html`, `marflow.rtf`) is checked right away; any other when the composite is used.
- A part's `fallback` fills its slot while its profile is missing or fills another slot: `marflow.plaintext` or `marflow.markdown` for text, `marflow.html` for HTML, `marflow.rtf` for RTF. Without it, the slot gets what Auto puts there.
- Text is always on the clipboard: from the text part, else from Plaintext. A slot the composite doesn't name stays empty. The browser extension gets the HTML part if there is one, else the text.
- A template with a composite whose parts can't all be used (not installed, or filling another slot) gets a warning icon in the tree, and a notification names those parts the first time it is pasted in a session.

## Fallbacks

A template remembers its profile by id. On a PC without that profile (one that shares the templates through a synced folder, say), the template is pasted with the profile's `fallback` and marked *missing* until the profile is installed or another one chosen.

- A single profile's fallback is one of the core profiles: `marflow.plaintext`, `marflow.markdown`, `marflow.rtf` or `marflow.html`. Pick the one that comes closest in the same slot.
- A composite may also fall back to `marflow.auto`, which fills every slot.

## Tests

Tests show that a profile still writes what it should after a change. Each test is two files in `tests`:

- `NAME.html`: a template's HTML, as in [What the engines read](#what-the-engines-read).
- `NAME.expected.txt`, `NAME.expected.html` or `NAME.expected.rtf`: what the profile must write, by its slot. A composite can have one per slot it fills, and `.txt` for the text it always fills.

Line endings and a line break at the very end don't matter. An input without an expected output, or the other way round, counts as a failed test.

For the wiki profile above, `tests/basic.html`:

```html
<h2>Release</h2><p>It's <strong>done</strong>, ''quoted'' and <em>tested</em>: <code>make</code>.</p><ul><li><p>one</p><ul><li><p>two</p></li></ul></li></ul><ol><li><p>first</p></li></ol><p># not a heading, see <a href="https://example.com/a page">the log</a></p><div data-panel-type="warning"><p>Back up first.</p></div>
```

and `tests/basic.expected.txt`:

```text
## Release

It's '''done''', '<nowiki/>'quoted'<nowiki/>' and ''tested'': {{{make}}}.
* one
  * two
# first

<nowiki>#</nowiki> not a heading, see [https://example.com/a%20page the log]

'''warning:'''
Back up first.
```

The tests run when the profile is imported, and the page shows which failed, with what was expected and what came out. To run them again after a change, **Export…** the profile, **Remove** it and **Import…** the exported file. The starter profile's test shows most elements at once; extend it rather than starting from nothing.

## Versions

`version` tells an import which file is newer, so raise it with every change you pass on:

- PATCH (`1.0.1`): a fix, output the way it was meant to be.
- MINOR (`1.1.0`): something added, for example a template for an element that had none.
- MAJOR (`2.0.0`): output that changes in a way users notice.

On import, a newer version replaces the installed one, the same version with the same files changes nothing, and an older one is only installed after a confirmation. The same version with other content asks whether to keep the installed one, replace it, or import the file as a copy with a new id.

Set `minAppVersion` to the version that brought the newest feature you use; `panel:lead`, `{background}` and `{accent}` need 2.10.0.

## Packaging and sharing

**Export…** next to a profile saves it as a `.ttmprofile`, with its tests. Opening that file on another PC, or **Import…** there, installs it; the file is checked first, and if it is refused, the page says why.

A `.ttmprofile` is a zip of the profile's folder: `profile.json` at the top and the tests in `tests/`. Built by hand, it may only hold plain relative paths (letters, digits, `.`, `_`, `-` and `/` between folders), up to 256 files and 4 MB each. It must not contain `manifest.json` or `signature.json`, which only official profiles carry.

Your own profiles live in the app's `PasteProfiles\Custom` folder and aren't part of the app's backups, so keep an exported copy.

A profile that would help others too can become an official one, with updates through the app: [request it](paste-profiles.md#requesting-a-profile) and attach yours.
