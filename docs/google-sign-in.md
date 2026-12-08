# Sign in with Google

Activity Logger can show your Google name, email and photo in its window and dashboard, on macOS and Windows.

- Only the OpenID profile (`openid email profile`) is requested.
- The profile is saved on this computer only (`account.json` and `account-avatar` in the data folder). Activity data never leaves the machine.
- Google tokens are used once, to read the profile, and then discarded. Nothing is refreshed in the background.

## How it works

1. **Account → Sign in with Google** opens `http://localhost:5080/auth/google/start` in your default browser. Google doesn't allow sign-in inside embedded web views, so it can't happen in the app window.
2. The API sends you to Google with PKCE and a one-time `state`.
3. Google redirects to `http://127.0.0.1:5080/auth/google/callback`. The API swaps the code for the profile, saves it, and pushes an `account` message over SignalR, so the app window updates by itself.

Endpoints: `GET /api/account`, `GET /api/account/avatar`, `POST /api/account/signout` (needs an `X-Activity-Logger` header).

## One-time setup (per device or per build)

Sign-in needs an OAuth client from Google Cloud:

1. Open **Google Cloud Console → APIs & Services → Credentials** and create an **OAuth client ID** of type **Desktop app**. If prompted, set up the OAuth consent screen with the scopes `openid`, `email` and `profile`.
2. Choose **Download JSON**.
3. Save it in the data folder as `google-oauth.json`:
   - macOS: `~/Library/Application Support/ActivityLogger/google-oauth.json`
   - Windows: `%LOCALAPPDATA%\ActivityLogger\google-oauth.json`
4. Quit and reopen Activity Logger.

You can also set `Google:ClientId` and `Google:ClientSecret` in `appsettings.json`, or use the environment variables `Google__ClientId` and `Google__ClientSecret`. Desktop-app client secrets aren't confidential (Google documents this), so a release build can ship them in `appsettings.json`.

# Checking for updates

`GET /api/updates` (`?force=true` skips the 30-minute cache) compares the running version with the latest release on GitHub (`Updates:Repository`, default `Gabriel-Popaa/Mahdi-Activity-logger`). It returns the release notes and the installer that matches this OS and CPU (`ActivityLogger-Setup-<arch>.exe`, `ActivityLogger-macOS-AppleSilicon.dmg` or `ActivityLogger-macOS-Intel.dmg`).

- **Updates page:** shows the status and release notes, a **Check now** button, and a **Download** button.
- **Windows:** the tray checks a minute after start and then every 6 hours. A balloon notification appears once per new version, and the tray menu gains **Update available: x.y.z…** and **Check for Updates…**.
- **macOS:** same schedule. The menu bar menu gains **Update Available: x.y.z…** and **Check for Updates…**.
