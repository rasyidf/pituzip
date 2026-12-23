#!/bin/sh
# Installs PituZip for the current user, without administrator rights. Run it again to update.
# To remove it: ./install.sh --remove
set -eu

data=${XDG_DATA_HOME:-$HOME/.local/share}
app=$data/pituzip
bin=$HOME/.local/bin
entry=$data/applications/pituzip.desktop
icon=$data/icons/hicolor/256x256/apps/pituzip.png

if [ "${1:-}" = --remove ]; then
  rm -rf "$app"
  rm -f "$bin/pituzip" "$entry" "$icon"
  echo "PituZip was removed."
  exit 0
fi

source=$(cd "$(dirname "$0")" && pwd)
[ "$source" != "$app" ] || { echo "error: run this from the unpacked download" >&2; exit 1; }

rm -rf "$app"
mkdir -p "$app" "$bin" "$(dirname "$entry")" "$(dirname "$icon")"
cp -R "$source/." "$app/"
ln -sf "$app/pituzip" "$bin/pituzip"
cp "$source/pituzip.png" "$icon"
# The full path, as desktops do not always search ~/.local/bin.
sed "s|^Exec=pituzip|Exec=\"$app/pituzip\"|" "$source/pituzip.desktop" >"$entry"
if command -v update-desktop-database >/dev/null 2>&1; then
  update-desktop-database "$(dirname "$entry")" || true
fi
echo "PituZip is installed. Start it from the app menu, or run $bin/pituzip"
