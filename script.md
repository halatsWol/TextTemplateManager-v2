# TextTemplateManager: end-user tutorial video (script draft)

## Production notes

- **Audience:** end users who just installed TextTemplateManager 2 from the Microsoft Store. No prior knowledge.
- **Length:** about 1,550 words of narration, roughly 10 minutes of speech at the pace of the r2 audio, about 12 minutes with the on-screen demos. 12 chapters, usable as YouTube chapters; the times in the headings are rough estimates.
- **Voice:** Chatterbox cloned from the Kokoro Heart and Sarah blend, rendered paragraph by paragraph, finished dry (finish2.py, room off), no watermark. After script changes, rebuild.py renders only the changed paragraphs; it needs the script version the old raw audio was made from (narration tests/script_r2.md belongs to the r2 audio).
- **Narration rules:** spoken name "Text Template Manager" (on screen and in subtitles always "TextTemplateManager"); hotkeys spelled out with commas ("Shift, plus Alt, plus Y"); no "for example:" before a trailing example; short sentences; menu paths spoken as "File, then Settings"; UI labels (buttons, menus, pages, options) and example values (names, shortcuts, tags) in double quotes, like "Add template" or "Thanks for your message"; keys (Shift, Alt, Enter) and feature names (Quick Paste) without quotes. The build strips the quotes before speech if they affect the voice.
- **Recording:** VM with a clean desktop, demo data only (never real templates), app in English, light theme, 1920x1080, window at a fixed size. Default Quick Paste hotkey is Shift+Alt+Y (AppSettings default); keep it for the recording.
- **Demo data:** folder *Customer replies* with *Thanks for your message* (single key T, multi key THX, tags support, reply; English and German), *Out of office* (single key O, multi key OOO), *Signature* (single key S, multi key SIG); folder *Code snippets* with *List running services* (code block). Synced folder *Team* with prefix TEAM and template *Release notes* (multi key REL, Info panel). Before recording, turn on Save for Team (it is off for every new source).
- **Target app for pasting:** an Outlook-style mail window or Word for formatted paste, Notepad for plain text.
- **Subtitles:** generate from the narration text, then fix the spelling of the product name.

---

## 1. Intro (0:00)

**Visuals:** Clip or sequence (mail reply before/after, Quick Paste over it), then a still of the main window.

**On screen:** Mail window, cursor in an empty reply. Quick Paste pops up, "Thanks for your message" pastes as formatted text. Cut to the TextTemplateManager main window.

**Narration:**

> Do you type the same replies, signatures, or snippets again and again? Text Template Manager keeps them in one place. With a single keystroke, it pastes them into any app, formatting included. In this video, you'll learn everything you need for daily work.

## 2. Install and first start (0:20)

**Visuals:** Stills: Store page, Start menu search, first-start dialog (only shown when version 1 data or a backup exists), tour offer.

**On screen:** Microsoft Store page, Get. Start menu search "ttm". First start dialog with its choices (needs version 1 data or an old backup on the VM), Start fresh. Tour offer, Later.

**Narration:**

> Get Text Template Manager from the Microsoft Store. Search for it in the Store app, and click "Get". No administrator rights are needed.
> To start it, open the Start menu and type "T T M".
> If you used version one on this PC, the first start offers to import your templates. If the app finds an earlier backup, you can restore that instead. Or choose "Start fresh", and begin with an empty list.
> The app then offers a guided tour. It's a good way to look around, and you can start it any time from the "Help" menu.

## 3. The main window (1:10)

**Visuals:** Still of the main window with zooms and highlights on tree, search box, toolbar, editor; drag and drop as a short clip or a two-frame sequence.

**On screen:** Main window with demo data. Highlight the tree, the search box, the toolbar above the tree, the editor on the right.

**Narration:**

> On the left, you see your templates, sorted into folders. Above them is a search box, and a small toolbar to add templates and folders, or to delete them.
> On the right, the editor shows the template you selected.
> Drag and drop moves templates and folders around, just like in File Explorer.

## 4. Your first template (1:35)

