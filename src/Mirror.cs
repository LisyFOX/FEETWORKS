using System;
using System.Collections.Generic;
using StressLevelZero.Rig;
using StressLevelZero.VRMK;
using UnityEngine;
using Object=UnityEngine.Object;

namespace FEETWORKS
{
    // An avatar-only stereo reflection. A negative local Z scale reflects the
    // deformed meshes through the player's frontal plane. No extra VR camera,
    // character scripts, hands, rigidbodies or gameplay colliders are spawned.
    internal sealed class CalibrationMirror : IDisposable
    {
        readonly GameObject root=new GameObject("FEETWORKS mirror");
        readonly List<Mesh> owned=new List<Mesh>();
        readonly List<Part> parts=new List<Part>();
        readonly Dictionary<string,GameObject> dots=new Dictionary<string,GameObject>();
        readonly Quaternion inverseYaw;
        readonly Vector3 center;
        Material backing;
        float nextBake;

        sealed class Part
        {
            public SkinnedMeshRenderer Source;
            public Transform Target;
            public Mesh Skin;
        }

        internal static Vector3 DisplayScale { get { return new Vector3(.56f,.56f,-.56f); } }
        public CalibrationMirror()
        {
            try
            {
                var manager=Object.FindObjectOfType<RigManager>();
                var view=Camera.main.transform;
                var world=manager.gameWorldSkeletonRig;
                var blender=world && world.body ? world.body.ArtToBlender : null;
                if (!blender) blender=manager.GetComponentInChildren<SLZ_BodyBlender>();
                if (!blender || !blender.bodyMesh01) throw new InvalidOperationException("No visible body mesh.");
                var sample=new HeightSample(manager,view);
                Vector3 forward=Vector3.ProjectOnPlane(view.forward,Vector3.up).normalized;
                Quaternion yaw=Quaternion.LookRotation(forward);
                inverseYaw=Quaternion.Inverse(yaw);
                center=view.position;
                center.y=sample.Floor+(view.position.y-sample.Floor)*.55f;
                root.transform.SetPositionAndRotation(view.position+forward*1.65f-Vector3.up*.24f,yaw);
                root.transform.localScale=DisplayScale;
                var panel=Primitive(PrimitiveType.Cube);
                panel.transform.localPosition=new Vector3(0,0,-.7f);
                panel.transform.localScale=new Vector3(2.4f,2.38f,.016f);
                backing=panel.GetComponent<Renderer>().material;
                backing.color=new Color(.025f,.045f,.065f,1);
                Add(blender.bodyMesh01);
                Add(blender.lfHandMesh);
                Add(blender.rtHandMesh);
                Refresh();
            }
            catch { Dispose(); throw; }
        }

        GameObject Primitive(PrimitiveType type)
        {
            var node=GameObject.CreatePrimitive(type);
            node.transform.SetParent(root.transform,false);
            var col=node.GetComponent<Collider>();
            col.enabled=false;
            Object.Destroy(col);
            node.layer=2;
            node.GetComponent<Renderer>().shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            return node;
        }

        void Add(SkinnedMeshRenderer source)
        {
            if (!source || !source.sharedMesh) return;
            foreach (var existing in parts) if (existing.Source==source) return;
            var node=new GameObject("Reflection "+source.name);
            node.transform.SetParent(root.transform,false);
            var mesh=new Mesh();
            owned.Add(mesh);
            node.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=node.AddComponent<MeshRenderer>();
            renderer.sharedMaterials=source.sharedMaterials;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            parts.Add(new Part {Source=source,Target=node.transform,Skin=mesh});
        }

        public void Refresh()
        {
            float now=Time.realtimeSinceStartup;
            if (now<nextBake) return;
            nextBake=now+1f/30;
            foreach (var part in parts)
            {
                if (!part.Source) continue;
                part.Source.BakeMesh(part.Skin);
                Transform t=part.Source.transform;
                part.Target.localPosition=inverseYaw*(t.position-center);
                part.Target.localRotation=inverseYaw*t.rotation;
                part.Target.localScale=t.lossyScale;
            }
        }

        public void Sync(string id,GameObject source)
        {
            GameObject dot;
            if (!dots.TryGetValue(id,out dot))
            {
                dot=Primitive(PrimitiveType.Sphere);
                dot.GetComponent<Renderer>().sharedMaterial=source.GetComponent<Renderer>().sharedMaterial;
                dots.Add(id,dot);
            }
            if (dot.activeSelf!=source.activeSelf) dot.SetActive(source.activeSelf);
            // Bring the dot slightly toward the viewer so a strap inside the
            // virtual body is still visible. Preserve lateral and vertical axes.
            Vector3 local=inverseYaw*(source.transform.position-center);
            dot.transform.localPosition=local+Vector3.forward*.07f;
            dot.transform.localScale=source.transform.localScale;
        }

        public void ClearDots()
        {
            foreach (var dot in dots.Values) if (dot) dot.SetActive(false);
        }

        public void Dispose()
        {
            if (root) { root.SetActive(false); Object.Destroy(root); }
            foreach (var mesh in owned) if (mesh) Object.Destroy(mesh);
            if (backing) Object.Destroy(backing);
        }
    }
}
