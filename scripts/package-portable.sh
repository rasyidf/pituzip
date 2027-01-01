#!/bin/sh
# Builds dist/PituZip-linux-<arch>.tar.gz on Linux and dist/PituZip-windows-x64.zip on Windows (Git Bash).
# Needs the engine from scripts/build-engine.sh or scripts/build-engine.ps1, and 7z.sfx from scripts/fetch-sfx.sh.
set -eu

root=$(cd "$(dirname "$0")/.." && pwd)
cd "$root"

case $(uname -s)-$(uname -m) in
  Linux-x86_64) rid=linux-x64 platform=linux library=7z.so ;;
  Linux-aarch64) rid=linux-arm64 platform=linux library=7z.so ;;
  MINGW*-x86_64 | MSYS*-x86_64) rid=win-x64 platform=win32 library=7z.dll ;;
  *) echo "error: unsupported system $(uname -s) $(uname -m)" >&2; exit 1 ;;
esac
[ -f "native/$rid/$library" ] || { echo "error: build the engine first" >&2; exit 1; }
[ -f native/sfx/7z.sfx ] || { echo "error: run scripts/fetch-sfx.sh first" >&2; exit 1; }

if [ "$platform" = win32 ]; then
  # Visual Studio looks for vswhere on the PATH. If it is not there, the error message ends up in the linker command.
  PATH="$PATH:$(cygpath -F 42)/Microsoft Visual Studio/Installer" # 42 is "Program Files (x86)".
  export PATH
fi

app=dist/PituZip
rm -rf "$app"
mkdir -p dist

# The app is compiled to machine code, which needs clang or the C++ tools of Visual Studio.
# The engine stays a separate file, so users can replace it (LGPL).
dotnet publish src/PituZip.App/PituZip.App.csproj -c Release -r "$rid" -o "$app" \
  -p:PublishDocumentationFiles=false -p:PublishReferencesDocumentationFiles=false
# Without it the app starts, but cannot open anything.
[ -f "$app/$library" ] || { echo "error: $library is missing from the package" >&2; exit 1; }
[ -f "$app/7z.sfx" ] || { echo "error: 7z.sfx is missing from the package" >&2; exit 1; }
rm -f "$app"/*.pdb "$app"/*.dbg "$app"/*.xml # Debug and documentation files of the libraries.
scripts/collect-licenses.sh "$app/licenses" "$platform"

# No version in the names, so links to the latest release keep working.
if [ "$platform" = win32 ]; then
  mv "$app/PituZip.App.exe" "$app/PituZip.exe"
  # For the command line. A terminal that looks for "pituzip" takes the .com before the .exe.
  console=$(mktemp -d)
  trap 'rm -rf "$console"' EXIT
  dotnet publish src/PituZip.Console/PituZip.Console.csproj -c Release -r "$rid" -o "$console" \
    -p:PublishDocumentationFiles=false -p:PublishReferencesDocumentationFiles=false
  mv "$console/PituZip.Console.exe" "$app/PituZip.com"
  output=dist/PituZip-windows-x64.zip
  rm -f "$output"
  powershell -NoProfile -Command "Compress-Archive -Path '$app' -DestinationPath '$output'"
else
  mv "$app/PituZip.App" "$app/pituzip"
  cp packaging/linux/pituzip.desktop packaging/linux/install.sh "$app/"
  cp docs/images/icon.png "$app/pituzip.png"
  chmod 755 "$app/pituzip" "$app/install.sh"
  output=dist/PituZip-$rid.tar.gz
  tar -czf "$output" -C dist --owner=0 --group=0 PituZip
fi
echo "built $output"
