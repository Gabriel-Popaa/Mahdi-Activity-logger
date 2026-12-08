#!/usr/bin/env bash
# Builds Activity Logger from source and installs it into /Applications.
# (Most people should download the .dmg from the GitHub Releases page instead.)
#
# The app is self-contained: it runs the bundled API, which also serves the dashboard at
# http://localhost:5080. Data: ~/Library/Application Support/ActivityLogger/
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
ARCH="$(uname -m)"
export ARCH

"$ROOT/scripts/macos/build-app.sh"

osascript -e 'quit app "Activity Logger"' >/dev/null 2>&1 || true
# Wait until the old copy has really exited; opening the new one while it is still quitting does nothing.
for _ in $(seq 1 50); do pgrep -f "Activity Logger.app/Contents/MacOS/ActivityAgent" >/dev/null || break; sleep 0.2; done
pkill -f "Activity Logger.app/Contents/MacOS/ActivityAgent" >/dev/null 2>&1 || true
pkill -f "Activity Logger.app/Contents/Resources/api/ActivityLogger.Api" >/dev/null 2>&1 || true

# Clean up the previous (v0.2) layout: separate LaunchAgents for the API and a Node dashboard.
for label in com.activitylogger.api com.activitylogger.web; do
  launchctl bootout "gui/$(id -u)/$label" >/dev/null 2>&1 || true
  rm -f "$HOME/Library/LaunchAgents/$label.plist"
done
rm -rf "$HOME/Library/Application Support/ActivityLogger/api" "$HOME/Library/Application Support/ActivityLogger/web"

rm -rf "/Applications/Activity Logger.app"
cp -R "$ROOT/dist/macos-$ARCH/Activity Logger.app" /Applications/
open "/Applications/Activity Logger.app"

cat <<MSG

✓ Installed /Applications/Activity Logger.app
  Dashboard : http://localhost:5080
  Data      : ~/Library/Application Support/ActivityLogger
  Logs      : ~/Library/Logs/ActivityLogger

Next: allow Accessibility (System Settings → Privacy & Security → Accessibility → Activity Logger)
for window titles and keystroke counts. Turn on "Launch at login" in the app's window.
MSG
