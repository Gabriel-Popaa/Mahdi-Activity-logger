#!/usr/bin/env bash
# Builds agent/build/Activity Logger.app from the Swift package.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
AGENT="$ROOT/apps/agent-macos"
APP="$AGENT/build/Activity Logger.app"

echo "→ Building Swift agent (release)…"
swift build -c release --package-path "$AGENT"
BIN="$(swift build -c release --package-path "$AGENT" --show-bin-path)/ActivityAgent"

rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp "$BIN" "$APP/Contents/MacOS/ActivityAgent"
cp "$AGENT/Resources/Info.plist" "$APP/Contents/Info.plist"
cp "$AGENT/Resources/AppIcon.icns" "$APP/Contents/Resources/AppIcon.icns"
# Keep Spotlight/Launchpad from listing this build copy next to the installed app.
touch "$AGENT/build/.metadata_never_index"

# Use a real certificate if you have one (keeps Accessibility permission across rebuilds):
#   CODESIGN_IDENTITY="Apple Development: you@example.com (TEAMID)" ./scripts/build-agent.sh
IDENTITY="${CODESIGN_IDENTITY:--}"
codesign --force --deep --options runtime --sign "$IDENTITY" "$APP"
echo "✓ Built: $APP (signed with: $IDENTITY)"
