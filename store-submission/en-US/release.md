## TextTemplateManager {{VERSION}}

A hotkey-driven text-template paste tool for Windows: organize reusable snippets in folders, give them shortcuts, and paste them into any application from a global Quick Paste window.

### Install

Get **TextTemplateManager** from the [Microsoft Store](https://apps.microsoft.com/detail/9NMBSZLLLN6V). The Store installs and updates it; no administrator rights are needed. In a company it can also be deployed with winget or Intune (see the Administrator & Deployment Guide below).

Coming from TextTemplateManager 1: your templates and settings are backed up at the first start and imported in one step if you choose so; version 1's data folder is left as it was.

> **Note — Remote Desktop (RDP):** If TextTemplateManager runs on both your local computer and a remote computer you connect to over RDP, the global Quick Paste hotkey always opens Quick Paste on the **local** computer — Windows delivers a registered global hotkey locally, so it never reaches the remote session. Give each machine a **different** Quick Paste hotkey, or run only one instance, to avoid the clash.

### What's new in this release

#### New

- **Shortcut suffix for synced folders:** turn on **Suffix instead of prefix** in **Settings ▸ Sync** to put a synced folder's text after the multi-key shortcut (`MSG-AND`) instead of before it (`AND-MSG`): you type the shortcut first and pick the folder last. It applies to all synced folders.
- **Paste mode per synced folder:** in **Settings ▸ Sync** each synced folder can have its own paste mode for templates newly created in it; **App default** takes the one from **Settings ▸ General**. Templates already in the folder keep theirs.

#### Improved

- **Plain text in Quick Paste:** **Shift + -** (`_`) now switches plain text on and off, with or without **Alt**, before or after typing a shortcut; the bar at the top shows when it is on. Single keys, multi-key shortcuts, **Enter**, a double-click and **Paste** follow it; **Paste As** keeps the format you pick. Before, it only worked at the end of a multi-key entry with **Alt** held.
- **Settings ▸ Sync:** the file location can be selected and copied, and when it is too long for its field it scrolls to the end while you hover over it. The columns take less room.

#### Fixed

- **Settings ▸ Sync:** **Tab** now reaches every row and stays inside Settings.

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
