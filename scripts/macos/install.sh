#!/usr/bin/env bash
# Installs the whole stack locally on this Mac:
#   /Applications/Activity Logger.app                 menu bar agent (records activity)
#   ~/Library/Application Support/ActivityLogger/     api/ (ASP.NET), web/ (Next.js), activity.db, agent.db
#   ~/Library/LaunchAgents/com.activitylogger.*.plist keeps API (5080) and dashboard (3000) running
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
SUPPORT="$HOME/Library/Application Support/ActivityLogger"
LOGS="$HOME/Library/Logs/ActivityLogger"
LA="$HOME/Library/LaunchAgents"
DOTNET="$(command -v dotnet)" || { echo "dotnet not found (brew install --cask dotnet-sdk)"; exit 1; }
NODE="$(command -v node)" || { echo "node not found (brew install node)"; exit 1; }
mkdir -p "$SUPPORT" "$LOGS" "$LA"

# 1. Agent app
"$ROOT/scripts/macos/build-agent.sh"
osascript -e 'quit app "Activity Logger"' >/dev/null 2>&1 || true
rm -rf "/Applications/Activity Logger.app"
# Move (not copy) so Launchpad doesn't show a second "Activity Logger" from the build folder.
mv "$ROOT/apps/agent-macos/build/Activity Logger.app" /Applications/

# 2. Backend API
echo "→ Publishing ASP.NET API…"
rm -rf "$SUPPORT/api"
"$DOTNET" publish "$ROOT/apps/api/ActivityLogger.Api.csproj" -c Release -o "$SUPPORT/api" --nologo -v quiet

# 3. Web dashboard (Next.js standalone build; monorepo layout puts the server under apps/web/)
echo "→ Building Next.js dashboard…"
(cd "$ROOT" && npm ci --silent && npm run build:web --silent)
WEB_OUT="$SUPPORT/web"
rm -rf "$WEB_OUT"
cp -R "$ROOT/apps/web/.next/standalone" "$WEB_OUT"
mkdir -p "$WEB_OUT/apps/web/.next"
cp -R "$ROOT/apps/web/.next/static" "$WEB_OUT/apps/web/.next/static"
if [ -d "$ROOT/apps/web/public" ]; then cp -R "$ROOT/apps/web/public" "$WEB_OUT/apps/web/public"; fi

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
  local domain="gui/$(id -u)"
  # Unload the old copy and wait until launchd has really let go of it; bootstrapping too early
  # fails with "Bootstrap failed: 5: Input/output error".
  launchctl bootout "$domain/$label" >/dev/null 2>&1 || true
  for _ in $(seq 1 50); do
    launchctl print "$domain/$label" >/dev/null 2>&1 || break
    sleep 0.2
  done
  for attempt in 1 2 3 4 5; do
    launchctl bootstrap "$domain" "$LA/$label.plist" 2>/dev/null && return 0
    sleep 1
  done
  echo "✗ Could not register $label with launchd. Try: launchctl bootstrap $domain \"$LA/$label.plist\"" >&2
  return 1
}
write_agent com.activitylogger.api "$SUPPORT/api" api "$DOTNET" "$SUPPORT/api/ActivityLogger.Api.dll"
write_agent com.activitylogger.web "$SUPPORT/web/apps/web" web "$NODE" "$SUPPORT/web/apps/web/server.js"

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
