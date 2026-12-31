#!/bin/sh
# Gets 7z.sfx, the small Windows program in front of self-extracting files, into native/sfx/. It comes from the official 7-Zip
# installer for Windows, because it cannot be built on other systems. It is the same file for all of them.
# Usage: scripts/fetch-sfx.sh [path/to/7z2606-x64.exe]
set -eu

url=https://github.com/ip7z/7zip/releases/download/26.06/7z2606-x64.exe
sha256=9b697f65ecc2d9b0152f5ee96d72dde522a7827690349d9307935dacf40f42ec
sfx_sha256=73af2700392aa92bc9342ae63844dfeed157d8d68bd356326a9bddb5e9e312d7
# Where the 7z archive in the installer starts. bsdtar does not look for it behind the program.
offset=45568

root=$(cd "$(dirname "$0")/.." && pwd)
cache=$root/.cache
installer=${1:-$cache/7z2606-x64.exe}

check() {
  if command -v sha256sum >/dev/null 2>&1; then
    actual=$(sha256sum "$2" | cut -d ' ' -f 1)
  else
    actual=$(shasum -a 256 "$2" | cut -d ' ' -f 1)
  fi
  # Git Bash puts a backslash first if the path has one.
  [ "${actual#\\}" = "$1" ] || { echo "error: checksum mismatch for $2" >&2; exit 1; }
}

mkdir -p "$cache"
if [ ! -f "$installer" ]; then
  curl -fL --proto '=https' --retry 4 --retry-all-errors -o "$installer.part" "$url"
  mv "$installer.part" "$installer"
fi
check "$sha256" "$installer"

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
if command -v 7z >/dev/null 2>&1; then
  7z e -bd -y -o"$work" "$installer" 7z.sfx >/dev/null
else
  tail -c "+$((offset + 1))" "$installer" >"$work/installer.7z"
  if [ "$(uname -s)" = Darwin ]; then
    /usr/bin/tar -xf "$work/installer.7z" -C "$work" 7z.sfx
  elif command -v bsdtar >/dev/null 2>&1; then
    bsdtar -xf "$work/installer.7z" -C "$work" 7z.sfx
  else
    echo "error: install bsdtar (libarchive-tools) or 7z to unpack the installer" >&2
    exit 1
  fi
fi
check "$sfx_sha256" "$work/7z.sfx"

mkdir -p "$root/native/sfx"
cp "$work/7z.sfx" "$root/native/sfx/7z.sfx"
echo "got $root/native/sfx/7z.sfx"
