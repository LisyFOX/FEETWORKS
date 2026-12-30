# FEETWORKS for BONEWORKS

Experimental C# MelonLoader mod for the Steam PC game under SteamVR. It tracks the lower body while the game continues to handle head, hands, movement and climbing grips. The two optional experiments start disabled. No level edits or extra holds are required.

## Installation on Linux with Proton

Close BONEWORKS and run `./install.sh` from this folder. The default game directory is `/media/gamedisk/Steam Library/steamapps/common/BONEWORKS/BONEWORKS`. For another path, set `BONEWORKS_DIR` to the directory containing BONEWORKS.exe. The script uses curl, unzip and the .NET SDK's Roslyn compiler and Mono's .NET Framework 4.7.2 reference assemblies. It can also use an existing official x64 zip via `MELON_ZIP`.

Upgrading from Footwork? The installer saves `Mods/Footwork.dll` with a disabled extension to prevent double loading. On first launch FEETWORKS copies `UserData/Footwork.ini` if `UserData/FEETWORKS.ini` is absent. If you install manually, move the old DLL out of Mods before launching.

1. The first run installs [MelonLoader 0.5.7 x64](https://github.com/LavaGang/MelonLoader/releases/tag/v0.5.7) if absent. It leaves an existing loader in place. This mod targets the 0.5.x Unhollower API.
2. On Proton, use `WINEDLLOVERRIDES="version=n,b" %command%` in Steam's BONEWORKS launch options. Preserve any other overrides you rely on. Launch online and let the loader finish generating files. The first launch can take several minutes. Exit at the menu.
3. Run `./install.sh` again. It compiles against your own MelonLoader/Managed assemblies and installs only Mods/FEETWORKS.dll. For build only, use `./build.sh "$BONEWORKS_DIR"`. No game assemblies are distributed.
4. Launch with SteamVR trackers awake. See MelonLoader/Latest.log for diagnostics. If the game does not load, remove Mods/FEETWORKS.dll to isolate the loader. If no log appears, check version.dll and Steam launch options. If generation fails, check the last lines of the log before changing the Proton prefix.

Remove Mods/FEETWORKS.dll to uninstall the mod. Its optional settings live in UserData/FEETWORKS.ini. The loader can remain installed for other mods.

## In-headset menu

In a playable level, open the standard BONEWORKS quick wheel and select **FEETWORKS**. If the wheel closes on release, open it again within 15 seconds. If other mods fill the wheel, hold the wheel controller’s thumbstick click for about a second while the wheel is open.

| Wheel item | Action |
| --- | --- |
| Calibrate | Preview tracker positions, then stand upright with feet apart and look forward for the final four seconds. |
| Climb | Toggle assisted climbing. |
| R / L | Cycle the indicated boot. The label shows the selected effect. |
| Boots | Enable or disable both slots without losing their selections. |
| Stop FBT | Stop tracking or cancel calibration. |
| Options | Open the second page for Kicks, Hitboxes and Mirror. |
| Back | Return to the game wheel. |

**FEETWORKS → Options** saves each choice immediately. Select **Kicks** to cycle between 1×, 2× and 3×. The label shows the current value. **Hitboxes** displays the physics shapes and **Mirror** toggles the calibration reflection. Select **Back** to return to FEETWORKS.

Opening FEETWORKS displays your tracking status and live roles. Auto-assignment works without editing any files. Manual serial overrides still use the INI file. Each scene needs a new calibration.

## First-person animation and joystick walking

FEETWORKS binds the player mesh’s tracked hip and leg slots to separate transforms. The lower-body solve runs in memory and writes only to the replacement transforms. The original skeleton, including the hips, spine, arms and hands, remains under game control. The mesh and materials stay in place. Each untracked leg returns to the original bones independently. Stop FBT, scene changes and recalibration restore the original bindings. The log lists matching renderers and the number of active tracked slots.

To test, keep both feet on the floor until the countdown ends. Check that the log lists both foot roles, wait for the reflection to close and look down while lifting each foot separately. Compare against Stop FBT. Watch the wrists as you turn, move your arms and crouch.

Move the locomotion thumbstick with both feet planted close together to switch to the game’s walk animation. This needs both foot trackers. Each strap must be within 5 cm of its calibrated floor height and the two trackers must be at most 40 cm apart horizontally. While walking, a lift greater than 8.5 cm, separation over 48 cm, or a stick release for 120 ms returns control to the trackers. These different thresholds prevent rapid switching. The three leg shapes follow the native walk and keep the boot markers visible. Tracked damage, assisted climbing and spring boosts pause during this mode.

## Calibration preview

Live spheres show the positions SteamVR reports, before offsets are applied to the bones. Cyan is left, orange is right, green is waist, and white is an unassigned tracker. Knee markers are smaller than foot markers. Markers disappear as soon as a pose is unavailable. The spheres have no active colliders.

**Mirror** starts on. Face an open area with about two metres of clear space in the game. A scaled reflection of the player body and hands appears in front of you, anchored where you started. The reflection uses the current player meshes and excludes the room and held items. There are four seconds to inspect the spheres followed by four seconds to face forward and stand still. When the spheres disappear, the mirror remains visible for five seconds to check the solved legs. Stop FBT dismisses the mirror. With Mirror off, the usual four-second countdown still shows the spheres at the devices.

## Standing calibration

Keep your normal BONEWORKS height and floor settings. Calibrate on a level surface, away from steps, with the virtual crouch released. FEETWORKS reads BodyVitals and the controller rig scale. It uses the bottom of the locomotion ball as the floor reference, accounts for the floor correction in the headset-to-floor span, and sets neutral ankle and hip targets from the avatar's leg lengths. It leaves your saved profile unchanged. Recalibrate after changing the game’s height settings.

If a connected tracker is still searching, the mod displays how many trackers have a valid pose and waits up to ten additional seconds. Keep still while waiting. After that it calibrates the valid subset. If another tracker becomes visible later, repeat calibration to add it. A tracker that was bound successfully and briefly loses sight of the base stations can resume automatically.

The game’s physical floor comes from the bottom of its locomotion ball. The height calculation compares the corrected in-game eye level to SteamVR’s measured eye height with the positive, negative and zero floor correction. The closest match determines the motion scale, constrained to within 10% of the VR origin scale. Calibration stores this scale until the next calibration. It updates orientation and position each frame. Neutral ankle height is currently fixed at 8.5 cm. The saved player height provides a fallback floor estimate if the physics ball is unavailable.

For troubleshooting, lift each foot separately after calibration. During the first 27 seconds, six brief entries in MelonLoader/Latest.log report the maximum travel of each tracker target in metres, the current ankle heights relative to the calibration floor, joystick walk state and active mesh bindings. These measurements help distinguish missing tracker updates from the game rewriting the pose. Use the same spot on the floor when testing, since the logged calibration floor is fixed.

## Optional keyboard shortcuts

Set your height in game and verify SteamVR floor level first. Use a clear playspace. Stay physically supported, keep kicks small and never put weight on a virtual surface.

| Key | Action |
| --- | --- |
| F6 | Reload settings and start calibration. Stand upright, feet hip-width apart, toes and gaze forward, then hold still. Repeat after loading a level, recentering or adjusting straps. |
| F7 | Stop tracking, cancel calibration and remove the extra physics objects. |
| F8 | Toggle climbing support and high-friction soles. |
| F9 | Toggle boot effects on both slots. |
| F10 / F11 | Cycle left / right through None, Spikes, DeadWeight and Spring. |

These keyboard shortcuts can be mapped to buttons using Steam Input. The log shows device serials, bindings, equipment and errors. Climb and boot choices persist whether set by the wheel or the keyboard. Manually edited settings are read on F6.

Auto-assignment uses tracker height and headset-relative side once during calibration. It then follows the serial IDs even if you cross your feet. With one tracker you can use the waist or a single foot. Two feet work without the waist. The usual three are both feet plus waist. Add one or two knee trackers to guide knee bend. Additional trackers are ignored. A knee alone can steer the visible bend but needs a tracked foot on that side for physical strikes. Untracked limbs rely on the game animation. Loss of a foot pose disables that side's added colliders until it returns.

For custom layouts edit UserData/FEETWORKS.ini. Each role accepts `auto`, a tracker serial from the log or `-` to disable. For example, replace the sample serials before use.

```ini
Waist=auto
LeftFoot=LHR-EXAMPLE1
RightFoot=LHR-EXAMPLE2
LeftKnee=-
RightKnee=-
Mirror=True
KickAssist=2
Hitboxes=False
Climb=False
Boots=False
Left=None
Right=None
```

## Leg combat and climbing

Each tracked leg has one thigh capsule, one shin capsule and one boot box. The two capsules overlap slightly at the knee. All three shapes can attack enemies and props with compatible damage receivers, even with no boots equipped. FEETWORKS checks collision callbacks and short sweeps of the actual colliders. It remembers a swing for 85 ms to accommodate the delay between tracker samples and physics contact. All three colliders on one leg share a 220 ms cooldown.

### Kick assist

Start with **Kicks 2x** and small, controlled motions in a clear play area. Set **3x** for less effort or **1x** for the original response. This scales the speed used for damage, attack force and the spike impulse. Physical reach, locomotion, friction and jump height stay the same. Objects without damage receivers still respond to normal physics.

| Setting | Minimum speed for a direct, head-on strike |
| --- | --- |
| 1× | Above 1.05 m/s |
| 2× (default) | Above 0.525 m/s |
| 3× | Above 0.35 m/s |

These are game-space swing speeds. The collision must also have more than 0.25 m/s of closing speed. A glancing impact may need more motion. The mod caps the attack value at 75 and excludes stationary feet, movement away from the contact and the native joystick walk.

### Reading the hitboxes

Turn on **FEETWORKS → Options → Hitboxes** to see the shapes attached to the physical legs. They can lag behind the visible pose when blocked. Each shape flashes independently.

| Color | Meaning |
| --- | --- |
| Cyan | No recent contact |
| Yellow | A physical contact, including the floor |
| Pink | Attack sent, with no immediate health decrease confirmed |
| Green | Measured enemy or limb health decreased |

An attack can register during a short sweep before a yellow contact appears. A breakable item can react while the outline stays pink because FEETWORKS cannot read every item's health.

Check MelonLoader/Latest.log for the striking body part, target, attack value, contact method and health changes where available. For puppet NPCs, FEETWORKS calls the muscle attack receiver first. If neither body nor limb HP changes immediately, it tries the game's muscle damage routine. A logged attack value alone does not confirm that an NPC lost health. The player is excluded from explicit damage. Native physics may still apply impact effects.

| Slot | Placeholder | Effect |
| --- | --- | --- |
| Spikes | Red toe capsule | Stabbing damage, 1.65× multiplier and a short forward impulse on moving bodies |
| DeadWeight | Violet block | 8 kg foot instead of 1.6 kg, 1.4× blunt damage |
| Spring | Mint sphere | Crouch about 16 cm with a planted foot, then straighten briskly for a jump boost. No physical jump necessary. |

Slots are equipped through the wheel or hotkeys, with no custom models, inventory pickups or hat-menu integration. Each foot uses one box enclosing its marker. Spikes extend the toe by 6.25 cm. DeadWeight widens the box to 15 cm and raises its top. Spring also raises the top. The heel and sole stay fixed. A single enclosing box also covers some empty space around each marker.

For climbing, grip a ledge with the normal hand controls. Place a foot on an existing raised surface and press down, or brace the toe against a wall while pressing down. A resisted foot produces a capped force on the physics pelvis. The tangential force is limited by contact pressure. Releasing pressure or losing contact ends support. Movable props receive normal physical contact and cannot act as stationary anchors. The stock locomotion ball remains active. Tracking and the game's own stance can disagree, especially in forced crouch, seats or scripted movement. Use F7 to disengage.

## Verification

Run `tests/verify.sh` after building to resolve the DLL's linked game and loader members, and `tests/test.sh` for offline checks. The test executable uses mcs, the installed loader, the UnityDependencies modules and the Cpp2IL reference assembly created during first launch. The production DLL uses Roslyn and the actual generated Managed assemblies. Only install FEETWORKS.dll, leaving test executables in the build directory. Tests cover device mapping, native pose layout, reach limits, friction, joystick transitions, swing timing and damage scaling. Run `python3 tests/check_metadata.py` to check member names against the installed game and `tests/install.sh` to validate the installer with a temporary directory. The separate in-memory skin test simulates a late animation overwrite, tracker loss, a renderer reset and cleanup. These tests cannot establish in-game behavior.

In a sandbox level, check the eight main items and the four Options items. Try Calibrate with Mirror on and off. Enable Hitboxes and cycle each boot to check that the outline changes. Compare a small motion at 1× and 2× on a fresh target. Verify no contact when disabled, no self-hits, free leg movement after tracker loss, response to a gentle prop kick, single-hit damage on an enemy, and no attack from stick movement alone. Compare Climb off and on against a ledge, then release the foot. Reload the level to confirm cleanup. All tuning constants are provisional.

## Research and implementation

* [Virtual climbing with four limbs](https://www.frontiersin.org/journals/virtual-reality/articles/10.3389/frvir.2026.1764455/full) discusses mismatches between real support and virtual foot placement. FEETWORKS keeps hand locomotion and uses pressure-limited support on existing geometry instead of the study's fixed holds and simulated falls.
* [Kosmalla et al.](https://www.dfki.de/fileadmin/user_upload/import/10881_kosmalla-vr-climbing-feet-pre-print-chi-lbw-2020.pdf) examine visible tracked limbs in VR climbing. FEETWORKS offsets the displayed foot toward the resisted collider when contact is detected.
* [Shoe-rung friction during ladder climbing](https://pubmed.ncbi.nlm.nih.gov/31780121/) links friction requirements to orientation. The mod checks both toe and sole contacts. Its coefficients are gameplay choices.
* [MThread FBT](https://github.com/MAXAWER/MThread-FBT) documents BONELAB tracker calibration and optional waist tracking. Its code is restricted and was not reused. BONEWORKS rig and combat API names were checked against this installation's IL2CPP metadata.
* [Valve OpenVR 1.0.17](https://github.com/ValveSoftware/openvr/blob/v1.0.17/headers/openvr_capi.h) defines the IVRSystem_019 table used here. The mod uses the game's initialized OpenVR session.
