#!/usr/bin/env bash
# Removes the app and background services. Pass --purge to also delete recorded data.
set -euo pipefail
SUPPORT="$HOME/Library/Application Support/ActivityLogger"
for label in com.activitylogger.api com.activitylogger.web; do
  launchctl bootout "gui/$(id -u)/$label" >/dev/null 2>&1 || true
  rm -f "$HOME/Library/LaunchAgents/$label.plist"
done
osascript -e 'quit app "Activity Logger"' >/dev/null 2>&1 || true
rm -rf "/Applications/Activity Logger.app" "$SUPPORT/api" "$SUPPORT/web"
tccutil reset Accessibility com.activitylogger.agent >/dev/null 2>&1 || true
if [[ "${1:-}" == "--purge" ]]; then
  rm -rf "$SUPPORT" "$HOME/Library/Logs/ActivityLogger"
  defaults delete com.activitylogger.agent >/dev/null 2>&1 || true
  echo "✓ Uninstalled and data deleted."
else
  echo "✓ Uninstalled. Data kept in: $SUPPORT (run with --purge to delete)"
fi
