#!/bin/sh
# Builds dist/PituZip.app and a disk image for this Mac's architecture.
# Needs native/<rid>/7z.so from scripts/build-engine.sh, and native/sfx/7z.sfx from scripts/fetch-sfx.sh.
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
[ -f native/sfx/7z.sfx ] || { echo "error: run scripts/fetch-sfx.sh first" >&2; exit 1; }

project=src/PituZip.App/PituZip.App.csproj
version=$(dotnet msbuild "$project" -getProperty:Version)
app="$root/dist/PituZip.app"
# No version in the name, so links to the latest release keep working.
dmg="$root/dist/PituZip-macos-${rid#osx-}.dmg"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

# The app is compiled to machine code. 7z.so stays separate, so users can replace the LGPL engine.
dotnet publish "$project" -c Release -r "$rid" -o "$work/publish" \
  -p:PublishDocumentationFiles=false -p:PublishReferencesDocumentationFiles=false

rm -rf "$work/publish"/*.dSYM "$work/publish"/*.pdb # For debuggers, and larger than the app.
# Without it the app starts, but cannot open anything.
[ -f "$work/publish/7z.so" ] || { echo "error: 7z.so is missing from the package" >&2; exit 1; }
[ -f "$work/publish/7z.sfx" ] || { echo "error: 7z.sfx is missing from the package" >&2; exit 1; }

rm -rf "$app" "$dmg"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources/licenses"
mv "$work/publish/licenses/7zip" "$app/Contents/Resources/licenses/7zip"
rmdir "$work/publish/licenses"
# A Windows program is only data here, and the signature does not allow data beside the app.
mv "$work/publish/7z.sfx" "$app/Contents/Resources/7z.sfx"
cp -R "$work/publish/" "$app/Contents/MacOS/"
mv "$app/Contents/MacOS/PituZip.App" "$app/Contents/MacOS/PituZip"

plist="$app/Contents/Info.plist"
cp packaging/macos/Info.plist "$plist"
plutil -replace CFBundleShortVersionString -string "$version" "$plist"
plutil -replace CFBundleVersion -string "$version" "$plist"
cp packaging/macos/AppIcon.icns "$app/Contents/Resources/"

scripts/collect-licenses.sh "$app/Contents/Resources/licenses" macos

# Ad-hoc signature: enough to run on this Mac. Sharing the app needs a Developer ID and notarization.
find "$app/Contents/MacOS" -type f ! -name PituZip -exec codesign --force --sign - {} +
codesign --force --sign - "$app"
codesign --verify --deep --strict "$app"

mkdir "$work/image"
cp -R "$app" "$work/image/"
ln -s /Applications "$work/image/Applications"
hdiutil create -quiet -volname "PituZip" -srcfolder "$work/image" -format UDZO "$dmg"

echo "built $app"
echo "built $dmg"
