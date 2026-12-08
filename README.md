# Activity Logger for macOS

Logs what you do on your Mac into a **local database** and shows it live in a web dashboard.

```
┌──────────────────────────┐   HTTP batches   ┌──────────────────────────┐  SignalR  ┌──────────────────────┐
│ Activity Logger.app      │ ───────────────▶ │ ASP.NET Core API (:5080) │ ────────▶ │ Next.js panel (:3000)│
│ Swift menu bar agent     │   X-Api-Key      │ EF Core + SQLite         │   live    │ stats + live feed    │
│ agent.db (offline queue) │                  │ activity.db              │           │                      │
└──────────────────────────┘                  └──────────────────────────┘           └──────────────────────┘
```

Everything runs on `localhost`. Data lives in `~/Library/Application Support/ActivityLogger/`.

| Folder | What it is |
|---|---|
| `agent/` | Native Swift menu bar app that watches activity and stores it in a local SQLite DB (`agent.db`). It uploads to the API when the API is reachable; if the API is down, events wait in a queue. |
| `backend/` | ASP.NET Core 10 minimal API: ingestion, queries, stats, and a SignalR hub. Stores everything in SQLite (`activity.db`). |
| `web/` | Next.js 16 + Tailwind dashboard: status, current app, time per app, activity by hour, and a filterable live feed. |
| `scripts/` | `install.sh`, `uninstall.sh`, `dev.sh`, `build-agent.sh` |

## What gets recorded

| Event | Source |
|---|---|
| `app_activated`, `app_launched`, `app_terminated` | NSWorkspace |
| `app_session` (how long each app was in front) | computed by the agent; pauses while idle, locked or asleep |
| `window_changed` (focused window title) | Accessibility API *(needs permission)* |
| `file_created/modified/deleted/renamed` in Desktop, Documents, Downloads | FSEvents |
| `input_activity`: keystroke, click and scroll **counts** per minute | global event monitor *(needs permission)* |
| `clipboard_copy`: only the **kind** (text/image/file/url) | NSPasteboard |
| `idle_start/end`, `screen_locked/unlocked`, `system_sleep/wake`, `display_sleep/wake` | IOKit / NSWorkspace |

**Never recorded:** which keys were typed, clipboard contents, or screenshots. Copies that password managers mark as concealed are skipped, and window titles are not read for Keychain Access, Passwords, 1Password or Bitwarden. Use **Pause Recording** in the menu bar to stop recording at any time.

## Install on your Mac

Requirements: macOS 13+, Xcode Command Line Tools (`xcode-select --install`), .NET 10 SDK (`brew install --cask dotnet-sdk`), Node 20+ (`brew install node`).

```bash
git clone https://github.com/<you>/mac-activity-logger.git
cd mac-activity-logger
./scripts/install.sh
```

The script:
1. Builds **Activity Logger.app** and copies it to `/Applications`.
2. Publishes the API and builds the dashboard into `~/Library/Application Support/ActivityLogger/`.
3. Registers two LaunchAgents (`com.activitylogger.api`, `com.activitylogger.web`) so the API and dashboard start at login and restart if they crash.
4. Opens the app. A ● icon appears in the menu bar.

Then:
- **Grant Accessibility**: System Settings → Privacy & Security → Accessibility → turn on *Activity Logger*. This is needed for window titles and keystroke counts. Everything else works without it.
- Menu bar icon → **Launch at Login**.
- Open the dashboard: **http://localhost:3000** (or menu bar icon → Open Dashboard).

> The app is ad-hoc signed, so macOS treats each rebuild as a new app. After you re-run `install.sh`, turn Accessibility off and on again for Activity Logger. To avoid this, sign with a certificate: `CODESIGN_IDENTITY="Apple Development: …" ./scripts/install.sh`.

Uninstall: `./scripts/uninstall.sh` (keeps your data) or `./scripts/uninstall.sh --purge` (deletes your data too).

Logs: `~/Library/Logs/ActivityLogger/`.

## Develop

```bash
./scripts/dev.sh                                   # API on :5080 + Next dev server on :3000
./scripts/build-agent.sh && open "agent/build/Activity Logger.app"
```

## Configure the agent

```bash
defaults write com.activitylogger.agent apiURL "http://localhost:5080"
defaults write com.activitylogger.agent apiKey "local-dev-key"
defaults write com.activitylogger.agent idleThresholdSeconds -float 120
defaults write com.activitylogger.agent watchedFolders -array ~/Desktop ~/Documents ~/Projects
```
Restart the app after changing any of these. The API key must match `Ingest:ApiKey` in `backend/ActivityLogger.Api/appsettings.json`.

## API

| Method | Path | |
|---|---|---|
| `POST` | `/api/events` | Batch ingest (`X-Api-Key` header). Idempotent by event `id`. |
| `GET` | `/api/events?from&to&type&app&deviceId&q&beforeId&limit` | Newest first |
| `GET` | `/api/stats?from&to&deviceId` | Counts by type, time per app, events by hour |
| `GET` | `/api/devices` | Known devices |
| `GET` | `/api/health` | |
| WS | `/hubs/activity` | SignalR: `events` (EventDto[]) and `device` messages |

## Roadmap: production / multi-user

The data model already tags every event with `deviceId` and user, and the agent's API URL is a setting, so moving to a hosted backend is mostly configuration and hardening:
1. Switch EF Core to PostgreSQL and use migrations instead of `EnsureCreated`.
2. Replace the shared API key with a token per device (device enrollment), and add sign-in for the dashboard.
3. Use HTTPS, and a SignalR backplane (Redis or Azure SignalR) to scale out.
4. Add per-organization tenancy, retention policies, and a clear consent and notice flow for monitored users.
