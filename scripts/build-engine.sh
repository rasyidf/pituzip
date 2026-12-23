#!/bin/sh
# Builds the 7-Zip engine library into native/<rid>/ (macOS only for now).
# Usage: scripts/build-engine.sh [path/to/7z2606-src.7z]
set -eu

url=https://github.com/ip7z/7zip/releases/download/26.06/7z2606-src.7z
sha256=e0364d39e8208557d939472c9a12d02ed1c12f45ca402e3b408bcaa63b36dd93

root=$(cd "$(dirname "$0")/.." && pwd)

[ "$(uname -s)" = Darwin ] || { echo "error: only macOS is supported by this script" >&2; exit 1; }
case $(uname -m) in
  arm64) arch=arm64 rid=osx-arm64 ;;
  x86_64) arch=x64 rid=osx-x64 ;;
  *) echo "error: unsupported architecture $(uname -m)" >&2; exit 1 ;;
esac

cache=$root/.cache
archive=${1:-$cache/7z2606-src.7z}
mkdir -p "$cache"
if [ ! -f "$archive" ]; then
  curl -fL --proto '=https' --retry 4 --retry-all-errors -o "$archive.part" "$url"
  mv "$archive.part" "$archive"
fi
echo "$sha256  $archive" | shasum -a 256 -c - || { echo "error: checksum mismatch for $archive" >&2; exit 1; }

src=$cache/7z2606-src
rm -rf "$src"
mkdir -p "$src"
# macOS tar (libarchive) reads .7z, so no 7-Zip install is needed.
/usr/bin/tar -xf "$archive" -C "$src"

make -C "$src/CPP/7zip/Bundles/Format7zF" -f "../../cmpl_mac_$arch.mak" \
  -j"$(sysctl -n hw.ncpu)" >"$cache/build.log" 2>&1 || { tail -n 30 "$cache/build.log" >&2; exit 1; }

out=$root/native/$rid
mkdir -p "$out/licenses/7zip"
cp "$src/CPP/7zip/Bundles/Format7zF/b/m_$arch/7z.so" "$out/7z.so"
cp "$src/DOC/License.txt" "$src/DOC/copying.txt" "$src/DOC/unRarLicense.txt" "$out/licenses/7zip/"
echo "built $out/7z.so"
