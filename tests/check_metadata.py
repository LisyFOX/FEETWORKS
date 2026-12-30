"""Read-only checks of BONEWORKS v24 IL2CPP metadata. No binaries are copied."""
import os
from pathlib import Path
from struct import unpack_from

game = Path(os.environ.get("BONEWORKS_DIR", "/media/gamedisk/Steam Library/steamapps/common/BONEWORKS/BONEWORKS"))
data = (game / "BONEWORKS_Data/il2cpp_data/Metadata/global-metadata.dat").read_bytes()
if unpack_from("<II", data) != (0xFAB11BAF, 24):
    raise SystemExit("Expected BONEWORKS metadata v24")

def table(index):
    return unpack_from("<II", data, 8 + 8 * index)

strings = table(2)[0]
methods = table(5)[0]
fields = table(11)[0]
types, size = table(19)
if size % 100 or table(5)[1] % 52:
    raise SystemExit("Unsupported metadata record sizes")

def name(offset):
    start = strings + offset
    return data[start:data.index(b"\0", start)].decode()

required = {
    "StressLevelZero.Rig.RigManager": "physicsRig gameWorldSkeletonRig",
    "StressLevelZero.Rig.PhysicsRig": "physBody",
    "StressLevelZero.Rig.SkeletonRig": "characterAnimationManager",
    "StressLevelZero.VRMK.PhysBody": "get_rbPelvis get_rbFeet footballRadius pelvisCol",
    "StressLevelZero.VRMK.BodyVitals": "realWorldHeight playerHeight floorOffset",
    "StressLevelZero.Rig.ControllerRig": "vrRoot leftController rightController isRightHanded locoEnabled",
    "StressLevelZero.Rig.BaseController": "GetThumbStickAxis",
    "PuppetMasta.SubBehaviourHealth": "TakeDamage cur_hp muscles cur_arm_lf cur_arm_rt cur_leg_lf cur_leg_rt",
    "StressLevelZero.VRMK.SLZ_BodyBlender": "bones",
    "Bones": "hip spineLow lfUpLeg lfKnee lfAnkle rtUpLeg rtKnee rtAnkle",
    "StressLevelZero.Combat.Attack": "damage normal origin force collider attackType",
    "StressLevelZero.Combat.AttackType": "Blunt Stabbing",
    "UnityEngine.Collision": "get_relativeVelocity get_collider get_contacts",
    "UnityEngine.BoxCollider": "get_center set_center get_size set_size",
    "UnityEngine.CapsuleCollider": "get_center get_radius get_height",
    "UnityEngine.LineRenderer": "set_useWorldSpace set_positionCount set_startWidth set_endWidth SetPosition",
    "UnityEngine.Shader": "Find",
    "UnityEngine.GameObject": "CreatePrimitive AddComponent SetActive",
    "UnityEngine.Physics": "Raycast IgnoreCollision",
    "UnityEngine.Rigidbody": "SweepTest AddForce AddForceAtPosition set_angularVelocity set_velocity set_collisionDetectionMode",
    "UnityEngine.Animator": "get_isHuman GetBoneTransform",
    "UnityEngine.SkinnedMeshRenderer": "BakeMesh get_sharedMesh get_bones set_bones",
    "UnityEngine.MeshFilter": "set_sharedMesh",
    "UnityEngine.Renderer": "get_sharedMaterials set_sharedMaterials set_shadowCastingMode",
    "UnityEngine.Camera": "get_main",
    "UnityEngine.PhysicMaterial": ".ctor set_staticFriction set_dynamicFriction set_frictionCombine",
    "UnityEngine.Quaternion": "ToAngleAxis FromToRotation LookRotation Slerp RotateTowards",
    "UnityEngine.Component": "GetComponentsInChildren GetComponentInParent GetComponent",
}
for receiver in ["EnemyDamageReceiver", "PlayerDamageReceiver", "ZombieDamageReciever",
                 "Prop_DamageReceiver", "PuppetMasta.MuscleCollisionBroadcaster",
                 "StressLevelZero.Combat.AttackReceiver","StressLevelZero.Combat.GenericAttackReceiver"]:
    required[receiver] = "ReceiveAttack"

found = {}
for offset in range(types, types + size, 100):
    t = unpack_from("<19i8H2I", data, offset)
    key = (name(t[1]) + "." + name(t[0])).lstrip(".")
    if key not in required:
        continue
    members = set()
    for start, count, base, stride in [(t[11],t[21],fields,12), (t[12],t[19],methods,52)]:
        members.update(name(unpack_from("<I",data,base+stride*i)[0]) for i in range(start,start+count))
    if set(required[key].split()) <= members:
        found[key] = True
missing = required.keys() - found.keys()
if missing:
    raise SystemExit("Missing expected members or types in " + ", ".join(sorted(missing)))
print("Found expected members on", len(found), "game and engine types")
