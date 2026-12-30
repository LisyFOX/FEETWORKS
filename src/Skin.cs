using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace FEETWORKS
{
    [Flags]
    internal enum Region { Native=0, Waist=1, Left=2, Right=4 }

    // Unity can finish skinning before the camera's pre-cull callback. Give the
    // renderer stable sources for tracked joints for the entire animation pass.
    // Keep the original mesh, weights, bind poses, materials and upper body.
    internal sealed class TrackedSkin : IDisposable
    {
        sealed class Joint
        {
            public Transform Source,Target;
            public Region Region;
        }

        sealed class Binding
        {
            public SkinnedMeshRenderer Skin;
            public Mesh Mesh;
            public Transform[] Native;
            public Joint[] Slots;
            public Region Mask;

            public void Set(Region mask)
            {
                if (Mask==mask || !Skin || Skin.sharedMesh!=Mesh) return;
                var current=Skin.bones;
                if (current.Length!=Slots.Length) return;
                for (int i=0;i<Slots.Length;i++)
                {
                    Joint joint=Slots[i];
                    if (joint==null) continue;
                    if (current[i]==Native[i] || current[i]==joint.Target)
                        current[i]=Enabled(mask,joint.Region) ? joint.Target : Native[i];
                }
                Skin.bones=current;
                Mask=mask;
            }

            public int Verify()
            {
                if (!Skin || Skin.sharedMesh!=Mesh || Mask==Region.Native) return 0;
                var current=Skin.bones;
                if (current.Length!=Slots.Length) return 0;
                int count=0;
                bool reset=false;
                for (int i=0;i<Slots.Length;i++)
                {
                    if (Slots[i]==null || !Enabled(Mask,Slots[i].Region)) continue;
                    if (current[i]==Slots[i].Target) count++;
                    else if (current[i]==Native[i]) { current[i]=Slots[i].Target; reset=true; }
                }
                if (reset)
                {
                    Mod.Log("Game restored native bones on "+Skin.name+"; rebinding.");
                    Skin.bones=current;
                }
                return count;
            }

            public void Restore()
            {
                if (!Skin || Mask==Region.Native || Skin.sharedMesh!=Mesh) return;
                // Leave unrelated remaps installed by other mods alone.
                var current=Skin.bones;
                if (current.Length!=Slots.Length) return;
                for (int i=0;i<Slots.Length;i++)
                    if (Slots[i]!=null && current[i]==Slots[i].Target) current[i]=Native[i];
                Skin.bones=current;
                Mask=Region.Native;
            }
        }

        readonly List<Binding> bindings=new List<Binding>();
        readonly Dictionary<int,Joint> joints=new Dictionary<int,Joint>();
        readonly GameObject container;
        readonly Rig rig;
        Region active;

        public static bool Enabled(Region activeMask,Region part)
        {
            return (activeMask & part)!=0;
        }
        static bool InLeg(Transform t,Leg leg)
        {
            return t==leg.Thigh || t==leg.Knee || t==leg.Ankle ||
                t.IsChildOf(leg.Thigh) || t.IsChildOf(leg.Knee) || t.IsChildOf(leg.Ankle);
        }
        Region Part(Transform t)
        {
            if (t==rig.Hip) return Region.Waist;
            if (InLeg(t,rig.Left)) return Region.Left;
            if (InLeg(t,rig.Right)) return Region.Right;
            return Region.Native;
        }
        static float Ratio(float value,float parent)
        {
            return Math.Abs(parent)>.00001f ? value/parent : 1;
        }
        Joint Create(Transform source,Region part)
        {
            var target=new GameObject("FEETWORKS "+source.name).transform;
            target.SetParent(container.transform,false);
            var original=source.lossyScale;
            var scale=container.transform.lossyScale;
            target.localScale=new Vector3(Ratio(original.x,scale.x),Ratio(original.y,scale.y),Ratio(original.z,scale.z));
            return new Joint {Source=source,Target=target,Region=part};
        }
        void Add(SkinnedMeshRenderer skin)
        {
            if (!skin || !skin.sharedMesh) return;
            foreach (var existing in bindings) if (existing.Skin==skin) return;
            var bones=skin.bones;
            var b=new Binding {Skin=skin,Mesh=skin.sharedMesh,Native=new Transform[bones.Length],
                Slots=new Joint[bones.Length]};
            int count=0;
            for (int i=0;i<bones.Length;i++)
            {
                var bone=bones[i];
                b.Native[i]=bone;
                if (!bone) continue;
                Region part=Part(bone);
                if (part==Region.Native) continue;
                int id=bone.GetInstanceID();
                Joint joint;
                if (!joints.TryGetValue(id,out joint))
                    joints.Add(id,joint=Create(bone,part));
                b.Slots[i]=joint;
                count++;
            }
            if (count==0) return;
            bindings.Add(b);
            Mod.Log("Tracked skin "+skin.name+" layer "+skin.gameObject.layer+
                " enabled "+skin.enabled+" joints "+count+"/"+bones.Length);
        }
        public TrackedSkin(Rig owner)
        {
            rig=owner;
            container=new GameObject("FEETWORKS render bones");
            try
            {
                container.transform.SetParent(owner.Root,false);
                Add(owner.BodyMesh);
                foreach (var skin in owner.Root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    Add(skin);
                if (bindings.Count==0) Mod.Log("No matching skins. Tracking is physics only.");
            }
            catch { Dispose(); throw; }
        }
        public void Capture(Region mask)
        {
            // Capture immediately after both leg solves, the same instant at
            // which the calibration mirror samples the deformed body.
            foreach (var joint in joints.Values)
                if (Enabled(mask,joint.Region) && joint.Source && joint.Target)
                {
                    var pose=rig.SkinPose(joint.Source,joint.Region);
                    joint.Target.SetPositionAndRotation(pose.P,pose.Q);
                }
            if (active==mask) return;
            foreach (var binding in bindings) binding.Set(mask);
            active=mask;
        }
        public int Verify()
        {
            int count=0;
            foreach (var binding in bindings) count+=binding.Verify();
            return count;
        }
        public void Dispose()
        {
            foreach (var binding in bindings)
            {
                try { binding.Restore(); }
                catch(Exception e) { Mod.Log("Skin restore failed: "+e.Message); }
            }
            bindings.Clear();
            if (container) Object.Destroy(container);
        }
    }
}