**Visuals:** Sequence: empty template, title typed, text typed, bold applied, Save button visible. Stills: toolbar with links, symbols, code block and Panel menu highlighted; date and time menu; the same template pasted with the real date; spelling suggestions.

**On screen:** Select the folder *Customer replies*, click the Add Template icon in the toolbar above the tree (tooltip "Add Template"); the new template gets a default name. Replace it in the Title field with "Thanks for your message". Type two short paragraphs, make "within one working day" bold. Show the Panel menu (Info, Note, Success, Warning, Error), then the Insert date / time menu and the placeholder it inserts. Right-click a misspelled word. Save button appears top right, click it.

**Narration:**

> Let's create a template. Select the folder "Customer replies", and click "Add template".
> Give it a short, clear name like "Thanks for your message".
> Now type the text. The editor works like a word processor, with all the common text formatting, like bold text, colors, lists, tables, and headings.
> The toolbar can also insert links, symbols, code blocks, and colored panels for important notes.
> Need today's date in the text? Use the date and time button in the toolbar. Every time you paste the template, it fills in the current date or time.
> Misspelled words are underlined. Right-click one to see suggestions.
> When you change something, a "Save" button appears in the top right corner. Click it, or press Control, plus S.
> If you'd rather save as you type, turn on "Autosave" in the settings.

## 5. Shortcuts and tags (2:40)

**Visuals:** Still of the fields below the editor, highlights per field, filled-in values as a sequence.

**On screen:** Below the editor: Single Key field, type T. Multi Key field, type THX. Tags field, type "support, reply". Save.

**Narration:**

> Below the editor, you can give the template its shortcuts.
> A single key is one letter or digit. Let's use "T", for thanks.
> A multi key is a short word made of letters and digits. Let's use "T H X".
> Tags are extra words for the search. Add "support", and "reply".
> You'll see in a moment how these shortcuts work.

## 6. Quick Paste (3:05)

**Visuals:** Sequences with key badges: Quick Paste open, after T, Alt + T H narrowing, search with a result, mail with the pasted text. Stills: preview highlighted, filter menu with Search template text.

**On screen:** Switch to the mail app, cursor in the reply. Press Shift+Alt+Y, Quick Paste opens. Press T, text appears in the mail. Reopen, hold Alt, type T H, list narrows, release Alt. Reopen, Tab (or Ctrl+F) into search, type "office", arrow down into the tree, Enter. Preview and filter button highlighted. Show Esc: from the search box back to the shortcuts, then closing.

**Narration:**

> Here's where Text Template Manager really helps. Switch to any app, and put the cursor where the text should go.
> Press Shift, plus Alt, plus Y. The Quick Paste window opens.
> Now press the single key "T". The template is pasted right where your cursor was.
> For a multi key, hold the Alt key and start typing. The list gets shorter with every letter. Let go of Alt, and the highlighted template is pasted.
> Don't remember the shortcut? Press Tab, or Control, plus F, to jump to the search box. Then type part of the name or a tag. Use the arrow keys to pick a template, and press Enter.
> The filter button next to the search box lets you search inside the text of your templates, too.
> The preview shows a template before you paste it. A double-click pastes it as well.
> Escape closes Quick Paste without pasting anything. From the search box, press it twice.
> You can change the Quick Paste hotkey in the settings, on the "General" page.

## 7. Paste modes and plain text (4:40)

**Visuals:** Stills: paste mode list open, Paste profiles page after Check now with the additional profiles, the list again with the downloaded profile added, Quick Paste with the plain-text mark, Paste As submenu, Copy As submenu in the main window; Notepad and mail results as stills.

**On screen:** Back in the main window, the template's Default paste mode list, open it (native modes: Auto, HTML, RTF, Markdown, Plaintext). Settings, Paste profiles: Check now, Download on an additional profile (HTML/Atlassian, or HTML/Xurrent while the app still installs HTML/Atlassian itself). The list again, now with that profile. Then Notepad and mail side by side: Quick Paste, Shift+minus, the plain-text mark in the bar, press T. Right-click a template in Quick Paste, Paste As submenu.

