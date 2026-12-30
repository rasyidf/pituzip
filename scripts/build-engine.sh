#!/bin/sh
# Builds the 7-Zip engine library into native/<rid>/ on macOS and Linux. On Windows use build-engine.ps1.
# Usage: scripts/build-engine.sh [path/to/7z2606-src.7z]
set -eu

url=https://github.com/ip7z/7zip/releases/download/26.06/7z2606-src.7z
sha256=e0364d39e8208557d939472c9a12d02ed1c12f45ca402e3b408bcaa63b36dd93

root=$(cd "$(dirname "$0")/.." && pwd)

# The plain x64 Linux makefile leaves out assembler code, which needs a tool distributions do not have.
case $(uname -s)-$(uname -m) in
  Darwin-arm64) rid=osx-arm64 makefile=cmpl_mac_arm64.mak output=m_arm64 ;;
  Darwin-x86_64) rid=osx-x64 makefile=cmpl_mac_x64.mak output=m_x64 ;;
  Linux-x86_64) rid=linux-x64 makefile=cmpl_gcc.mak output=g ;;
  Linux-aarch64) rid=linux-arm64 makefile=cmpl_gcc_arm64.mak output=g_arm64 ;;
  *) echo "error: unsupported system $(uname -s) $(uname -m)" >&2; exit 1 ;;
esac

cache=$root/.cache
archive=${1:-$cache/7z2606-src.7z}
mkdir -p "$cache"
if [ ! -f "$archive" ]; then
  curl -fL --proto '=https' --retry 4 --retry-all-errors -o "$archive.part" "$url"
  mv "$archive.part" "$archive"
fi
if command -v sha256sum >/dev/null 2>&1; then
  echo "$sha256  $archive" | sha256sum -c -
else
  echo "$sha256  $archive" | shasum -a 256 -c -
fi || { echo "error: checksum mismatch for $archive" >&2; exit 1; }

src=$cache/7z2606-src
rm -rf "$src"
mkdir -p "$src"
if [ "$(uname -s)" = Darwin ]; then
  # macOS tar (libarchive) reads .7z, so no 7-Zip install is needed.
  /usr/bin/tar -xf "$archive" -C "$src"
elif command -v bsdtar >/dev/null 2>&1; then
  bsdtar -xf "$archive" -C "$src"
elif command -v 7z >/dev/null 2>&1; then
  7z x -bd -o"$src" "$archive" >/dev/null
else
  echo "error: install bsdtar (libarchive-tools) or 7z to unpack the engine source" >&2
  exit 1
fi

make -C "$src/CPP/7zip/Bundles/Format7zF" -f "../../$makefile" \
  -j"$(getconf _NPROCESSORS_ONLN)" >"$cache/build.log" 2>&1 || { tail -n 30 "$cache/build.log" >&2; exit 1; }

out=$root/native/$rid
mkdir -p "$out/licenses/7zip"
cp "$src/CPP/7zip/Bundles/Format7zF/b/$output/7z.so" "$out/7z.so"
cp "$src/DOC/License.txt" "$src/DOC/copying.txt" "$src/DOC/unRarLicense.txt" "$out/licenses/7zip/"
echo "built $out/7z.so"
