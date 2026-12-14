# Paste profiles

The official paste profiles of TextTemplateManager, signed by Marflow Software. The app downloads and updates them itself in **Settings ▸ Paste profiles** (see *Paste profiles* in the [user manual](manual.md)). This page is for a PC that doesn't reach the website, and for older versions.

**To install a download**, choose **Import…** in **Settings ▸ Paste profiles** and pick the `.ttmprofile` file, or open the file in File Explorer. The app checks its signature before it installs anything, and it stays an official profile. To check a download yourself, compare its SHA-256 with the one below: `Get-FileHash <file>` in PowerShell.

<!-- profile list -->

## Making your own

If none of these fits an editor, make a profile of your own:

1. In **Settings ▸ Paste profiles**, choose **Export starter profile** and the kind you need (Plaintext, Markdown, HTML, RTF or Composite) to save a `.ttmprofile` with its settings, an example and a comment for each, or **Duplicate…** next to an official profile to start from that one.
2. Choose **Import…** and pick the starter file (a duplicate is already there). It appears under **My profiles**.
3. Choose **Edit**: its `profile.json` opens in your editor for `.json` files. Change the `id` and `name` first, then what your target needs.
4. Save the file and choose **Reload**, then paste a template to see the result.

The [paste profile guide](profile-guide.md) explains every setting, tests and sharing a profile with others.

## Requesting a profile

If a web service or app doesn't take pasted templates well (blank lines disappear, a table loses its borders, panels arrive as plain text), an official profile can be made for it. A profile is built from what the service's editor shows after a paste and from what it writes itself, so a request needs both, made with the same test template.

**You need to be available for tests.** Marflow Software usually has no access to the service, so test versions of the profile are sent to you to paste and report back, often more than once, until everything arrives as it should. A request without someone to test can't become an officially supported profile.



1. Download the [test template](downloads/TTM-paste-test.ttmdata) and add it in TextTemplateManager with **File ▸ Import…**. It brings the folder *Paste test* with the template *All formatting (paste test)*: every heading, style, colour, list, table, panel and special character the editor in the app can make.
2. Open the service's editor where you paste, for example a new comment or note, in a private window (Edge: InPrivate). Browser extensions are off there, and an extension that changes pages can spoil a paste. If the paste works in the private window and not in a normal one, an extension is the cause, not the service.
3. Paste the test template into the editor and copy the editor's HTML (see below). Save it as `pasted.txt`.
4. Make the same text with the editor's own toolbar, as close as it allows: clear the editor and format it by hand, or fix the pasted text until it looks right. Leave out what the editor can't do and note it. Copy this HTML too and save it as `wanted.txt`.
5. Take a screenshot of each, and note the browser and its version.

**Copying the editor's HTML.** Click into the editor, press **F12** and open the **Console** tab. Paste this line and press **Enter**; the HTML of the editor you clicked into is then in the clipboard:

```js
(() => { let el = document.activeElement; while (el?.tagName === 'IFRAME') el = el.contentDocument?.activeElement; const ed = el?.closest('[contenteditable="true"]') ?? el; copy(ed.innerHTML); return ed.innerHTML.length + ' characters copied'; })()
```

The browser may first ask you to type `allow pasting` into the console; do that, then paste the line again. If the line reports an error (some editors run in a frame of another site), right-click into the editor, choose **Inspect**, click your way up in the panel to the element that holds the whole text, right-click it and choose **Copy ▸ Copy outerHTML** (Firefox: **Copy ▸ Outer HTML**).

**Console messages.** Leave the console open and paste the test template again. Red and yellow lines that appear while pasting tell how the editor handled it: right-click into the console, choose **Save as…** (Firefox: **Export Visible Messages To ▸ File**) and send the file too.

The HTML contains what is in the editor; use the test template rather than real text, and look through the files before you send them. Send the files, screenshots and the service's official name, and confirm that you can test, by e-mail, or, with a GitHub account, attach them to a request on GitHub:

[:material-email-outline: Request by e-mail][mail-profile]{ .md-button .md-button--primary } [:fontawesome-brands-github: Request on GitHub](https://github.com/halatsWol/TextTemplateManager-v2/issues/new?template=paste_profile_request.yml){ .md-button }

[mail-profile]: mailto:contact@kmarflow.com?subject=TextTemplateManager%3A%20paste%20profile%20request&body=Service%20or%20app%20%28official%20name%29%3A%0D%0AVersion%20or%20edition%20%28if%20you%20know%20it%29%3A%0D%0ABrowser%20and%20version%3A%0D%0AI%20can%20test%20preview%20versions%20of%20the%20profile%20%28yes%20%2F%20no%29%3A%0D%0A%0D%0AWhat%20goes%20wrong%20when%20you%20paste%20today%3F%0D%0A%0D%0AWhat%20the%20editor%20can%27t%20do%20at%20all%20%28for%20example%20no%20panels%2C%20no%20sub%2Fsuperscript%29%3A%0D%0A%0D%0APlease%20attach%20pasted.txt%2C%20wanted.txt%2C%20the%20console%20messages%20and%20screenshots%3A%20https%3A%2F%2Fsoftware.kmarflow.com%2FTextTemplateManager-v2%2Fpaste-profiles%2F%23requesting-a-profile%0D%0A
