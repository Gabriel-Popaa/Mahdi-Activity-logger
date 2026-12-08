# Activity Logger

[![CI](https://github.com/Gabriel-Popaa/Mahdi-Activity-logger/actions/workflows/ci.yml/badge.svg)](https://github.com/Gabriel-Popaa/Mahdi-Activity-logger/actions/workflows/ci.yml)
[![Windows](https://github.com/Gabriel-Popaa/Mahdi-Activity-logger/actions/workflows/windows.yml/badge.svg)](https://github.com/Gabriel-Popaa/Mahdi-Activity-logger/actions/workflows/windows.yml)
[![macOS agent](https://github.com/Gabriel-Popaa/Mahdi-Activity-logger/actions/workflows/agent-macos.yml/badge.svg)](https://github.com/Gabriel-Popaa/Mahdi-Activity-logger/actions/workflows/agent-macos.yml)

Activity Logger records what you do on your computer (which apps you use and for how long, window titles, file changes, idle time, lock and sleep) into a **local database**. A web dashboard shows the activity **live**.

- **macOS agent:** native Swift menu bar app
- **Windows agent:** native .NET tray app
- **Backend:** ASP.NET Core 10 + EF Core + SQLite, with SignalR for live updates
- **Dashboard:** Next.js 16 + Tailwind

Everything runs on your own machine (`localhost`). Nothing is sent anywhere else.

---

## Contents

- [How it works](#how-it-works)
- [What gets recorded (and what never does)](#what-gets-recorded)
- [Install on macOS](#install-on-macos)
- [Install on Windows](#install-on-windows)
- [Using it](#using-it)
- [Configuration](#configuration)
- [Where your data lives](#where-your-data-lives)
- [Update, uninstall](#update-and-uninstall)
- [Troubleshooting](#troubleshooting)
- [Development](#development)
- [Repository layout](#repository-layout)
- [API](#api)
- [Roadmap: production and multiple users](#roadmap-production-and-multiple-users)

---

## How it works

```mermaid
flowchart LR
    subgraph Device["Your Mac or PC"]
        direction LR
        A["Agent<br/>(menu bar / tray app)"] -->|"1. write"| Q[("agent.db<br/>local queue")]
        Q -->|"2. upload in batches<br/>every 2 s"| API["ASP.NET Core API<br/>localhost:5080"]
        API -->|"3. store"| DB[("activity.db<br/>SQLite")]
        API -->|"4. push (SignalR)"| WEB["Next.js dashboard<br/>localhost:3000"]
        WEB -->|"history & stats (REST)"| API
    end
    Browser(("You")) --> WEB
```

1. **The agent watches the operating system.** Each platform's agent listens to OS notifications (app switches, sleep and wake, lock and unlock, file-system events) and polls for the few things that have no notification (window title, idle time). Every observation becomes an **event**, for example `app_activated Safari`. The full list is in [docs/events.md](docs/events.md).
2. **Events are saved locally first.** Each event is written to the agent's own SQLite database (`agent.db`) before anything else happens. If the API is stopped, nothing is lost: events wait in the queue.
3. **The agent uploads in batches.** Every 2 seconds it sends events that haven't been uploaded yet to `POST /api/events`, then marks them uploaded. Every event has a unique ID, so if an upload is retried the API ignores the duplicates.
4. **The API stores and broadcasts.** The ASP.NET Core API saves events to `activity.db` (SQLite via EF Core), and immediately pushes them over **SignalR** to every open dashboard.
5. **The dashboard shows it live.** The Next.js page loads history and today's stats over REST, then adds new events as they arrive. Stats refresh a couple of seconds after new activity.

**App time** is measured by the agent: a session starts when an app comes to the front and ends when you switch away, go idle, lock the screen or put the machine to sleep. Each ended session becomes an `app_session` event with its duration ([details](docs/events.md#how-app-time-app_session-is-calculated)).

**Keeping it running** works differently on each platform:

| | macOS | Windows |
|---|---|---|
| Agent starts at login | *Launch at Login* (menu bar) → `SMAppService` | *Start with Windows* (tray) → `HKCU\…\Run` |
| API and dashboard | two **LaunchAgents** (`com.activitylogger.api` / `.web`), restarted by `launchd` if they crash | started and supervised by the **tray agent** (from `services.json`), restarted if they exit |

The macOS agent is written in Swift. The Windows agent is written in C# and shares the upload format and event names with the API through [`packages/contracts`](packages/contracts).

## What gets recorded

| | Recorded | Permission needed |
|---|---|---|
| Apps | switching, launching and quitting apps; time spent in each app | none |
| Windows | title of the focused window (e.g. `README.md — Visual Studio Code`) | **macOS:** Accessibility. **Windows:** none |
| Files | created, modified, deleted and renamed files in **Desktop, Documents, Downloads** | none (macOS may ask once per folder) |
| Input | **counts** of keystrokes, clicks and scrolls per minute | **macOS:** Accessibility (keystroke counts). **Windows:** none |
| Clipboard | that something was copied, and its **kind** (text, image, file, url) | none |
| Presence | idle (no input for 2 minutes), lock/unlock, sleep/wake, user switching | none |

**Never recorded:** which keys you pressed, clipboard contents, screenshots, or page contents. Copies that password managers mark as private are skipped, and window titles of password managers are not read. Recording can be paused from the menu bar or tray at any time. See [docs/events.md](docs/events.md#what-is-never-recorded).

> If you deploy this to other people's computers, tell them clearly what is recorded and get their consent. In many places, monitoring someone without their knowledge is illegal.

---

## Install on macOS

**Requirements:** macOS 13 Ventura or newer, plus:

```bash
xcode-select --install                 # Swift compiler (Command Line Tools)
brew install --cask dotnet-sdk         # .NET 10 SDK
brew install node                      # Node.js 20+
```

**Install:**

```bash
git clone https://github.com/Gabriel-Popaa/Mahdi-Activity-logger.git
cd Mahdi-Activity-logger
./scripts/macos/install.sh             # or: npm run install:mac
```

The script takes 1–3 minutes. It:
1. builds **Activity Logger.app** and copies it to `/Applications`
2. publishes the API and builds the dashboard into `~/Library/Application Support/ActivityLogger/`
3. registers the LaunchAgents, so the API and dashboard start at login and restart if they crash
4. opens the app: the **Activity Logger window** appears, and a ● icon appears in the menu bar

**Then:**
1. **Allow Accessibility:** macOS shows a prompt. Or go to **System Settings → Privacy & Security → Accessibility** and turn on **Activity Logger**. This is needed for window titles and keystroke counts; everything else works without it.
2. Click the menu bar icon → **Launch at Login**.
3. Open **http://localhost:3000**, or click **Open Dashboard** in the window or the menu bar menu.

Closing the window doesn't stop recording: the app keeps running in the menu bar. Open the app again at any time to bring the window back. This is useful when the menu bar icon is hidden behind the notch.

> **About signing:** without a developer certificate the app is *ad-hoc signed*, so macOS treats each rebuild as a new app. After you re-run `install.sh`, turn Accessibility **off and on** again for Activity Logger. With an Apple Development certificate, build with `CODESIGN_IDENTITY="Apple Development: you@example.com (TEAMID)" ./scripts/macos/install.sh` and the permission survives rebuilds.

## Install on Windows

**Requirements:** Windows 10 (1809+) or Windows 11, x64 or ARM64, plus:

```powershell
winget install Microsoft.DotNet.SDK.10
winget install OpenJS.NodeJS.LTS
winget install Git.Git
```

Close and reopen the terminal afterwards so the new tools are on `PATH`.

**Install** (PowerShell, as your normal user; **no admin rights needed**):

```powershell
git clone https://github.com/Gabriel-Popaa/Mahdi-Activity-logger.git
cd Mahdi-Activity-logger
powershell -ExecutionPolicy Bypass -File scripts\windows\install.ps1     # or: npm run install:windows
```

The script takes 2–4 minutes. It:
1. builds `ActivityLogger.exe`, a single self-contained file, into `%LOCALAPPDATA%\Programs\ActivityLogger\`
2. publishes the API and builds the dashboard into `%LOCALAPPDATA%\ActivityLogger\`
3. writes `services.json`, which tells the agent how to start the API and dashboard
4. adds a **Start Menu** shortcut and turns on **Start with Windows**
5. starts the agent: a ● icon appears in the system tray (it may be hidden under the **^** arrow)

**Then** open **http://localhost:3000**, or double-click the tray icon. The first start can take about 10 seconds while the API and dashboard boot.

No extra permissions are needed on Windows. The agent only sees your own session: it can't see windows of apps running as administrator unless the agent itself runs elevated.

---

## Using it

**Menu bar (macOS) / tray (Windows).** Click (on Windows, right-click) the ● icon:

| Item | What it does |
|---|---|
| ● Recording / ⏸ Paused | current state; the icon changes too (Windows: amber when the API is unreachable) |
| Now: *app* | the app currently in front |
| Events today | how many events were recorded today |
| Synced / API offline (*n* queued) | whether uploads are working; queued events are sent automatically when the API is back |
| Pause / Resume Recording | stops and restarts recording (pause and resume are themselves recorded) |
| Open Dashboard | opens http://localhost:3000 |
| Show Data Folder | opens the folder with the databases and logs |
| Launch at Login / Start with Windows | start the agent when you sign in |

**Dashboard** (http://localhost:3000):

- **Status:** Active, Idle, Locked, Asleep or Paused, from the latest event
- **Current app:** the app in front and its window title, with a live timer
- **Tracked today:** total time in apps today, plus the number of apps used
- **Events today:** the number of events, plus how many were file changes
- **Top apps today:** time per app
- **Activity by hour:** when you were active
- **Live feed:** every event as it happens. Filter by category (Apps, Windows, Files, Input, Clipboard, System), search by app, title or path, or pause the feed to read it
- With several machines reporting, a **device picker** appears at the top
- The badge at the top right shows the live connection: **Live**, **Reconnecting** or **Offline**

---

## Configuration

Defaults work out of the box. Change these only if you need to.

**macOS agent:** settings are stored with `defaults`. Restart the app afterwards.

```bash
defaults write com.activitylogger.agent apiURL "http://localhost:5080"
defaults write com.activitylogger.agent apiKey "local-dev-key"
defaults write com.activitylogger.agent dashboardURL "http://localhost:3000"
defaults write com.activitylogger.agent idleThresholdSeconds -float 120
defaults write com.activitylogger.agent watchedFolders -array ~/Desktop ~/Documents ~/Projects
```

**Windows agent:** create `%LOCALAPPDATA%\ActivityLogger\agent-settings.json` (every key is optional). Restart the agent afterwards.

```json
{
  "apiUrl": "http://localhost:5080",
  "apiKey": "local-dev-key",
  "dashboardUrl": "http://localhost:3000",
  "idleThresholdSeconds": 120,
  "watchedFolders": ["C:\\Users\\me\\Desktop", "C:\\Users\\me\\Documents", "D:\\Projects"],
  "manageLocalServices": true
}
```

On both platforms, the environment variables `ACTIVITY_API_URL` and `ACTIVITY_API_KEY` override the settings.

**API:** `apps/api/appsettings.json`, or environment variables written as `Section__Key`:

| Setting | Default | |
|---|---|---|
| `Urls` | `http://localhost:5080` | listen address; localhost only by default |
| `Database:Path` | see [Where your data lives](#where-your-data-lives) | SQLite file |
| `Ingest:ApiKey` | `local-dev-key` | must match the agents' `apiKey` |
| `Cors:Origins` | `["http://localhost:3000"]` | dashboard origins allowed to call the API |

**Dashboard:** `NEXT_PUBLIC_API_URL` (default `http://localhost:5080`). It is read at **build** time, so put it in `apps/web/.env.local` before building.

## Where your data lives

| | macOS | Windows |
|---|---|---|
| Recorded events (API database) | `~/Library/Application Support/ActivityLogger/activity.db` | `%LOCALAPPDATA%\ActivityLogger\activity.db` |
| Agent queue | `~/Library/Application Support/ActivityLogger/agent.db` | `%LOCALAPPDATA%\ActivityLogger\agent.db` |
| Installed API / dashboard | `~/Library/Application Support/ActivityLogger/{api,web}` | `%LOCALAPPDATA%\ActivityLogger\{api,web}` |
| Agent app | `/Applications/Activity Logger.app` | `%LOCALAPPDATA%\Programs\ActivityLogger\ActivityLogger.exe` |
| Logs | `~/Library/Logs/ActivityLogger/` | `%LOCALAPPDATA%\ActivityLogger\logs\` |

Both databases are plain SQLite: open them with any SQLite tool (`sqlite3`, DB Browser for SQLite, …).

## Update and uninstall

**Update:** `git pull`, then run the install script again. Your data is kept, and database schema changes are applied automatically (EF Core migrations). On macOS, re-enable Accessibility afterwards (see the signing note above).

**Uninstall:**

```bash
./scripts/macos/uninstall.sh            # keeps your data
./scripts/macos/uninstall.sh --purge    # also deletes recorded data and logs
```
```powershell
powershell -ExecutionPolicy Bypass -File scripts\windows\uninstall.ps1          # keeps your data
powershell -ExecutionPolicy Bypass -File scripts\windows\uninstall.ps1 -Purge   # also deletes recorded data
```

---

## Troubleshooting

| Problem | Fix |
|---|---|
| "The app doesn't open" / no ● in the menu bar (macOS) | The app is running, but its icon is hidden: on MacBooks with a notch, a full menu bar hides the leftmost icons behind the notch. **Open Activity Logger again** (Finder, Spotlight or Launchpad): it shows its status window with every control. To make room for the icon, quit some menu bar apps, or hold **⌘** and drag icons to rearrange them. |
| Dashboard: *"Cannot reach the API"* | Check http://localhost:5080/api/health. **macOS:** `launchctl list \| grep activitylogger` and `~/Library/Logs/ActivityLogger/api.log`. **Windows:** make sure the tray agent is running (it starts the API), and check `logs\api.log`. |
| Dashboard doesn't load on :3000 | Another program may be using port 3000. **macOS:** `lsof -nP -iTCP:3000 -sTCP:LISTEN`. **Windows:** `Get-NetTCPConnection -LocalPort 3000`. Stop it; the service restarts by itself. Logs: `web.log`. |
| No window titles or keystroke counts (macOS) | Accessibility isn't granted, or was reset by a rebuild. Turn **Activity Logger** off and on in Privacy & Security → Accessibility. The menu shows *Accessibility: granted ✓* when it works. |
| Menu says *API offline (n queued)* | Events are safe in `agent.db` and upload automatically once the API is back. |
| No file events | Only Desktop, Documents and Downloads are watched by default. Hidden files, temp files, `node_modules` and `.git` are ignored on purpose. To watch more folders, see [Configuration](#configuration). |
| Tray icon not visible (Windows) | Click the **^** arrow next to the clock. To pin it: Settings → Personalization → Taskbar → Other system tray icons. |
| `install.ps1` is blocked | Run it exactly as shown, with `powershell -ExecutionPolicy Bypass -File …`. That bypass applies to that one run only. |
| Apps running as administrator show no title (Windows) | Windows blocks this across privilege levels (UIPI). It is expected. |

---

## Development

```bash
npm install            # once, at the repo root (npm workspaces)
npm run dev            # API on :5080 + dashboard (hot reload) on :3000
```

Then run an agent against it:

```bash
# macOS
./scripts/macos/build-agent.sh && open "apps/agent-macos/build/Activity Logger.app"
```
```powershell
# Windows
.\scripts\windows\build-agent.ps1; .\apps\agent-windows\publish\ActivityLogger.exe
```

On Windows, the agent leaves the API and dashboard alone if they already answer on their ports, so `npm run dev` and an installed agent can run side by side.

| Command | |
|---|---|
| `npm run dev` | API + dashboard |
| `npm run build` | build all .NET projects + dashboard |
| `npm run lint` | lint the dashboard |
| `dotnet build ActivityLogger.slnx` | API, contracts, Windows agent (the Windows agent also compiles on macOS/Linux) |
| `dotnet ef migrations add <Name> --project apps/api -o Data/Migrations` | add a database migration after changing the model |

**CI** (GitHub Actions):
- `ci.yml`: lints and builds the dashboard, and builds all .NET projects
- `agent-macos.yml`: builds and bundles the `.app`
- `windows.yml`: runs `install.ps1` on a real Windows runner, starts the agent, and checks that events reach the API and the dashboard responds

## Repository layout

```
.
├── apps/
│   ├── agent-macos/        Swift menu bar agent (Swift Package; bundled into a .app)
│   │   └── Sources/ActivityAgent/Monitors/   App, Idle, System, File, Input, Clipboard
│   ├── agent-windows/      C# WinForms tray agent (.NET 10)
│   │   ├── Monitors/       Foreground, Process, Idle, System, File, Input, Clipboard
│   │   ├── Core/           local SQLite queue, syncer, settings, service supervisor, autostart
│   │   └── Interop/        Win32 P/Invoke
│   ├── api/                ASP.NET Core 10 minimal API + EF Core (SQLite) + SignalR hub
│   └── web/                Next.js 16 dashboard
├── packages/
│   └── contracts/          shared C# contracts (upload format, event type names)
├── scripts/
│   ├── macos/              install.sh · uninstall.sh · build-agent.sh
│   └── windows/            install.ps1 · uninstall.ps1 · build-agent.ps1
├── docs/events.md          event reference
├── ActivityLogger.slnx     .NET solution (api, agent-windows, contracts)
└── package.json            npm workspaces + root scripts
```

## API

| Method | Path | |
|---|---|---|
| `POST` | `/api/events` | Batch upload (`X-Api-Key` header). Duplicate event IDs are skipped. Format: [docs/events.md](docs/events.md#upload-format) |
| `GET` | `/api/events?from&to&type&app&deviceId&q&beforeId&limit` | Events, newest first (`limit` ≤ 1000) |
| `GET` | `/api/stats?from&to&deviceId` | Counts by type, time per app, events per hour (defaults to today) |
| `GET` | `/api/devices` | Devices that have reported (name, user, platform, last seen) |
| `GET` | `/api/health` | Liveness |
| SignalR | `/hubs/activity` | Server → client messages: `events` (new events) and `device` (device updated) |

## Roadmap: production and multiple users

The local setup was built so that moving to a hosted backend is mostly configuration:

- Every event already carries a **device ID, user name and platform**, and the dashboard can already filter by device.
- The agents' API URL and key are **settings**, so pointing them at `https://activity.example.com` is a config change.
- The database schema is managed by **EF Core migrations**.

Next steps:
1. **PostgreSQL** in production (`Npgsql.EntityFrameworkCore.PostgreSQL`), keeping SQLite for local use.
2. **Device enrollment:** a token per device instead of the shared API key, and **sign-in** for the dashboard (organizations, users, roles).
3. **HTTPS**, and a SignalR backplane (Redis or Azure SignalR) to run several API instances.
4. **Retention** policies and data export.
5. **Signed installers:** a notarized `.pkg`/`.dmg` for macOS and a signed MSIX/MSI for Windows, instead of building from source.
6. A clear **notice and consent** flow for people being monitored.
