#!/usr/bin/env bash
# Builds a self-contained "Activity Logger.app": the Swift agent plus the ASP.NET API (which also
# serves the dashboard) inside Contents/Resources/api. Users need neither .NET nor Node.js.
#
#   ./scripts/macos/build-app.sh                 # this Mac's architecture
#   ARCH=x86_64 VERSION=1.2.3 ./scripts/macos/build-app.sh
#   CODESIGN_IDENTITY="Developer ID Application: …" ./scripts/macos/build-app.sh
#
# Output: dist/macos-<arch>/Activity Logger.app
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
ARCH="${ARCH:-$(uname -m)}"                       # arm64 | x86_64
VERSION="${VERSION:-0.3.0}"
IDENTITY="${CODESIGN_IDENTITY:--}"
case "$ARCH" in
  arm64) RID=osx-arm64 ;;
  x86_64) RID=osx-x64 ;;
  *) echo "Unsupported ARCH: $ARCH" >&2; exit 1 ;;
esac

OUT="$ROOT/dist/macos-$ARCH"
APP="$OUT/Activity Logger.app"
STAGE="$OUT/stage"
rm -rf "$OUT"
mkdir -p "$STAGE"
# Keep Spotlight/Launchpad from listing this build copy next to the installed app.
touch "$ROOT/dist/.metadata_never_index"

echo "→ [1/4] Dashboard (static export)"
if [ "${SKIP_WEB_BUILD:-0}" != "1" ]; then
  (cd "$ROOT" && npm ci --silent && npm run build:web --silent)
fi
[ -f "$ROOT/apps/web/out/index.html" ] || { echo "apps/web/out is missing" >&2; exit 1; }

echo "→ [2/4] API ($RID, self-contained)"
dotnet publish "$ROOT/apps/api/ActivityLogger.Api.csproj" -c Release -r "$RID" --self-contained true \
  -p:Version="$VERSION" -p:DebugType=none -o "$STAGE/api" --nologo -v quiet
cp -R "$ROOT/apps/web/out" "$STAGE/api/wwwroot"

echo "→ [3/4] Agent ($ARCH)"
swift build -c release --arch "$ARCH" --package-path "$ROOT/apps/agent-macos"
BIN="$(swift build -c release --arch "$ARCH" --package-path "$ROOT/apps/agent-macos" --show-bin-path)/ActivityAgent"

echo "→ [4/4] Bundle + sign"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp "$BIN" "$APP/Contents/MacOS/ActivityAgent"
cp "$ROOT/apps/agent-macos/Resources/Info.plist" "$APP/Contents/Info.plist"
cp "$ROOT/apps/agent-macos/Resources/AppIcon.icns" "$APP/Contents/Resources/AppIcon.icns"
cp -R "$STAGE/api" "$APP/Contents/Resources/api"
cp -R "$ROOT/scripts/shell-integration" "$APP/Contents/Resources/shell-integration"
/usr/libexec/PlistBuddy -c "Set :CFBundleShortVersionString $VERSION" "$APP/Contents/Info.plist"
/usr/libexec/PlistBuddy -c "Set :CFBundleVersion $VERSION" "$APP/Contents/Info.plist"
rm -rf "$STAGE"

# Sign nested code first (every Mach-O in the bundled API), then the app.
# With a real Developer ID we enable the hardened runtime (needed for notarization); .NET then
# needs JIT entitlements. Ad-hoc builds (no certificate) skip the hardened runtime for the API.
API_SIGN=(--force --sign "$IDENTITY" --timestamp=none)
APP_SIGN=(--force --sign "$IDENTITY" --timestamp=none --options runtime)
if [ "$IDENTITY" != "-" ]; then
  API_SIGN=(--force --sign "$IDENTITY" --timestamp --options runtime --entitlements "$ROOT/apps/agent-macos/Resources/api.entitlements")
  APP_SIGN=(--force --sign "$IDENTITY" --timestamp --options runtime)
fi
while IFS= read -r -d '' f; do
  if file -b "$f" | grep -q "Mach-O"; then codesign "${API_SIGN[@]}" "$f"; fi
done < <(find "$APP/Contents/Resources/api" -type f -print0)
codesign "${APP_SIGN[@]}" "$APP"
codesign --verify --deep --strict "$APP"

echo "✓ Built $APP ($VERSION, $ARCH, signed: $IDENTITY)"
