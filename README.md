<p align="center">
  <img src="assets/icons/AppIcon.png" width="128" alt="Activity Logger icon">
</p>

<h1 align="center">Activity Logger</h1>

<p align="center">
  See where your time goes: a private activity log for <b>macOS</b> and <b>Windows</b>, with a live dashboard.<br>
  Everything stays on your computer.
</p>

<p align="center">
  <a href="https://github.com/Gabriel-Popaa/Mahdi-Activity-logger/releases/latest/download/ActivityLogger-Setup-x64.exe"><b>⬇ Download for Windows</b></a>
  &nbsp;·&nbsp;
  <a href="https://github.com/Gabriel-Popaa/Mahdi-Activity-logger/releases/latest/download/ActivityLogger-macOS-AppleSilicon.dmg"><b>⬇ Download for Mac (Apple Silicon)</b></a>
  &nbsp;·&nbsp;
  <a href="https://github.com/Gabriel-Popaa/Mahdi-Activity-logger/releases/latest/download/ActivityLogger-macOS-Intel.dmg"><b>⬇ Download for Mac (Intel)</b></a>
</p>

<p align="center">
  <a href="https://github.com/Gabriel-Popaa/Mahdi-Activity-logger/actions/workflows/ci.yml"><img src="https://github.com/Gabriel-Popaa/Mahdi-Activity-logger/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
  <a href="https://github.com/Gabriel-Popaa/Mahdi-Activity-logger/actions/workflows/windows.yml"><img src="https://github.com/Gabriel-Popaa/Mahdi-Activity-logger/actions/workflows/windows.yml/badge.svg" alt="Windows"></a>
  <a href="https://github.com/Gabriel-Popaa/Mahdi-Activity-logger/actions/workflows/agent-macos.yml"><img src="https://github.com/Gabriel-Popaa/Mahdi-Activity-logger/actions/workflows/agent-macos.yml/badge.svg" alt="macOS"></a>
  <a href="https://github.com/Gabriel-Popaa/Mahdi-Activity-logger/releases/latest"><img src="https://img.shields.io/github/v/release/Gabriel-Popaa/Mahdi-Activity-logger?label=latest" alt="Latest release"></a>
</p>

---

## Contents

