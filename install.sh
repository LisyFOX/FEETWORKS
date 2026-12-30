#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
game="${BONEWORKS_DIR:-/media/gamedisk/Steam Library/steamapps/common/BONEWORKS/BONEWORKS}"
[[ -f "$game/BONEWORKS.exe" && -f "$game/GameAssembly.dll" ]] || { echo "Set BONEWORKS_DIR to the directory containing BONEWORKS.exe"; exit 1; }
[[ -w "$game" ]] || { echo "No write access to $game"; exit 1; }
if pgrep -if '(^|[/\\ ])BONEWORKS\.exe( |$)' >/dev/null; then echo "Close BONEWORKS first."; exit 1; fi
if [[ ! -f "$game/MelonLoader/MelonLoader.dll" ]]; then
  [[ ! -e "$game/version.dll" && ! -e "$game/MelonLoader" ]] || { echo "Existing loader or proxy detected. Leaving it unchanged."; exit 1; }
  stage=$(mktemp -d)
  trap 'rm -rf -- "$stage"' EXIT
  if [[ -n "${MELON_ZIP:-}" ]]; then
    cp "$MELON_ZIP" "$stage/ml.zip"
  else
    curl -fsSL --retry 2 --proto '=https' --proto-redir '=https' https://github.com/LavaGang/MelonLoader/releases/download/v0.5.7/MelonLoader.x64.zip -o "$stage/ml.zip"
  fi
  unzip -q "$stage/ml.zip" -d "$stage/extracted"
  root="$stage/extracted"
  [[ -f "$root/version.dll" && -f "$root/MelonLoader/MelonLoader.dll" ]] || { echo "Unexpected archive layout"; exit 1; }
  cp -R "$root/MelonLoader" "$game/"
  cp "$root/version.dll" "$game/"
  echo "Installed MelonLoader 0.5.7 x64."
fi
if [[ ! -f "$game/MelonLoader/Managed/Assembly-CSharp.dll" ]]; then
  echo 'In Steam > BONEWORKS > Properties > Launch Options add this before any existing command, using %command% only once'
  echo 'WINEDLLOVERRIDES="version=n,b" %command%'
  echo "Launch the game online, wait for the menu, quit and rerun this script."
  exit 0
fi
./build.sh "$game"
mkdir -p "$game/Mods"
if [[ -f "$game/Mods/Footwork.dll" ]]; then
  backup=$(mktemp "$game/Mods/Footwork.dll.XXXXXX.disabled")
  mv -- "$game/Mods/Footwork.dll" "$backup"
  echo "Saved previous Footwork mod at $backup"
fi
install -m 644 build/FEETWORKS.dll "$game/Mods/FEETWORKS.dll"
echo "Installed FEETWORKS. In a loaded level open the quick wheel, select FEETWORKS, then Calibrate."
