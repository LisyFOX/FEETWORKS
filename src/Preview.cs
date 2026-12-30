using System;
using System.Collections.Generic;
using StressLevelZero.Rig;
using UnityEngine;
using Object=UnityEngine.Object;

namespace FEETWORKS
{
    // One visual for each serial with a live pose. Do not parent to a skeleton
    // bone or apply the strap-to-joint offset during this preview.
    internal sealed class TrackerPreview : IDisposable
    {
        sealed class Marker : IDisposable
        {
            public readonly GameObject Node;
            readonly Material paint;
            Role? role;
            bool configured;
            public Marker(string serial)
            {
                Node=GameObject.CreatePrimitive(PrimitiveType.Sphere);
                try
                {
                    Node.name="FEETWORKS preview "+serial;
                    var shape=Node.GetComponent<Collider>();
                    shape.enabled=false;
                    Object.Destroy(shape);
                    Node.layer=2;
                    paint=Node.GetComponent<Renderer>().material;
                    paint.EnableKeyword("_EMISSION");
                }
                catch { Dispose(); throw; }
            }
            public void Place(Vector3 position,Role? assignment)
            {
                Node.transform.position=position;
                if (!configured || role!=assignment)
                {
                    configured=true;
                    role=assignment;
                    Color tint=Tint(role);
                    paint.color=tint;
                    if (paint.HasProperty("_EmissionColor")) paint.SetColor("_EmissionColor",tint*.8f);
                    Node.transform.localScale=Vector3.one*Diameter(role);
                }
                if (!Node.activeSelf) Node.SetActive(true);
            }
            public void Dispose()
            {
                if (Node) { Node.SetActive(false); Object.Destroy(Node); }
                if (paint) Object.Destroy(paint);
            }
        }

        readonly Dictionary<string,Marker> markers=new Dictionary<string,Marker>(StringComparer.OrdinalIgnoreCase);
        readonly RigManager owner=Object.FindObjectOfType<RigManager>();
        readonly Transform eyes=Camera.main.transform;

        internal static float Diameter(Role? role)
        {
            if (role==Role.Waist) return .135f;
            if (role==Role.LeftKnee || role==Role.RightKnee) return .08f;
            return .105f;
        }
        internal static Color Tint(Role? role)
        {
            switch(role)
            {
                case Role.LeftFoot: case Role.LeftKnee: return new Color(.02f,.8f,1,1);
                case Role.RightFoot: case Role.RightKnee: return new Color(1,.27f,.04f,1);
                case Role.Waist: return new Color(.35f,1,.22f,1);
                default: return Color.white;
            }
        }
        public void Update(SteamTracking input,Dictionary<Role,string> manual)
        {
            foreach (var item in markers)
                if (!input.Devices.ContainsKey(item.Key)) item.Value.Node.SetActive(false);
            if (input.Devices.Count==0 || !owner || !eyes) return;
            var sample=new HeightSample(owner,eyes);
            float eyeHeight=eyes.position.y-sample.Floor;
            float correction=HeightModel.Correction(input.Head.P.y,sample.FloorOffset,eyeHeight,sample.TrackingScale);
            float scale=HeightModel.Scale(input.Head.P.y,sample.FloorOffset,eyeHeight,sample.TrackingScale);
            Frame origin=TrackerSpace.Origin(new Frame(eyes),input.Head,scale);
            Vector3 right=Vector3.ProjectOnPlane(input.Head.Q*Vector3.right,Vector3.up).normalized;
            var roles=new Mapping(input.Devices,input.Head.P,right,manual,correction).Bound;
            foreach (var item in input.Devices)
            {
                Marker marker;
                if (!markers.TryGetValue(item.Key,out marker))
                    markers.Add(item.Key,marker=new Marker(item.Key));
                Role? role=null;
                foreach (var pair in roles)
                    if (StringComparer.OrdinalIgnoreCase.Equals(item.Key,pair.Value)) { role=pair.Key; break; }
                marker.Place(TrackerSpace.Device(origin,item.Value,scale).P,role);
            }
        }
        public void Reflect(CalibrationMirror mirror)
        {
            foreach (var item in markers) mirror.Sync(item.Key,item.Value.Node);
        }
        public void Dispose()
        {
            foreach (var marker in markers.Values) marker.Dispose();
            markers.Clear();
        }
    }
}
