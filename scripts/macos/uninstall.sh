#!/usr/bin/env bash
# Removes Activity Logger. Pass --purge to also delete recorded data and logs.
set -euo pipefail
SUPPORT="$HOME/Library/Application Support/ActivityLogger"

osascript -e 'quit app "Activity Logger"' >/dev/null 2>&1 || true
pkill -f "Activity Logger.app/Contents/Resources/api/ActivityLogger.Api" >/dev/null 2>&1 || true

# Older versions installed separate LaunchAgents.
for label in com.activitylogger.api com.activitylogger.web; do
  launchctl bootout "gui/$(id -u)/$label" >/dev/null 2>&1 || true
  rm -f "$HOME/Library/LaunchAgents/$label.plist"
done

rm -rf "/Applications/Activity Logger.app" "$SUPPORT/api" "$SUPPORT/web"
tccutil reset Accessibility com.activitylogger.agent >/dev/null 2>&1 || true

if [[ "${1:-}" == "--purge" ]]; then
  rm -rf "$SUPPORT" "$HOME/Library/Logs/ActivityLogger"
  defaults delete com.activitylogger.agent >/dev/null 2>&1 || true
  echo "✓ Uninstalled and data deleted."
else
  echo "✓ Uninstalled. Data kept in: $SUPPORT (run with --purge to delete)"
fi
