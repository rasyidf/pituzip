#!/bin/sh
# Builds dist/PituZip.app and a disk image for this Mac's architecture.
# Needs native/<rid>/7z.so from scripts/build-engine.sh.
set -eu

root=$(cd "$(dirname "$0")/.." && pwd)
cd "$root"

[ "$(uname -s)" = Darwin ] || { echo "error: run this on macOS" >&2; exit 1; }
case $(uname -m) in
  arm64) rid=osx-arm64 ;;
  x86_64) rid=osx-x64 ;;
  *) echo "error: unsupported architecture $(uname -m)" >&2; exit 1 ;;
esac
[ -f "native/$rid/7z.so" ] || { echo "error: run scripts/build-engine.sh first" >&2; exit 1; }

project=src/SevenZip.App/SevenZip.App.csproj
version=$(dotnet msbuild "$project" -getProperty:Version)
app="$root/dist/PituZip.app"
# No version in the name, so links to the latest release keep working.
dmg="$root/dist/PituZip-macos-${rid#osx-}.dmg"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

# One file for all managed code: a bundle's signature must cover everything beside the executable.
# 7z.so stays separate, so users can replace the LGPL engine.
dotnet publish "$project" -c Release -r "$rid" --self-contained -o "$work/publish" \
  -p:PublishSingleFile=true -p:PublishReadyToRun=true -p:DebugType=embedded \
  -p:PublishDocumentationFiles=false -p:PublishReferencesDocumentationFiles=false

# Without it the app starts, but cannot open anything.
[ -f "$work/publish/7z.so" ] || { echo "error: 7z.so is missing from the package" >&2; exit 1; }

rm -rf "$app" "$dmg"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources/licenses"
mv "$work/publish/licenses/7zip" "$app/Contents/Resources/licenses/7zip"
rmdir "$work/publish/licenses"
cp -R "$work/publish/" "$app/Contents/MacOS/"

plist="$app/Contents/Info.plist"
cp packaging/macos/Info.plist "$plist"
plutil -replace CFBundleShortVersionString -string "$version" "$plist"
plutil -replace CFBundleVersion -string "$version" "$plist"
cp packaging/macos/AppIcon.icns "$app/Contents/Resources/"

scripts/collect-licenses.sh "$app/Contents/Resources/licenses" macos

# Ad-hoc signature: enough to run on this Mac. Sharing the app needs a Developer ID and notarization.
find "$app/Contents/MacOS" -type f ! -name SevenZip.App -exec codesign --force --sign - {} +
codesign --force --sign - "$app"
codesign --verify --deep --strict "$app"

mkdir "$work/image"
cp -R "$app" "$work/image/"
ln -s /Applications "$work/image/Applications"
hdiutil create -quiet -volname "PituZip" -srcfolder "$work/image" -format UDZO "$dmg"

echo "built $app"
echo "built $dmg"
