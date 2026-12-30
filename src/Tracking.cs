using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace FEETWORKS
{
    internal enum Role { Waist, LeftFoot, RightFoot, LeftKnee, RightKnee }

    internal struct Frame
    {
        public Vector3 P;
        public Quaternion Q;
        public Frame(Vector3 p, Quaternion q) { P = p; Q = q; }
        public Frame(Transform t) : this(t.position, t.rotation) {}
        public Frame Inverse()
        {
            Quaternion r = Quaternion.Inverse(Q);
            return new Frame(r * -P, r);
        }
        public static Frame operator *(Frame a, Frame b)
        {
            return new Frame(a.P + a.Q * b.P, a.Q * b.Q);
        }
    }

    // OpenVR 1.0.17 flat C API. The game owns initialization and shutdown.
    internal sealed class SteamTracking
    {
        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        internal struct Pose
        {
            public float m0,m1,m2,m3,m4,m5,m6,m7,m8,m9,m10,m11;
            public float vx,vy,vz,wx,wy,wz;
            public int result;
            public byte valid, connected;
            public Vector3 Position { get { return new Vector3(m3, m7, -m11); } }
            public Frame UnityPose()
            {
                return new Frame(Position, Quaternion.LookRotation(
                    new Vector3(-m2,-m6,m10), new Vector3(m1,m5,-m9)));
            }
        }

        [DllImport("openvr_api", CallingConvention=CallingConvention.Cdecl)]
        static extern IntPtr VR_GetGenericInterface(string name, ref int error);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate void ReadPoses(int origin, float ahead, [Out] Pose[] poses, uint count);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int DeviceClass(uint id);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate uint Property(uint id, int key, StringBuilder value, uint size, ref int error);
        readonly ReadPoses read;
        readonly DeviceClass deviceClass;
        readonly Property property;
        readonly Pose[] poses = new Pose[64];
        readonly string[] ids = new string[64];
        public readonly Dictionary<string,Frame> Devices = new Dictionary<string,Frame>(StringComparer.OrdinalIgnoreCase);
        public Frame Head;
        public int Connected { get; private set; }
        public static bool Waiting(int connected,int valid,float elapsed)
        {
            return connected>valid && elapsed<10f;
        }

        static T Slot<T>(IntPtr api, int n) where T:class
        {
            return Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(api,n*IntPtr.Size),typeof(T)) as T;
        }

        public SteamTracking()
        {
            int error = 0;
            IntPtr api = VR_GetGenericInterface("FnTable:IVRSystem_019",ref error);
            if (api == IntPtr.Zero || error != 0) throw new InvalidOperationException("SteamVR unavailable: "+error);
            read = Slot<ReadPoses>(api,11);
            deviceClass = Slot<DeviceClass>(api,20);
            property = Slot<Property>(api,28);
        }

        public bool Poll()
        {
            Devices.Clear();
            Connected=0;
            read(1,0,poses,(uint)poses.Length); // TrackingUniverseStanding
            for (uint i=0; i<poses.Length; ++i)
            {
                Pose p = poses[i];
                if (p.connected == 0) ids[i] = null;
                if (i!=0)
                {
                    if (p.connected==0 || deviceClass(i)!=3) continue;
                    Connected++;
                }
                if (p.valid == 0 || p.connected == 0 || p.result != 200 ||
                    !(p.Position.sqrMagnitude < 10000))
                {
                    if (i==0) return false;
                    continue;
                }
                if (i==0) { Head = p.UnityPose(); continue; }
                if (ids[i] == null)
                {
                    var value = new StringBuilder(256);
                    int error = 0;
                    property(i,1002,value,256,ref error);
                    if (error != 0 || value.Length == 0) continue;
                    ids[i] = value.ToString();
                }
                Devices[ids[i]] = p.UnityPose();
            }
            return true;
        }
    }

    internal sealed class Mapping
    {
        public readonly Dictionary<Role,string> Bound = new Dictionary<Role,string>();
        readonly Dictionary<Role,float> scores = new Dictionary<Role,float>();

        // Use the standing headset's right axis only at calibration. Crossing legs
        // or turning around later must never swap device identities.
        public Mapping(Dictionary<string,Frame> devices, Vector3 head, Vector3 right,
                       Dictionary<Role,string> manual,float floorOffset=0)
        {
            var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in manual)
            {
                if (pair.Value == "-") continue;
                if (!reserved.Add(pair.Value)) throw new ArgumentException("Repeated tracker: "+pair.Value);
                if (devices.ContainsKey(pair.Value)) Bound.Add(pair.Key,pair.Value);
            }
            foreach (var pair in devices)
            {
                if (reserved.Contains(pair.Key)) continue;
                Vector3 p = pair.Value.P;
                float side = Vector3.Dot(p-head,right);
                float y = (p.y+floorOffset) / Math.Max(1f,head.y+floorOffset);
                if (y < -0.05f || y > .74f || Math.Abs(side) > .75f) continue;
                Role role = y > .425f ? Role.Waist :
                    y > .185f ? (side<0 ? Role.LeftKnee : Role.RightKnee) :
                    (side<0 ? Role.LeftFoot : Role.RightFoot);
                if (manual.ContainsKey(role)) continue;
                float score = Math.Abs(y - (role==Role.Waist ? .57f : y>.185f ? .3f : .07f));
                if (!scores.ContainsKey(role) || score<scores[role])
                {
                    Bound[role] = pair.Key;
                    scores[role] = score;
                }
            }
        }
    }

    internal static class TrackerSpace
    {
        public static Frame Origin(Frame eyes, Frame head, float scale)
        {
            Quaternion q=eyes.Q*Quaternion.Inverse(head.Q);
            q=Quaternion.LookRotation(Vector3.ProjectOnPlane(q*Vector3.forward,Vector3.up));
            return new Frame(eyes.P-q*(head.P*scale),q);
        }
        public static Frame Device(Frame origin, Frame pose, float scale)
        {
            return origin*new Frame(pose.P*scale,pose.Q);
        }
    }

    internal sealed class Calibration
    {
        readonly Dictionary<Role,string> ids;
        readonly Dictionary<Role,Frame> offsets = new Dictionary<Role,Frame>();
        readonly SteamTracking input;
        readonly float scale;
        readonly Dictionary<Role,float> restHeights=new Dictionary<Role,float>();
        public bool Stance(out float separation,out float lift)
        {
            string l,r;
            Frame a,b;
            separation=lift=0;
            if (!ids.TryGetValue(Role.LeftFoot,out l) || !ids.TryGetValue(Role.RightFoot,out r) ||
                !input.Devices.TryGetValue(l,out a) || !input.Devices.TryGetValue(r,out b)) return false;
            Vector3 gap=a.P-b.P;
            gap.y=0;
            separation=gap.magnitude;
            lift=Math.Max(Math.Abs(a.P.y-restHeights[Role.LeftFoot]),Math.Abs(b.P.y-restHeights[Role.RightFoot]));
            return true;
        }
        public Frame World;
        public Calibration(SteamTracking source, Rig rig, Dictionary<Role,string> manual)
        {
            input = source;
            if (!(source.Head.P.y > .85f)) throw new InvalidOperationException("Check SteamVR standing floor height.");
            Vector3 right = Vector3.ProjectOnPlane(input.Head.Q*Vector3.right,Vector3.up).normalized;
            float eyeHeight=rig.Eyes.position.y-rig.Floor;
            float correction=HeightModel.Correction(input.Head.P.y,rig.FloorOffset,eyeHeight,rig.TrackingScale);
            ids = new Mapping(input.Devices,input.Head.P,right,manual,correction).Bound;
            if (ids.Count == 0) throw new InvalidOperationException("No matching tracked devices.");
            scale = HeightModel.Scale(input.Head.P.y,rig.FloorOffset,rig.Eyes.position.y-rig.Floor,rig.TrackingScale);
            Mod.Log(string.Format("SteamVR eye {0:F3}m, motion scale {1:F3}",input.Head.P.y,scale));
            Align(rig);
            foreach (var pair in ids)
            {
                restHeights[pair.Key]=input.Devices[pair.Value].P.y;
                offsets[pair.Key] = Device(input.Devices[pair.Value]).Inverse() * rig.Neutral(pair.Key);
                Mod.Log(pair.Key+" = "+pair.Value);
            }
        }

        public void Align(Rig rig)
        {
            // Derive the tracking origin every frame, including after stick turns.
            World=TrackerSpace.Origin(new Frame(rig.Eyes),input.Head,scale);
        }
        Frame Device(Frame f) { return TrackerSpace.Device(World,f,scale); }
        public string LiveRoles()
        {
            var labels=new List<string>();
            foreach (var binding in ids)
                if (input.Devices.ContainsKey(binding.Value)) labels.Add(binding.Key.ToString());
            return labels.Count==0 ? "No trackers" : string.Join("  ",labels.ToArray());
        }
        public bool Target(Role role, out Frame target)
        {
            string id;
            Frame pose;
            target = default(Frame);
            if (!ids.TryGetValue(role,out id) || !input.Devices.TryGetValue(id,out pose)) return false;
            target = Device(pose) * offsets[role];
            return (target.P - Device(input.Head).P).sqrMagnitude < 6.25f;
        }
    }
}