**Narration:**

> Every template has a default paste mode. It decides the format the template is pasted in.
> "Auto" is the right choice for most people. It picks the best format for the app you paste into.
> The other modes paste exactly one format: "HTML", "R T F", "Markdown", or "Plain text".
> Some apps need a format of their own. That's what additional paste profiles are for. "HTML Atlassian" is made for Jira, and "HTML Xurrent" for the Xurrent editor.
> You'll find them on the "Paste profiles" page in the settings. Click "Check now", and download the one you need. It then shows up in the same list as the paste modes.
> You can also import a profile from a colleague, or duplicate one to make your own.
> To paste without any formatting just this once, press Shift and the minus key in Quick Paste. The bar at the top marks plain text. Then press the shortcut as usual.
> Right-click a template for "Paste As", to choose any other format.
> You can copy a template without Quick Paste, too. Select it in the main window, and press Control, plus C. Or right-click it, and choose "Copy As", for another format.

## 8. Templates in several languages (6:20)

**Visuals:** Stills: language tabs with the star, a new tab without a language and its right-click menu, German tab, Multi Key list with the language, Translate menu with Add as language.

**On screen:** *Thanks for your message* with two language tabs, the star on English. Click +, right-click the new tab (the wrench in the toolbar, highlighted, opens the same menu), Change language, German. Click the German tab. In Quick Paste, Multi Key list shows "‹ English ›", press the right arrow, it switches to German. Briefly the Translate button and its menu.

**Narration:**

> If you write in more than one language, a template can hold each of them. Every language gets its own tab above the editor. Click the "+" button to add one.
> Then right-click the new tab, or click the wrench icon in the toolbar. Choose "Change language", and pick its language.
> A template with just one tab can always be pasted, even without a language specified. With more tabs, Quick Paste and the browser extension offer only those with a language set.
> The first tab, marked with a star, is the default. It's what your shortcuts paste.
> In Quick Paste, the left and right arrow keys choose another language for the highlighted template.
> The "Translate" button can even write the translation for you. Choose "Add as language", and it goes into a tab of its own.
> The translation runs right on your PC, so your text never leaves it. Download the languages you need once, on the "Translation" page in the settings.
> This feature is still experimental, so always read a translation before you use it.

## 9. Sharing templates with your team (7:30)

**Visuals:** Stills: Sync page, save dialog, the new row with Save highlighted, the question after double-clicking a shared file, the tree with the badge, Quick Paste filtered by the prefix.

**On screen:** File, Settings, Sync tab. Click Create, save dialog in a OneDrive folder, name "Team". Row appears: Active on, Save off, Name; tick Save, type the prefix TEAM. Top of the page: Shortcut prefix separator (-, ., none) and Suffix instead of prefix. Back in the tree, the Team folder pinned at the top with its badge. Quick Paste: Alt, T E A M, the list shows the team templates (TEAM-REL). Optionally a still with the suffix on (REL-TEAM).

**Narration:**

> Templates can be shared with your team, or between your own computers.
> Open "File", then "Settings", and go to the "Sync" page.
> Click "Create" to make a new shared file, for example in a OneDrive folder or on a shared drive. To join a file a colleague made, click "Add" instead.
> A new shared folder is read-only at first. Tick "Save" if you want to add or change templates in it. Leave it off if you only want to use them.
> There's an even quicker way to join. Double-click the shared file in File Explorer, and confirm with "Link".
> The shared file shows up as a folder at the top of your tree, marked with a small badge. Changes from others appear on their own, without restarting.
> Give the folder a prefix, like "TEAM". It goes in front of the folder's multi keys, so "R E L" becomes "TEAM dash R E L". In Quick Paste, typing the prefix first shows only the team's templates.
> At the top of the page, choose the separator between prefix and shortcut: a dash, a dot, or none at all. If you'd rather type the shortcut first, turn on "Suffix instead of prefix". It then goes at the end, as in "R E L dash TEAM".

## 10. Backups, export, and moving to another PC (9:10)