- [Download and install](#download-and-install)
  - [Windows](#windows)
  - [macOS](#macos)
- [Using it](#using-it)
- [How it works](#how-it-works)
- [What gets recorded (and what never does)](#what-gets-recorded)
- [Configuration](#configuration)
- [Where your data lives](#where-your-data-lives)
- [Update and uninstall](#update-and-uninstall)
- [Troubleshooting](#troubleshooting)
- [For developers](#for-developers)
- [Roadmap: production and multiple users](#roadmap-production-and-multiple-users)

---

## Download and install

| Your computer | Download | Size |
|---|---|---|
| **Windows 10 / 11** (64-bit) | [**ActivityLogger-Setup-x64.exe**](https://github.com/Gabriel-Popaa/Mahdi-Activity-logger/releases/latest/download/ActivityLogger-Setup-x64.exe) | ~67 MB |
| **Mac with Apple Silicon** (M1, M2, M3, M4…) | [**ActivityLogger-macOS-AppleSilicon.dmg**](https://github.com/Gabriel-Popaa/Mahdi-Activity-logger/releases/latest/download/ActivityLogger-macOS-AppleSilicon.dmg) | ~47 MB |
| **Mac with Intel** | [**ActivityLogger-macOS-Intel.dmg**](https://github.com/Gabriel-Popaa/Mahdi-Activity-logger/releases/latest/download/ActivityLogger-macOS-Intel.dmg) | ~50 MB |

Each download contains **everything**. You don't need to install .NET, Node.js or anything else. Older versions are on the [Releases page](https://github.com/Gabriel-Popaa/Mahdi-Activity-logger/releases).

> Not sure which Mac you have? Click the Apple menu  → **About This Mac**. "Chip: Apple M…" means Apple Silicon; "Processor: Intel" means Intel.

### Windows

1. Download **ActivityLogger-Setup-x64.exe** and double-click it.
2. **If you see "Windows protected your PC":** click **More info → Run anyway**. Windows shows this for apps that aren't code-signed yet.
3. Follow the setup wizard: **Next → Install → Finish**. No administrator rights are needed. You can choose whether Activity Logger **starts when you sign in** (on by default) and whether to add a desktop shortcut.
4. When setup finishes, Activity Logger starts. Its icon appears in the **system tray**, at the bottom right; it may be under the **^** arrow.
5. **Double-click the tray icon**, or open **http://localhost:5080**, to see your live dashboard.

You'll also find **Activity Logger** and **Activity Logger Dashboard** in the Start menu.

### macOS

1. Download the **.dmg** for your Mac and open it.
2. **Drag "Activity Logger" onto the "Applications" folder** in the window that opens. Then eject the disk image.
3. Open **Activity Logger** from Applications, Launchpad or Spotlight.
4. **If macOS says it "can't verify" the app** (the app isn't notarized by Apple yet):
   open **System Settings → Privacy & Security**, scroll down to *"Activity Logger was blocked…"*, click **Open Anyway**, and confirm. You only need to do this once.
5. The **Activity Logger window** appears: allow **Accessibility** when asked, or click **Grant Accessibility Access…**. Then turn on **Activity Logger** in *System Settings → Privacy & Security → Accessibility*. This is needed for window titles and keystroke counts; everything else works without it.
6. Turn on **Launch at login** in the window, then click **Open Dashboard**. The dashboard is at **http://localhost:5080**.

The app lives in the **menu bar** (●). On MacBooks with a notch, a full menu bar can hide the icon behind the notch. Just **open Activity Logger again** (Spotlight: ⌘-Space, type *Activity Logger*) to bring its window back.

---

## Using it

**The app window (macOS) and tray menu (Windows)** show:

- whether it's **Recording** or **Paused**, and the app you're using right now
- **Events today**, and whether recording is in sync with the local database
- **Pause / Resume Recording**: stops and restarts recording (pause and resume are themselves recorded)
- **Open Dashboard**, **Show Data Folder**, and **Launch at login** / **Start with Windows**
- **Quit**: stops recording and closes the dashboard until you open the app again

**The dashboard** (http://localhost:5080) updates live:

- **Status:** Active, Idle, Locked, Asleep or Paused
- **Current app:** the app in front and its window title, with a live timer
- **Tracked today:** total time in apps today, plus how many apps you used
- **Events today:** how many events were recorded, plus how many were file changes
- **Top apps today:** time per app
- **Activity by hour:** when you were active
- **Live feed:** every event as it happens. Filter by category (Apps, Windows, Files, Input, Clipboard, System), search by app, title or path, or pause the feed to read it
- **Live / Reconnecting / Offline** at the top right shows the connection to the app

---

## How it works

```mermaid
flowchart LR
    subgraph App["Activity Logger (one app on your Mac or PC)"]
        direction LR
        A["Agent<br/>menu bar / tray"] -->|"1. write"| Q[("agent.db<br/>local queue")]
        Q -->|"2. upload every 2 s"| API["Local API<br/>localhost:5080"]
        API -->|"3. store"| DB[("activity.db")]
        API -->|"4. push live<br/>(SignalR)"| WEB["Dashboard<br/>(served by the API)"]
    end
    You(("You, in a browser")) -->|http://localhost:5080| WEB
```

1. **The agent watches the operating system.** It listens for app switches, launches, sleep and wake, lock and unlock, and file changes. It checks every few seconds for things that have no notification: the window title and idle time. Each observation becomes an **event**, for example `app_activated Safari`. All event types are listed in [docs/events.md](docs/events.md).
2. **Events are saved locally first** in the agent's own SQLite database (`agent.db`), so nothing is lost if the API is restarting.
3. **Every 2 seconds the agent uploads** new events to the **local API**. The agent starts the API itself, and the API ships inside the app. Each event has a unique ID, so retried uploads never create duplicates.
4. **The API stores** events in `activity.db` (SQLite) and **pushes them live** to the dashboard over SignalR. It also **serves the dashboard** itself, so everything runs on one address, `http://localhost:5080`, and only accepts connections from this computer.

**App time** is measured from the moment an app comes to the front until you switch away, go idle (2 minutes without input), lock the screen or sleep. Details: [docs/events.md](docs/events.md#how-app-time-app_session-is-calculated).

**What's inside the download**

| | macOS (`.dmg`) | Windows (`.exe` installer) |
|---|---|---|
| Agent | Swift app: `Activity Logger.app` | .NET tray app: `ActivityLogger.exe` |
| API + dashboard | `Activity Logger.app/Contents/Resources/api/`: ASP.NET Core, self-contained, dashboard in `wwwroot/` | `…\Programs\ActivityLogger\api\`: same |
| Start at login | *Launch at login* in the app (`SMAppService`) | setup option / tray menu (`HKCU\…\Run`) |

## What gets recorded

| | Recorded | Permission needed |
|---|---|---|
| Apps | switching, launching and quitting apps; time spent in each app | none |
| Windows | title of the focused window (e.g. `README.md — Visual Studio Code`) | **macOS:** Accessibility. **Windows:** none |
| Files | created, modified, deleted and renamed files in **Desktop, Documents, Downloads** | none (macOS may ask once per folder) |
| Input | **counts** of keystrokes, clicks and scrolls per minute | **macOS:** Accessibility (keystroke counts). **Windows:** none |
| Clipboard | that something was copied, and its **kind** (text, image, file, url) | none |
| Presence | idle, lock/unlock, sleep/wake, user switching | none |

**Never recorded:** which keys you pressed, what you copied, screenshots, or page contents. Copies that password managers mark as private are skipped, and window titles of password managers are not read. Data never leaves your computer. Details: [docs/events.md](docs/events.md#what-is-never-recorded).

> If you install this on other people's computers, tell them clearly what is recorded and get their consent. In many places, monitoring someone without their knowledge is illegal.

---

## Configuration

Defaults work out of the box.

**macOS:** settings are stored with `defaults`. Quit and reopen the app afterwards.
```bash
defaults write com.activitylogger.agent idleThresholdSeconds -float 300
defaults write com.activitylogger.agent watchedFolders -array ~/Desktop ~/Documents ~/Projects
defaults write com.activitylogger.agent apiURL "http://localhost:5080"
```

**Windows:** create `%LOCALAPPDATA%\ActivityLogger\agent-settings.json` (every key is optional). Restart the app afterwards.
```json
{
  "idleThresholdSeconds": 300,
  "watchedFolders": ["C:\\Users\\me\\Desktop", "D:\\Projects"],
  "apiUrl": "http://localhost:5080"
}
```

If `apiUrl` points at another server (e.g. a future production backend), the app doesn't start its local API and sends events there instead.

## Where your data lives

| | macOS | Windows |
|---|---|---|
| Recorded events | `~/Library/Application Support/ActivityLogger/activity.db` | `%LOCALAPPDATA%\ActivityLogger\activity.db` |
| Agent queue | `~/Library/Application Support/ActivityLogger/agent.db` | `%LOCALAPPDATA%\ActivityLogger\agent.db` |
| Logs | `~/Library/Logs/ActivityLogger/` | `%LOCALAPPDATA%\ActivityLogger\logs\` |
| App | `/Applications/Activity Logger.app` | `%LOCALAPPDATA%\Programs\ActivityLogger\` |

Both databases are plain SQLite: open them with any SQLite tool (DB Browser for SQLite, `sqlite3`, …).

## Update and uninstall

**Update:** download the latest version and install it over the old one, the same way as the first time. Your data is kept, and database changes are applied automatically.

**Uninstall on Windows:** *Settings → Apps → Installed apps → Activity Logger → Uninstall*. It asks whether to delete your recorded data too.

**Uninstall on macOS:** quit Activity Logger (open it → **Quit**) and drag it from Applications to the Trash. To delete your data too, delete `~/Library/Application Support/ActivityLogger`.

---

## Troubleshooting

| Problem | Fix |
|---|---|
| **macOS: "Activity Logger can't be opened" / "can't verify"** | System Settings → Privacy & Security → **Open Anyway** (see [macOS install](#macos), step 4). |
| **Windows: "Windows protected your PC"** | Click **More info → Run anyway**. |
| **macOS: nothing seems to happen when I open it / no ● in the menu bar** | It's running, but the icon is hidden behind the notch because the menu bar is full. Open the app again (Spotlight) to show its window. Quitting a few menu bar apps makes room for the icon. |
| **Windows: can't find the icon** | Click the **^** next to the clock. To keep it visible: Settings → Personalization → Taskbar → Other system tray icons. |
| **No window titles or keystroke counts (macOS)** | Accessibility isn't granted. Turn **Activity Logger** on in System Settings → Privacy & Security → Accessibility (turn it off and on after an update). |
| **Dashboard says "Cannot reach the Activity Logger API"** | Make sure the app is running (open it). The dashboard only works while the app runs. Logs: see [Where your data lives](#where-your-data-lives) (`api.log`). |
| **Port 5080 is already used by another program** | Set another port: macOS `defaults write com.activitylogger.agent apiURL "http://localhost:5090"`; Windows `"apiUrl": "http://localhost:5090"` in agent-settings.json. Then reopen the app and use that port in the browser. |
| **No file events** | Only Desktop, Documents and Downloads are watched by default. Hidden and temporary files, `node_modules` and `.git` are ignored on purpose. |

---

## For developers

### Repository layout

```
apps/
  agent-macos/     Swift menu bar agent (Swift Package → bundled into a .app)
  agent-windows/   C# WinForms tray agent (.NET 10)
  api/             ASP.NET Core 10 minimal API, EF Core (SQLite) + migrations, SignalR, serves the dashboard
  web/             Next.js 16 dashboard (static export)
packages/
  contracts/       shared C# contracts: upload format + event type names
installer/windows/ Inno Setup script for the Windows installer
scripts/
  macos/           build-app.sh · build-dmg.sh · install.sh · uninstall.sh
  windows/         build-installer.ps1 · install.ps1 · uninstall.ps1
assets/icons/      app icon (.ico for Windows; the macOS .icns is in apps/agent-macos/Resources)
docs/events.md     event reference
```

### Run it in development

```bash
npm install          # once, at the repo root (npm workspaces)
npm run dev          # API on :5080 + dashboard with hot reload on :3000
```
Then run an agent against it. It sees that the API is already running and leaves it alone:
```bash
./scripts/macos/build-app.sh && open "dist/macos-$(uname -m)/Activity Logger.app"          # macOS
```
```powershell
dotnet run --project apps/agent-windows                                                    # Windows
```

Requirements: .NET 10 SDK, Node.js 20+, Xcode Command Line Tools (macOS), Inno Setup 6 (Windows installer only: `winget install JRSoftware.InnoSetup`).

### Build the downloads yourself

| | Command | Output |
|---|---|---|
| macOS DMG | `./scripts/macos/build-dmg.sh` (`ARCH=x86_64` for Intel) | `dist/ActivityLogger-macOS-AppleSilicon.dmg` |
| Windows installer | `powershell -ExecutionPolicy Bypass -File scripts\windows\build-installer.ps1` | `dist\ActivityLogger-Setup-x64.exe` |
| Build and install from source | `./scripts/macos/install.sh`, or `scripts\windows\install.ps1` | installed app |

### Publish a release

```bash
git tag v0.3.0 && git push origin v0.3.0
```
The [Release workflow](.github/workflows/release.yml) builds the Windows installer and both macOS DMGs, then publishes them as a GitHub Release. The download links at the top of this README always point to the **latest** release.

**Code signing (recommended before sharing widely):** without signing, users see the SmartScreen and Gatekeeper warnings described above.
- **macOS:** an Apple Developer ID certificate. Build with `CODESIGN_IDENTITY="Developer ID Application: …"` (the hardened runtime and entitlements are already set up), then notarize with `xcrun notarytool`.
- **Windows:** sign `ActivityLogger-Setup-x64.exe` with a code-signing certificate (`signtool`).

### CI

- `ci.yml`: lints and builds the dashboard, and builds all .NET projects
- `windows.yml`: builds the installer, installs it silently, starts the app, checks events and the dashboard end to end, then uninstalls
- `agent-macos.yml`: builds the DMG, and checks that the bundled API starts and serves the dashboard
- `release.yml`: on version tags, builds all downloads and publishes the GitHub Release

### API

| Method | Path | |
|---|---|---|
| `GET` | `/` | Dashboard |
| `POST` | `/api/events` | Batch upload (`X-Api-Key` header), deduplicated by event ID. Format: [docs/events.md](docs/events.md#upload-format) |
| `GET` | `/api/events?from&to&type&app&deviceId&q&beforeId&limit` | Events, newest first |
| `GET` | `/api/stats?from&to&deviceId` | Counts by type, time per app, events per hour |
| `GET` | `/api/devices` | Devices that reported (name, user, platform, version) |
| `GET` | `/api/health` | Liveness |
| SignalR | `/hubs/activity` | Server → client messages: `events` and `device` |

## Roadmap: production and multiple users

Every event already carries a **device ID, user name and platform**. The dashboard can filter by device, the agents' API address is a setting, and the database uses EF Core migrations. Moving to a hosted backend therefore needs:

1. **PostgreSQL** in production, keeping SQLite for the local app.
2. **Device enrollment** (a token per device) and **sign-in** for the dashboard (organizations, users, roles).
3. **HTTPS**, and a SignalR backplane (Redis or Azure SignalR) to run several API instances.
4. Retention policies and data export.
5. **Signed and notarized** downloads.
6. A clear **notice and consent** flow for people being monitored.
