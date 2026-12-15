## TextTemplateManager {{VERSION}}

A hotkey-driven text-template paste tool for Windows: organize reusable snippets in folders, give them shortcuts, and paste them into any application from a global Quick Paste window.

### Install

Get **TextTemplateManager** from the [Microsoft Store](https://apps.microsoft.com/detail/9NMBSZLLLN6V). The Store installs and updates it; no administrator rights are needed. In a company it can also be deployed with winget or Intune (see the Administrator & Deployment Guide below).

Coming from TextTemplateManager 1: your templates and settings are backed up at the first start and imported in one step if you choose so; version 1's data folder is left as it was.

> **Note — Remote Desktop (RDP):** If TextTemplateManager runs on both your local computer and a remote computer you connect to over RDP, the global Quick Paste hotkey always opens Quick Paste on the **local** computer — Windows delivers a registered global hotkey locally, so it never reaches the remote session. Give each machine a **different** Quick Paste hotkey, or run only one instance, to avoid the clash.

### What's new in this release

#### New

- **Paste profiles:** every paste mode is now a paste profile, and there can be more than the ones built in. **Settings ▸ Paste profiles** lists them, and templates and Quick Paste pick a profile just like a paste mode. Official profiles for particular editors come with the app or from the website; the daily check for new profiles and their updates is off until you turn it on there.
- **HTML/Atlassian:** HTML/Jira is now called HTML/Atlassian, the official profile for the Atlassian editors such as Jira Cloud. Templates set to HTML/Jira keep it.
- **HTML/Xurrent:** a new official profile for the Xurrent editor, to download in **Settings ▸ Paste profiles**: blank lines stay, panels become tables with their symbol.
- **Your own profiles:** import a `.ttmprofile` file from a colleague, or simply open it; export any profile to pass it on, or **Duplicate…** an official one to change it. **Export starter profile** gives you a start for Plaintext, Markdown, HTML, RTF or a composite of several formats. The paste profiles page on the website explains how, and how to request a profile for an editor none fits yet.
- **Auto text format:** **Settings ▸ General ▸ Auto: text format** chooses whether Auto puts plain text or Markdown next to HTML and RTF.
- **Missing profiles:** a template whose profile isn't installed on this PC, for example from a synced file, pastes with its fallback (Plaintext, Markdown, RTF or HTML) and shows a badge. Older versions of TextTemplateManager paste it in its old paste mode.
- **Browser extension:** TTM-Connect 1.3 lists the paste profiles and pastes with them. Older versions of the extension keep working with the paste modes.
- **Default app:** **Settings ▸ Integrations ▸ Set as default app…** opens Windows Default apps at TextTemplateManager, to choose it again for `.ttmdata` and `.ttmprofile` files.

#### Improved

- **Editor:** the Format, Panel and alignment menus mark what the cursor is in, and the Format button now shows H₁.
- **Windows App SDK 2.7:** TextTemplateManager now runs on the newest Windows App SDK.

#### Fixed

- **Markdown lists:** a list item's later paragraphs no longer run into its first one, and sub-items under numbered steps line up with the step's text.
- **RTF lists:** an item's text is now on the line of its bullet instead of below it, for example in Word and Outlook.

{{CHANGELOG}}

### Uninstall / reset

In Windows **Settings ▸ Apps ▸ Installed apps ▸ TextTemplateManager ▸ …**: **Advanced options** offers **Reset** (deletes the app's data) and **Repair**; **Uninstall** removes the app and its data. With PowerShell:

    Get-AppxPackage *TextTemplateManager* | Remove-AppxPackage

The backups in `Documents\TextTemplateManager\Backups` stay; delete them by hand if you no longer need them.

### Browser extension

Pair TextTemplateManager with the companion **TTM-Connect** extension to list and paste your templates from your browser:

- [Chrome Web Store](https://chrome.google.com/webstore/detail/jclopjpjdldbknjdhmjldehlkgbihlmi)
- [Microsoft Edge Add-ons](https://microsoftedge.microsoft.com/addons/detail/ttm-connect/fbpmhopmnaoedcnbegdkpfblekhaindm)
- [Firefox Add-ons](https://addons.mozilla.org/addon/ttm-connect/)

---

Full documentation is available in the app under **Help ▸ Open Manual**, or download **`TextTemplateManager-Manual.pdf`** from the assets below; deployment, updates under company policies and removal are in **`TextTemplateManager-AdminManual.pdf`**.
Website, help and problem reports: https://software.kmarflow.com/TextTemplateManager-v2/ · Source: https://github.com/halatsWol/TextTemplateManager-v2
