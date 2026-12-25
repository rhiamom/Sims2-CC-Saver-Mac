#!/usr/bin/env bash
#
# release.sh — build, sign, notarize, and staple a Sims 2 CC Saver .dmg.
#
# Usage:
#   ./release.sh <version> [--skip-notarize]
#   ./release.sh 1.0.0
#
# Produces a universal (x86_64 + arm64), self-contained, hardened-runtime,
# Developer-ID-signed, notarized + stapled .dmg in ./build/.
#
# Requirements:
#   * .NET 8 SDK         (dotnet on PATH; Homebrew dotnet@8 is auto-added below)
#   * Xcode CLT          (codesign, hdiutil, xcrun notarytool/stapler, lipo)
#   * A "Developer ID Application" certificate in the login keychain
#   * A notarytool keychain profile (see NOTARY_PROFILE) created once via:
#       xcrun notarytool store-credentials "clean-installer" \
#         --apple-id "<your-apple-id>" --team-id AJHGU52KS3
#
# Packaging assets (tracked, so this works on a fresh clone): packaging/
#   Info.plist.in  (@VERSION@ is substituted)   AppIcon.icns   entitlements.plist

set -euo pipefail

# ---- config (override via environment if needed) ---------------------------
SIGN_ID="${SIGN_ID:-Developer ID Application: Catherine Gramze (AJHGU52KS3)}"
NOTARY_PROFILE="${NOTARY_PROFILE:-clean-installer}"
APP_NAME="Sims 2 CC Saver"                          # .app folder + dmg volume name
EXE_NAME="Sims 2 CC Saver"                          # AssemblyName / CFBundleExecutable
PROJECT="CCSaver.App/CCSaver.App.csproj"
RIDS=(osx-x64 osx-arm64)
DYLIBS=(libAvaloniaNative libHarfBuzzSharp libSkiaSharp)
# ----------------------------------------------------------------------------

VERSION="${1:-}"
if [ -z "$VERSION" ]; then echo "usage: $0 <version> [--skip-notarize]"; exit 2; fi
SKIP_NOTARIZE=0
[ "${2:-}" = "--skip-notarize" ] && SKIP_NOTARIZE=1

# run from the repo root (this script's directory)
cd "$(dirname "$0")"
[ -d /opt/homebrew/opt/dotnet@8/bin ] && export PATH="/opt/homebrew/opt/dotnet@8/bin:$PATH"

STAGE="build/stage"
APP="build/dist/$APP_NAME.app"
DMG="build/$APP_NAME-$VERSION.dmg"

echo "==> Sims 2 CC Saver release $VERSION  (sign: ${SIGN_ID%% *}...)"
rm -rf "$STAGE" "build/dist" "build/dmgroot" "$DMG"
mkdir -p "$STAGE"

# 1. publish each architecture (self-contained, single-file)
for rid in "${RIDS[@]}"; do
  echo "==> publish $rid"
  dotnet publish "$PROJECT" -c Release -r "$rid" --self-contained true \
    -p:PublishSingleFile=true -o "$STAGE/$rid" --nologo -v quiet
done

# 2. assemble the .app bundle from scratch
echo "==> assemble $APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"

# 2a. lipo the per-arch executables into one universal binary
lipo -create "$STAGE/osx-x64/$EXE_NAME" "$STAGE/osx-arm64/$EXE_NAME" \
  -output "$APP/Contents/MacOS/$EXE_NAME"

# 2b. the native dylibs are already universal (x86_64+arm64) in each publish
#     output, so just copy one — lipo would refuse to merge two fat files.
for d in "${DYLIBS[@]}"; do
  cp "$STAGE/osx-arm64/$d.dylib" "$APP/Contents/MacOS/$d.dylib"
done

# 2c. icon + versioned Info.plist  (NB: keep non-code files out of MacOS/ — they
#     break codesign)
[ -f packaging/AppIcon.icns ] && cp packaging/AppIcon.icns "$APP/Contents/Resources/AppIcon.icns"
sed "s/@VERSION@/$VERSION/g" packaging/Info.plist.in > "$APP/Contents/Info.plist"

# 3. codesign — inner dylibs first, then the bundle (hardened runtime)
echo "==> codesign"
for d in "${DYLIBS[@]}"; do
  codesign --force --options runtime --timestamp --sign "$SIGN_ID" \
    "$APP/Contents/MacOS/$d.dylib"
done
codesign --force --options runtime --timestamp \
  --entitlements packaging/entitlements.plist --sign "$SIGN_ID" "$APP"
codesign --verify --deep --strict --verbose=1 "$APP"

# 4. build + sign the dmg (drag-to-Applications layout)
echo "==> build dmg -> $DMG"
mkdir -p build/dmgroot
cp -R "$APP" "build/dmgroot/$APP_NAME.app"
ln -s /Applications "build/dmgroot/Applications"
hdiutil create -volname "$APP_NAME" -srcfolder build/dmgroot -ov -format UDZO "$DMG"
codesign --force --timestamp --sign "$SIGN_ID" "$DMG"

# 5. notarize + staple (stapler fails loudly if notarization didn't succeed)
if [ "$SKIP_NOTARIZE" -eq 1 ]; then
  echo "==> --skip-notarize: dmg is signed but NOT notarized"
else
  echo "==> notarize (waiting on Apple; usually 1-3 min)"
  xcrun notarytool submit "$DMG" --keychain-profile "$NOTARY_PROFILE" --wait
  echo "==> staple"
  xcrun stapler staple "$DMG"
  xcrun stapler staple "$APP"
fi

# 6. verify
echo "==> verify"
spctl -a -vv -t open --context context:primary-signature "$DMG" || true

echo ""
echo "==> DONE: $DMG  (version $VERSION, universal)"
