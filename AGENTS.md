# FEETWORKS contributor guide

FEETWORKS is a C# full-body tracking mod for the Steam version of BONEWORKS. It uses SteamVR, Unity IL2CPP and MelonLoader 0.5.7 with Unhollower. See [README.md](README.md) for Proton setup, calibration and controls.

## Where to make changes

| Files under `src/` | Responsibility |
| --- | --- |
| `Mod.cs`, `Menu.cs` | MelonLoader lifecycle, settings, radial menu and headset feedback |
| `Tracking.cs`, `Rig.cs`, `Walking.cs` | OpenVR poses, role assignment, height correction, leg IK and joystick transitions |
| `Skin.cs`, `Mirror.cs`, `Preview.cs` | First-person mesh bindings, calibration mirror and tracker spheres |
| `Physics.cs`, `Combat.cs`, `Hitboxes.cs` | Leg bodies, boot geometry, climbing, strikes and visual diagnostics |

Keep new classes in the `FEETWORKS` namespace. The build scripts compile `src/*.cs` directly. Production uses Roslyn with C# 7.3 and Mono's .NET Framework 4.7.2 reference assemblies. Offline tests use `mcs` with C# 7.2. Keep shared code compatible with both compilers. Use `OFFLINE_TEST` for differences in generated bindings and exercise the same gameplay logic in both builds.

## Behavior to preserve

- Support partial tracker setups. Bind roles by serial at calibration and use the game's height and floor settings. Losing a foot pose should disable that leg's added physics and allow recovery.
- Keep head, hands and the original skeleton under game control. Apply tracked poses through replacement mesh bindings. Restore bindings and release mod-owned objects on stop, recalibration and scene changes.
- Keep pose solving in `OnLateUpdate` and rigidbody work in `OnFixedUpdate`. Avoid per-frame object creation and scene searches.
- Each tracked leg has a thigh capsule, shin capsule and boot box. Keep boot markers and diagnostic visuals free of active colliders. Derive outlines from the actual physics shapes.
- Preserve the shared strike cooldown per leg. Exclude self-hits and passive contact. Joystick walking with planted feet suspends tracked attacks, climbing support and spring boosts.
- Keep kick assist usable with small movements. Distinguish an attack sent to a receiver from a measured health decrease in diagnostics.
- Expose gameplay toggles through the VR wheel. Persist choices in `UserData/FEETWORKS.ini` and preserve migration from `Footwork.ini`. Update the README when controls or defaults change.

## Build and verify

Run from the repository root. Set `BONEWORKS_DIR` to the absolute directory containing `BONEWORKS.exe`. The commands below use the scripts' default Steam library unless the variable is already set.

```bash
export BONEWORKS_DIR="${BONEWORKS_DIR:-/media/gamedisk/Steam Library/steamapps/common/BONEWORKS/BONEWORKS}"
./build.sh "$BONEWORKS_DIR"
./tests/verify.sh
./tests/test.sh
python3 tests/check_metadata.py
```

The build produces `build/FEETWORKS.dll`. Run verification after a successful build so it checks the current DLL. The scripts need locally generated MelonLoader assemblies and the game's IL2CPP metadata. If these are missing, see the first-launch instructions in the README. Keep game binaries, generated assemblies, personal settings and tracker logs out of Git.

Add regression checks to `tests/Checks.cs` for gameplay logic or `tests/SkinChecks.cs` for mesh bindings. For installer changes, run `./tests/install.sh` to exercise loader setup in a temporary directory.

## In-game verification

`./install.sh` modifies the game directory. Use it for deployment with BONEWORKS closed. The build and offline checks above leave the game installation untouched.

For tracking or combat changes, check the first-person body as well as the calibration mirror. Test each leg, joystick transitions, tracker loss and Stop FBT. Use **FEETWORKS → Options → Hitboxes** and `MelonLoader/Latest.log` to distinguish contacts, sweeps and confirmed damage. Report which checks ran and which behaviors still need a headset test.
