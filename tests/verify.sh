#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
game="${BONEWORKS_DIR:-/media/gamedisk/Steam Library/steamapps/common/BONEWORKS/BONEWORKS}"
mcs -sdk:4.7.2 -out:build/verify.exe -r:"$game/MelonLoader/Mono.Cecil.dll" tests/Verify.cs
MONO_PATH="$game/MelonLoader" mono build/verify.exe "$game" build/FEETWORKS.dll
