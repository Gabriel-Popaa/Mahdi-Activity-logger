#!/usr/bin/env bash
# Builds the downloadable disk image: the app + an "Applications" shortcut to drag it onto.
#
#   ./scripts/macos/build-dmg.sh                       # this Mac's architecture
#   ARCH=x86_64 VERSION=1.2.3 ./scripts/macos/build-dmg.sh
#
# Output: dist/ActivityLogger-macOS-AppleSilicon.dmg  or  dist/ActivityLogger-macOS-Intel.dmg
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
ARCH="${ARCH:-$(uname -m)}"
export ARCH

"$ROOT/scripts/macos/build-app.sh"

case "$ARCH" in arm64) NAME=AppleSilicon ;; *) NAME=Intel ;; esac
DMG="$ROOT/dist/ActivityLogger-macOS-$NAME.dmg"
SRC="$ROOT/dist/dmg-$ARCH"
rm -rf "$SRC" "$DMG"
mkdir -p "$SRC"
cp -R "$ROOT/dist/macos-$ARCH/Activity Logger.app" "$SRC/"
ln -s /Applications "$SRC/Applications"

hdiutil create -volname "Activity Logger" -srcfolder "$SRC" -fs HFS+ -format UDZO -imagekey zlib-level=9 -ov "$DMG" >/dev/null
rm -rf "$SRC"
if [ "${CODESIGN_IDENTITY:--}" != "-" ]; then codesign --force --sign "$CODESIGN_IDENTITY" --timestamp "$DMG"; fi

echo "✓ $DMG ($(du -h "$DMG" | cut -f1))"
