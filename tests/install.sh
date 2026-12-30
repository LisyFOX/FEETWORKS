#!/usr/bin/env bash
# Exercise the installer offline against a throwaway directory, never the game.
set -euo pipefail
cd "$(dirname "$0")/.."
tmp=$(mktemp -d)
trap 'rm -rf -- "$tmp"' EXIT
export BONEWORKS_DIR="$tmp/mock game"
export MELON_ZIP="$tmp/loader.zip"
mkdir -p "$BONEWORKS_DIR" "$tmp/archive/MelonLoader"
touch "$BONEWORKS_DIR/BONEWORKS.exe" "$BONEWORKS_DIR/GameAssembly.dll"
touch "$tmp/archive/MelonLoader/MelonLoader.dll" "$tmp/archive/version.dll"
(cd "$tmp/archive" && zip -qr "$MELON_ZIP" .)
echo 'preserve' > "$BONEWORKS_DIR/version.dll"
if ./install.sh; then exit 1; fi
grep -qx 'preserve' "$BONEWORKS_DIR/version.dll"
rm "$BONEWORKS_DIR/version.dll"
./install.sh
test -f "$BONEWORKS_DIR/MelonLoader/MelonLoader.dll"
test -f "$BONEWORKS_DIR/version.dll"
rm "$MELON_ZIP"
./install.sh
echo 'Installer first stage and existing proxy checks passed'
