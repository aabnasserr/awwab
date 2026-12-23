#!/bin/bash
# Builds build/Awwab.app; Command Line Tools are enough (no Xcode needed).
#   ./build_app.sh              for this Mac
#   ./build_app.sh --install    and puts it in /Applications
#   ./build_app.sh --dmg        Apple Silicon + Intel, packed as build/Awwab-mac.dmg
set -euo pipefail
cd "$(dirname "$0")"

VERSION=3.0.0
if [[ "${1:-}" == --dmg ]]; then TARGETS=(arm64-apple-macosx14.0 x86_64-apple-macosx14.0)
else TARGETS=("$(uname -m)-apple-macosx14.0"); fi

BINS=()
for target in "${TARGETS[@]}"; do
    swift build -c release --product Awwab --triple "$target"
    BINS+=("$(swift build -c release --product Awwab --triple "$target" --show-bin-path)/Awwab")
done

APP=build/Awwab.app
rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
lipo -create "${BINS[@]}" -output "$APP/Contents/MacOS/Awwab"
cp data/adhkar.json data/muezzins.json data/places.json assets/Awwab.icns "$APP/Contents/Resources/"

cat > "$APP/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleName</key><string>Awwab</string>
    <key>CFBundleDisplayName</key><string>أوّاب</string>
    <key>CFBundleIdentifier</key><string>io.github.aabnasserr.awwab</string>
    <key>CFBundleExecutable</key><string>Awwab</string>
    <key>CFBundleIconFile</key><string>Awwab</string>
    <key>CFBundlePackageType</key><string>APPL</string>
    <key>CFBundleShortVersionString</key><string>$VERSION</string>
    <key>CFBundleVersion</key><string>$VERSION</string>
    <key>LSMinimumSystemVersion</key><string>14.0</string>
    <key>LSUIElement</key><true/>
    <key>LSApplicationCategoryType</key><string>public.app-category.lifestyle</string>
    <key>NSHighResolutionCapable</key><true/>
    <key>NSLocationUsageDescription</key><string>أوّاب محتاج مكانك عشان يحسب مواقيت الصلاة بدقة. المكان بيفضل على جهازك.</string>
    <key>NSLocationWhenInUseUsageDescription</key><string>أوّاب محتاج مكانك عشان يحسب مواقيت الصلاة بدقة. المكان بيفضل على جهازك.</string>
    <key>NSAppleEventsUsageDescription</key><string>عشان يوقف Spotify أو Music وقت الأذان ويرجّعهم بعده.</string>
</dict>
</plist>
PLIST

codesign --force --deep -s - "$APP"
echo "Built $(pwd)/$APP"

case "${1:-}" in
--install)
    osascript -e 'quit app id "io.github.aabnasserr.awwab"' 2>/dev/null || true
    rm -rf /Applications/Awwab.app
    ditto "$APP" /Applications/Awwab.app
    echo "Installed /Applications/Awwab.app" ;;
--dmg)
    STAGE=$(mktemp -d)
    ditto "$APP" "$STAGE/Awwab.app"
    ln -s /Applications "$STAGE/Applications"
    rm -f build/Awwab-mac.dmg
    hdiutil create -quiet -volname Awwab -srcfolder "$STAGE" -format UDZO build/Awwab-mac.dmg
    rm -rf "$STAGE"
    echo "Packed $(pwd)/build/Awwab-mac.dmg" ;;
esac
