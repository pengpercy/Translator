#!/usr/bin/env bash

set -e
set -o
set -u
set pipefail

arch=
appimage_arch=
target=
case "$RUNTIME" in
    linux-x64)
        arch=amd64
        appimage_arch=x86_64
        target=x86_64;;
    linux-arm64)
        arch=arm64
        appimage_arch=aarch64
        target=aarch64;;
    *)
        echo "Unknown runtime $RUNTIME"; exit 1;;
esac

host_arch=$(uname -m)
case "$host_arch" in
    x86_64|aarch64) ;;
    *) echo "Unsupported packaging host architecture: $host_arch"; exit 1;;
esac
APPIMAGETOOL_URL="https://github.com/AppImage/appimagetool/releases/download/continuous/appimagetool-$host_arch.AppImage"

cd build

ICON_SOURCE="../src/Translator/Assets/Branding/app_icon_linux.png"
ICON_OUT="resources/_common/icons/Translator.png"
mkdir -p "resources/_common/icons"

if [[ -f "$ICON_SOURCE" ]]; then
    if command -v ffmpeg >/dev/null 2>&1; then
        ffmpeg -y -hide_banner -loglevel error -i "$ICON_SOURCE" -vf "scale=256:256:flags=lanczos" -frames:v 1 "$ICON_OUT"
    else
        cp "$ICON_SOURCE" "$ICON_OUT"
    fi
fi

if [[ ! -f "appimagetool" ]]; then
    curl -fL -o appimagetool "$APPIMAGETOOL_URL"
    chmod +x appimagetool
fi

rm -f Translator/*.dbg
chmod +x Translator/Translator

rm -rf Translator.AppDir
mkdir -p Translator.AppDir/opt
mkdir -p Translator.AppDir/usr/share/metainfo
mkdir -p Translator.AppDir/usr/share/applications

cp -r Translator Translator.AppDir/opt/Translator
desktop-file-install resources/_common/applications/Translator.desktop --dir Translator.AppDir/usr/share/applications \
    --set-icon com.Translator.app --set-key=Exec --set-value=AppRun
mv Translator.AppDir/usr/share/applications/{Translator,com.Translator.app}.desktop
if [[ -f resources/_common/icons/Translator.png ]]; then
    cp resources/_common/icons/Translator.png Translator.AppDir/com.Translator.app.png
fi
ln -rsf Translator.AppDir/opt/Translator/Translator Translator.AppDir/AppRun
ln -rsf Translator.AppDir/usr/share/applications/com.Translator.app.desktop Translator.AppDir
cp resources/appimage/Translator.appdata.xml Translator.AppDir/usr/share/metainfo/com.Translator.app.appdata.xml

chmod -R a+rX Translator.AppDir
ARCH="$appimage_arch" ./appimagetool -v Translator.AppDir "Translator-$VERSION.linux.$appimage_arch.AppImage"

rm -rf resources/deb/opt resources/deb/usr
mkdir -p resources/deb/opt/Translator/
mkdir -p resources/deb/usr/bin
mkdir -p resources/deb/usr/share/applications
mkdir -p resources/deb/usr/share/icons
cp -a Translator/. resources/deb/opt/Translator/
ln -rsf resources/deb/opt/Translator/Translator resources/deb/usr/bin
cp -r resources/_common/applications resources/deb/usr/share
cp -r resources/_common/icons resources/deb/usr/share

installed_size=$(du -sk resources/deb | cut -f1)
sed -i -e "s/^Version:.*/Version: $VERSION/" \
    -e "s/^Architecture:.*/Architecture: $arch/" \
    -e "s/^Installed-Size:.*/Installed-Size: $installed_size/" \
    resources/deb/DEBIAN/control

dpkg-deb -Zxz --root-owner-group --build resources/deb "Translator_$VERSION-1_$arch.deb"

rpmbuild -bb --target="$target" resources/rpm/SPECS/build.spec --define "_topdir $(pwd)/resources/rpm" --define "_version $VERSION"
mv "resources/rpm/RPMS/$target/Translator-$VERSION-1.$target.rpm" ./
