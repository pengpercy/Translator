#!/usr/bin/env bash

set -e
set -o
set -u
set pipefail

cd build

case "$RUNTIME" in
    osx-arm64) arch=arm64;;
    osx-x64) arch=x86_64;;
    *) echo "Unknown runtime $RUNTIME"; exit 1;;
esac

rm -rf Translator.app
mkdir -p Translator.app/Contents/MacOS
mkdir -p Translator.app/Contents/Resources
cp -R Translator/ Translator.app/Contents/MacOS/
rm -rf Translator

if [[ -d Translator.app/Contents/MacOS/resources ]]; then
    cp -R Translator.app/Contents/MacOS/resources/ Translator.app/Contents/Resources/
    rm -rf Translator.app/Contents/MacOS/resources
fi
rm -rf Translator.app/Contents/MacOS/*.dSYM Translator.app/Contents/MacOS/*.dsym Translator.app/Contents/MacOS/*.pdb Translator.app/Contents/MacOS/*.dbg

for lib in Translator.app/Contents/MacOS/*.dylib; do
    if [[ -f "$lib" ]] && [[ "$(lipo -archs "$lib")" == *" "* ]]; then
        lipo -thin "$arch" "$lib" -output "$lib.thin" && mv "$lib.thin" "$lib"
    fi
done

ICNS_SOURCE="../src/Translator/Assets/Branding/Translator.icns"
ICON_SOURCE="../src/Translator/Assets/Branding/app_icon_macos.png"
if [[ -f "$ICNS_SOURCE" ]]; then
    cp "$ICNS_SOURCE" Translator.app/Contents/Resources/App.icns
elif [[ -f "$ICON_SOURCE" ]]; then
    ICONSET_DIR="App.iconset"
    rm -rf "$ICONSET_DIR"
    mkdir -p "$ICONSET_DIR"
    sips -z 16 16     "$ICON_SOURCE" --out "$ICONSET_DIR/icon_16x16.png" >/dev/null
    sips -z 32 32     "$ICON_SOURCE" --out "$ICONSET_DIR/icon_16x16@2x.png" >/dev/null
    sips -z 32 32     "$ICON_SOURCE" --out "$ICONSET_DIR/icon_32x32.png" >/dev/null
    sips -z 64 64     "$ICON_SOURCE" --out "$ICONSET_DIR/icon_32x32@2x.png" >/dev/null
    sips -z 128 128   "$ICON_SOURCE" --out "$ICONSET_DIR/icon_128x128.png" >/dev/null
    sips -z 256 256   "$ICON_SOURCE" --out "$ICONSET_DIR/icon_128x128@2x.png" >/dev/null
    sips -z 256 256   "$ICON_SOURCE" --out "$ICONSET_DIR/icon_256x256.png" >/dev/null
    sips -z 512 512   "$ICON_SOURCE" --out "$ICONSET_DIR/icon_256x256@2x.png" >/dev/null
    sips -z 512 512   "$ICON_SOURCE" --out "$ICONSET_DIR/icon_512x512.png" >/dev/null
    sips -z 1024 1024 "$ICON_SOURCE" --out "$ICONSET_DIR/icon_512x512@2x.png" >/dev/null
    iconutil -c icns "$ICONSET_DIR" -o Translator.app/Contents/Resources/App.icns
    rm -rf "$ICONSET_DIR"
fi

sed "s/Translator_VERSION/$VERSION/g" resources/app/App.plist > Translator.app/Contents/Info.plist
find resources/app -maxdepth 1 -type d -name "*.lproj" -exec cp -R {} Translator.app/Contents/Resources/ \;

sign_args=(--force --sign "${CODESIGN_IDENTITY:--}")
if [[ -n "${CODESIGN_IDENTITY:-}" ]]; then
    sign_args+=(--options runtime --timestamp)
fi
while IFS= read -r file; do
    if [[ "$file" != "Translator.app/Contents/MacOS/Translator" ]] && file -b "$file" | grep -q '^Mach-O'; then
        codesign "${sign_args[@]}" "$file"
    fi
done < <(find Translator.app/Contents -type f | awk '{ print gsub("/", "/"), $0 }' | sort -rn | cut -d' ' -f2-)
codesign "${sign_args[@]}" Translator.app
codesign --verify --deep --strict Translator.app

ditto -c -k --sequesterRsrc --keepParent Translator.app "Translator_$VERSION.$RUNTIME.zip"

DMG_NAME="Translator_$VERSION.$RUNTIME.dmg"
rm -f "$DMG_NAME"
DMG_SOURCE="$(mktemp -d "${TMPDIR:-/tmp}/translator-dmg-source.XXXXXX")"
cleanup() { rm -rf "$DMG_SOURCE"; }
trap cleanup EXIT

cp -R "Translator.app" "$DMG_SOURCE/"
ln -s /Applications "$DMG_SOURCE/Applications"

create_dmg() {
    hdiutil create -volname "Translator" -srcfolder "$DMG_SOURCE" -ov -format ULMO "$DMG_NAME"
}

attempt=1
max_attempts=3
until create_dmg; do
    if [ "$attempt" -ge "$max_attempts" ]; then
        echo "Failed to create DMG after $attempt attempts."
        exit 1
    fi
    sleep 5
    attempt=$((attempt + 1))
done

if [[ -n "${CODESIGN_IDENTITY:-}" ]]; then
    codesign --force --timestamp --sign "$CODESIGN_IDENTITY" "$DMG_NAME"
fi

echo "Done packaging for $RUNTIME. Zip and DMG created."
