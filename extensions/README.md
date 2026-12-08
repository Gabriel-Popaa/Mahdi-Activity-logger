# Activity Logger extensions

These are **optional, opt-in** add-ons that record a bit more of what you do, to your **local** Activity Logger (http://localhost:5080). They send data only to your own computer. The main app must be running.

## Browser extension (Chrome, Edge, Brave, Opera)

Records the **URL and title** of the page you're looking at — never page contents or form data.

1. Open `chrome://extensions` (or `edge://extensions`).
2. Turn on **Developer mode** (top-right).
3. Click **Load unpacked** and choose the `extensions/browser` folder.
4. Done. Click the toolbar icon to pause/resume.

To record in Incognito, enable "Allow in Incognito" on the extension's details page (off by default).

### Firefox
Firefox uses the same files. Go to `about:debugging` → **This Firefox** → **Load Temporary Add-on** and pick `extensions/browser/manifest.json`. (Temporary add-ons are removed when Firefox restarts; a signed build is on the roadmap.)

## VS Code extension

Records the **file name, language and project** you're editing — never the file contents or what you type.

1. Copy the `extensions/vscode` folder into your VS Code extensions directory:
   - macOS / Linux: `~/.vscode/extensions/activity-logger-vscode`
   - Windows: `%USERPROFILE%\.vscode\extensions\activity-logger-vscode`
2. Restart VS Code.
3. Toggle it or set options in Settings → search "Activity Logger" (`activityLogger.enabled`, `activityLogger.recordFilePaths`).

The integrated terminal is already covered by the shell integration (see the app's **Data Sources → Install Terminal Integration**), so terminal commands you run inside VS Code are recorded too.

## Turning it off
- Browser: remove the extension, or use the toolbar pause button.
- VS Code: set `activityLogger.enabled` to false, or remove the folder.
- You can also disable all extension input from the app: **Data Sources → Browser & VS Code**.
