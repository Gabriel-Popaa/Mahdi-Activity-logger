#!/usr/bin/env bash
# Installs the whole stack locally on this Mac:
#   /Applications/Activity Logger.app                 menu bar agent (records activity)
#   ~/Library/Application Support/ActivityLogger/     api/ (ASP.NET), web/ (Next.js), activity.db, agent.db
#   ~/Library/LaunchAgents/com.activitylogger.*.plist keeps API (5080) and dashboard (3000) running
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
SUPPORT="$HOME/Library/Application Support/ActivityLogger"
LOGS="$HOME/Library/Logs/ActivityLogger"
LA="$HOME/Library/LaunchAgents"
DOTNET="$(command -v dotnet)" || { echo "dotnet not found (brew install --cask dotnet-sdk)"; exit 1; }
NODE="$(command -v node)" || { echo "node not found (brew install node)"; exit 1; }
mkdir -p "$SUPPORT" "$LOGS" "$LA"

# 1. Agent app
"$ROOT/scripts/build-agent.sh"
osascript -e 'quit app "Activity Logger"' >/dev/null 2>&1 || true
rm -rf "/Applications/Activity Logger.app"
cp -R "$ROOT/agent/build/Activity Logger.app" /Applications/

# 2. Backend API
echo "→ Publishing ASP.NET API…"
rm -rf "$SUPPORT/api"
"$DOTNET" publish "$ROOT/backend/ActivityLogger.Api/ActivityLogger.Api.csproj" -c Release -o "$SUPPORT/api" --nologo -v quiet

# 3. Web dashboard (Next.js standalone build)
echo "→ Building Next.js dashboard…"
(cd "$ROOT/web" && npm ci --silent && npm run build --silent)
rm -rf "$SUPPORT/web"
cp -R "$ROOT/web/.next/standalone" "$SUPPORT/web"
mkdir -p "$SUPPORT/web/.next"
cp -R "$ROOT/web/.next/static" "$SUPPORT/web/.next/static"
if [ -d "$ROOT/web/public" ]; then cp -R "$ROOT/web/public" "$SUPPORT/web/public"; fi

# 4. LaunchAgents (start at login, restart if they crash)
write_agent() { # label workdir logname program args...
  local label="$1" workdir="$2" logname="$3"; shift 3
  local args=""
  for a in "$@"; do args+="    <string>$a</string>"$'\n'; done
  cat > "$LA/$label.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>Label</key><string>$label</string>
  <key>ProgramArguments</key>
  <array>
$args  </array>
  <key>WorkingDirectory</key><string>$workdir</string>
  <key>EnvironmentVariables</key>
  <dict>
    <key>ASPNETCORE_ENVIRONMENT</key><string>Production</string>
    <key>PORT</key><string>3000</string>
    <key>HOSTNAME</key><string>127.0.0.1</string>
  </dict>
  <key>RunAtLoad</key><true/>
  <key>KeepAlive</key><true/>
  <key>StandardOutPath</key><string>$LOGS/$logname.log</string>
  <key>StandardErrorPath</key><string>$LOGS/$logname.log</string>
</dict>
</plist>
PLIST
  launchctl bootout "gui/$(id -u)/$label" >/dev/null 2>&1 || true
  launchctl bootstrap "gui/$(id -u)" "$LA/$label.plist"
}
write_agent com.activitylogger.api "$SUPPORT/api" api "$DOTNET" "$SUPPORT/api/ActivityLogger.Api.dll"
write_agent com.activitylogger.web "$SUPPORT/web" web "$NODE" "$SUPPORT/web/server.js"

# 5. Launch the agent
open "/Applications/Activity Logger.app"

cat <<MSG

✓ Installed.
  Dashboard : http://localhost:3000
  API       : http://localhost:5080/api/health
  Logs      : $LOGS
  Data      : $SUPPORT

Next: approve "Activity Logger" in System Settings → Privacy & Security → Accessibility
(needed for window titles and keystroke counts). Enable "Launch at Login" from its menu bar icon.
MSG
