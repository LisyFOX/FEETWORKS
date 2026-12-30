// Minimal in-memory scene for testing Skin.cs independently of the Unity player.
// Getter/setter arrays are copied to simulate Unity's native bones property.
using System;
using UnityEngine;
namespace UnityEngine
{
    class Object
    {
        public bool destroyed;
        public static implicit operator bool(Object o) { return o!=null && !o.destroyed; }
        public static void Destroy(Object o) { o.destroyed=true; }
    }
    struct Vector3
    {
        public float x,y,z;
        public Vector3(float x,float y,float z) {this.x=x;this.y=y;this.z=z;}
    }
    class Transform:Object
    {
        public string name;
        public Transform parent;
        public Vector3 position,localScale,lossyScale=new Vector3(1,1,1);
        public float rotation;
        public void SetPositionAndRotation(Vector3 p,float q) { position=p;rotation=q; }
        public void SetParent(Transform root,bool preserve) { parent=root; }
        public int GetInstanceID() { return GetHashCode(); }
        public bool IsChildOf(Transform ancestor)
        {
            for(var p=this;p!=null;p=p.parent) if(p==ancestor) return true;
            return false;
        }
        public T[] GetComponentsInChildren<T>(bool inactive) { return new T[0]; }
    }
    class GameObject:Object
    {
        public Transform transform=new Transform();
        public int layer=8;
        public GameObject(string name) { transform.name=name; }
    }
    class Mesh:Object {}
    class SkinnedMeshRenderer:Object
    {
        Transform[] data;
        public Transform[] bones { get {return (Transform[])data.Clone();} set {data=(Transform[])value.Clone();} }
        public Mesh sharedMesh=new Mesh();
        public GameObject gameObject=new GameObject("Body");
        public string name="Body";
        public bool enabled=true;
    }
}
namespace FEETWORKS
{
    static class Mod { public static void Log(string text) {} }
    class Leg
    {
        public Transform Thigh=new Transform(), Knee=new Transform(), Ankle=new Transform();
        public Leg() { Knee.parent=Thigh; Ankle.parent=Knee; }
    }
    struct Pose { public Vector3 P; public float Q; }
    class Rig
    {
        public Pose SkinPose(Transform source,Region part) { return new Pose {P=source.position,Q=source.rotation}; }
        public Leg Left=new Leg(),Right=new Leg();
        public Transform Hip=new Transform(),Root=new Transform();
        public SkinnedMeshRenderer BodyMesh=new SkinnedMeshRenderer();
    }
    static class SkinChecks
    {
        static void Check(bool success,string label) { if (!success) throw new Exception(label); }
        static void Main()
        {
            var rig=new Rig();
            var skin=rig.BodyMesh;
            var arm=new Transform();
            var toe=new Transform {parent=rig.Left.Ankle};
            var native=new[]{arm,rig.Hip,rig.Left.Thigh,rig.Left.Knee,rig.Left.Ankle,toe,rig.Right.Ankle};
            skin.bones=native;
            var tracked=new TrackedSkin(rig);
            rig.Left.Ankle.position=new Vector3(0,.52f,0);
            tracked.Capture(Region.Waist|Region.Left|Region.Right);
            rig.Left.Ankle.position=new Vector3(0,.09f,0); // game rewrites the animation
            Check(skin.bones[4].position.y==.52f,"overwritten source reached the renderer");
            Check(skin.bones[0]==arm && tracked.Verify()==6,"untracked upper body or child toe");
            tracked.Capture(Region.Right);
            Check(skin.bones[4]==rig.Left.Ankle && skin.bones[6]!=rig.Right.Ankle,"single side dropout");
            tracked.Capture(Region.Native);
            Check(skin.bones[6]==rig.Right.Ankle,"full loss");
            tracked.Capture(Region.Left);
            skin.bones=native;
            tracked.Verify();
            Check(skin.bones[4]!=rig.Left.Ankle,"recover renderer reset");
            var external=new Transform();
            var current=skin.bones;
            current[5]=external;
            skin.bones=current;
            tracked.Dispose();
            Check(skin.bones[4]==rig.Left.Ankle && skin.bones[5]==external,"cleanup must keep external remaps");
            Console.WriteLine("Skin override tests passed");
        }
    }
}
