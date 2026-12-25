#!/usr/bin/env bash
# Builds a fake "The Sims 2" .app for CC Saver's smoke test.
# Usage: tests/make-fake-game.sh <output-folder>   ->  <output-folder>/FakeSims2.app
set -euo pipefail
out="$1"
here="$(cd "$(dirname "$0")" && pwd)"
app="$out/FakeSims2.app"
rm -rf "$app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
clang -O1 -o "$app/Contents/MacOS/AppBundleExe" "$here/fakegame.c"
cp "$app/Contents/MacOS/AppBundleExe" "$app/Contents/MacOS/Sims2XP_Exe"
cat > "$app/Contents/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>CFBundleExecutable</key><string>AppBundleExe</string>
  <key>CFBundleIdentifier</key><string>com.gramzesweatshop.ccsaver-test.fakesims2</string>
  <key>CFBundleName</key><string>FakeSims2</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>LSUIElement</key><true/>
</dict></plist>
PLIST
echo ": no actions yet" > "$app/Contents/Resources/actions.sh"
echo 3 > "$app/Contents/Resources/playtime.txt"
codesign --force --deep --sign - "$app" 2>/dev/null
echo "$app"
