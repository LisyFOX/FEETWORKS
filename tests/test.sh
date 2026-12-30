#!/usr/bin/env bash
set -eu
cd "$(dirname "$0")/.."
game="${BONEWORKS_DIR:-/media/gamedisk/Steam Library/steamapps/common/BONEWORKS/BONEWORKS}"
gen="$game/MelonLoader/Dependencies/Il2CppAssemblyGenerator"
d="$gen/UnityDependencies"
refs=("-r:$gen/Cpp2IL/cpp2il_out/TextMeshPro-1.0.55.2017.2.0b12.dll" "-r:$game/MelonLoader/MelonLoader.dll" "-r:$gen/Cpp2IL/cpp2il_out/UnityEngine.UI.dll" "-r:$gen/Cpp2IL/cpp2il_out/Assembly-CSharp.dll" "-r:$game/MelonLoader/Managed/UnhollowerBaseLib.dll")
for dll in "$d"/UnityEngine.{UIModule,TextRenderingModule,CoreModule,PhysicsModule,AnimationModule,InputModule,SharedInternalsModule}.dll; do
  refs+=("-r:$dll")
done
mkdir -p build
mcs -sdk:4.7.2 -langversion:7.2 -define:OFFLINE_TEST -out:build/checks.exe "${refs[@]}" src/*.cs tests/Checks.cs
tmp=$(mktemp -d)
trap 'rm -rf -- "$tmp"' EXIT
for ref in "${refs[@]}"; do ln -s "${ref#-r:}" "$tmp/"; done
MONO_PATH="$tmp" mono build/checks.exe
mcs -sdk:4.7.2 -out:build/skin-checks.exe src/Skin.cs tests/SkinChecks.cs
mono build/skin-checks.exe