**Visuals:** Stills: Backups page, selected backup with its checkboxes, Restore from file button; File menu with Import and Export.

**On screen:** Settings, Backups tab, the list of backups. Point at Open backups folder and Export backup. Select a backup, the checkboxes, Restore button (don't click; a restore restarts the app). Restore from file. File menu, Export and Import.

**Narration:**

> Text Template Manager backs up your templates on its own. Backups are made after your changes, every two hours, and once a day.
> They're stored in your Documents folder, so they stay even if you remove the app.
> To go back to an earlier state, open the "Backups" page in the settings, select a backup, choose what to restore, and click "Restore".
> Moving to a new PC? Click "Export backup" on the old one, and "Restore from file" on the new one.
> To pass on just a few templates, select them, and use "File", then "Export". With "File", then "Import", such a file is added to your own templates.

## 11. The browser extension (10:00)

**Visuals:** Stills: Integrations page with the token; extension settings with Test connection; right-click menu with a template in two languages; web page before/after paste; selection being saved.

**On screen:** Settings, Integrations, turn on Enable browser connector, the token appears, click Copy. Browser: TTM Connect extension settings, paste the token, Test connection, Save. On a web page, right-click a text field, the extension's menu with the templates, paste one; the submenu of Thanks for your message with English and German; then select text on a page, Create template from selection and Save selection as language of….

**Narration:**

> Work a lot in the browser? The TTM Connect extension is available for Chrome, Edge, and Firefox.
> In the settings, on the "Integrations" page, turn on "Enable browser connector". Copy the token it shows, and paste it into the extension's settings. Click "Test connection" to check it, and then "Save".
> Quick Paste works in the browser too. The extension adds your templates to the browser's right-click menu, so you can paste them straight into a text field. That helps on pages where the text field loses its cursor when Quick Paste opens.
> If a template has several languages, you pick the one you want right in that menu.
> You can also select text on a page, and save it as a new template, or as another language of a template you already have.

## 12. Always at hand, and where to get help (11:05)

**Visuals:** Stills: tray menu, Update ready notice, language list on the General page, quick help open, Help menu (menu picture), Support page, end card.

**On screen:** Close the main window with X. Tray icon, double-click, then its right-click menu. Update ready notice with Restart to update. Settings, General: App language. The quick help button at the top right. Help menu: Open Manual, Start guided tour, Go to website. Settings, Support. End card with Store link and website.

**Narration:**

> Closing the window doesn't quit the app. It keeps running in the system tray, so Quick Paste is always ready. To quit, use "File", then "Exit", or the tray icon.
> Double-click the tray icon to open the window again.
> Text Template Manager starts with Windows, so your templates are there right after you sign in.
> Updates come from the Microsoft Store, and download on their own. When one is ready, click "Restart to update".
> You can use the app in six languages. Choose yours in the settings, on the "General" page.
> For a quick reminder, click the question mark button. You'll find one in the main window, and one in Quick Paste.
> Need more? The "Help" menu opens the manual, starts the guided tour again, and takes you to the website with answers to common questions.
> If something doesn't work, open the "Support" page in the settings. There, you can report a problem, and export the logs that go with it.
> That's it. Happy pasting!

---

## Open points before recording

- Check every on-screen step on the release that will be recorded (menus, button names, tab names); the tour and the manual are the reference.
- Chapters 8, 9 and 11 stay in the one video (decided 2026-12-15).
- How the video is built and kept up to date: see production-plan.md.
- Mail target app for the demo: needs a demo account or an offline compose window, no real mailbox on screen.
- Chapter 11 shows a web page: use a neutral test page, no real service.
- Left to the manual on purpose: strict search, connector port and new token, missing sync files, language packs for offline PCs, idle updates, shortcut conflicts, Remote Desktop, admin topics.
- Spelling suggestions depend on the languages set up in Windows: check them on the recording VM.
- HTML/Atlassian is an additional paste profile, not a native mode; that the app installs it itself is only for now. Never narrate it as part of the app. Check at recording time whether it still shows in the list on a fresh install.
