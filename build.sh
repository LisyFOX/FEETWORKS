#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
mkdir -p build
ml="$1/MelonLoader"
d="$ml/Managed"
for required in "$ml/MelonLoader.dll" "$d/Assembly-CSharp.dll" "$d/UnityEngine.CoreModule.dll" "$d/UnhollowerBaseLib.dll"; do
  [[ -f "$required" ]] || { echo "Missing $required. Complete first launch with MelonLoader 0.5.7."; exit 1; }
done
refs=()
for dll in "$ml/MelonLoader.dll" "$d"/{Assembly-CSharp,TextMeshPro-1.0.55.2017.2.0b12,UnityEngine.UI,UnityEngine.UIModule,UnityEngine.TextRenderingModule,UnityEngine.CoreModule,UnityEngine.PhysicsModule,UnityEngine.AnimationModule,UnityEngine.InputModule,UnhollowerBaseLib,UnhollowerRuntimeLib,Il2Cppmscorlib,UnityEngine.SharedInternalsModule}.dll; do
  if [[ -f "$dll" ]]; then refs+=("-r:$dll"); fi
done
sdk=$(dotnet --list-sdks | tail -1 | awk '{gsub(/[][]/,"",$2); print $2 "/" $1}')
fx=/usr/lib/mono/4.7.2-api
dotnet "$sdk/Roslyn/bincore/csc.dll" -nologo -noconfig -nostdlib -langversion:7.3 -target:library -optimize+ -deterministic -out:build/FEETWORKS.dll -r:"$fx"/{mscorlib,System,System.Core}.dll "${refs[@]}" src/*.cs
