using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace FEETWORKS
{
    internal enum Indicator { Idle, Contact, Attack, Damage }

    internal sealed class ImpactSignal
    {
        float contact,attack,damage;
        public void Reset() { contact=attack=damage=0; }
        public void Contact(float now) { contact=now+.10f; }
        public void Attack(float now,bool confirmed)
        {
            attack=now+.4f;
            damage=confirmed ? now+.55f : 0;
        }
        public Indicator Read(float now)
        {
            if (now<damage) return Indicator.Damage;
            if (now<attack) return Indicator.Attack;
            return now<contact ? Indicator.Contact : Indicator.Idle;
        }
    }

    // Render in the rigidbody's local space, including its displacement under load.
    internal sealed class Hitboxes : IDisposable
    {
        sealed class Outline
        {
            public GameObject Node;
            public Material Paint;
            public ImpactSignal Signal;
            public Indicator? Last;
        }
        readonly List<Outline> lines=new List<Outline>();
        static readonly Color[] colors={
            new Color(.05f,.85f,1),new Color(1,.85f,.03f),new Color(1,.12f,.8f),new Color(.1f,1,.15f)
        };
        public static Vector3[] Box(Vector3 center,Vector3 size)
        {
            // Trace every edge, retracing three to keep one continuous line.
            int[] path={0,1,3,2,0,4,5,1,5,7,3,7,6,2,6,4};
            var points=new Vector3[path.Length];
            for (int i=0;i<points.Length;i++)
            {
                int n=path[i];
                points[i]=center+new Vector3((n&1)==0?-size.x:size.x,
                    (n&2)==0?-size.y:size.y,(n&4)==0?-size.z:size.z)*.5f;
            }
            return points;
        }
        public static Vector3[] Capsule(Vector3 center,float radius,float height)
        {
            var points=new List<Vector3>();
            float half=Math.Max(0,height*.5f-radius);
            // Two perpendicular outlines, both starting and ending at the top pole.
            foreach (var axis in new[]{Vector3.right,Vector3.forward})
            {
                for (int i=0;i<=32;i++)
                {
                    double angle=i*Math.PI/16;
                    var curve=radius*((float)Math.Sin(angle)*axis+(float)Math.Cos(angle)*Vector3.up);
                    if (i<=8) points.Add(center+curve+half*Vector3.up);
                    if (i>=8 && i<=24) points.Add(center+curve-half*Vector3.up);
                    if (i>=24) points.Add(center+curve+half*Vector3.up);
                }
            }
            return points.ToArray();
        }

        public void Configure(List<Segment> parts,bool show,bool changed)
        {
            if (show && !changed && lines.Count>0) return;
            Dispose();
            if (!show) return;
            try
            {
                var shader=Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
                if (!shader) throw new InvalidOperationException("No outline shader found.");
                foreach (var part in parts)
                {
                    var item=new Outline { Node=new GameObject("FEETWORKS hitbox"),Signal=part.Signal };
                    lines.Add(item);
                    item.Node.transform.SetParent(part.Node.transform,false);
                    item.Paint=new Material(shader);
                    var line=item.Node.AddComponent<LineRenderer>();
                    line.sharedMaterial=item.Paint;
                    line.useWorldSpace=false;
                    line.startWidth=line.endWidth=.004f;
                    var points=part.Box ? Box(part.Box.center,part.Box.size) :
                        Capsule(part.Capsule.center,part.Capsule.radius,part.Capsule.height);
                    line.positionCount=points.Length;
                    for (int i=0;i<points.Length;i++) line.SetPosition(i,points[i]);
                }
                Refresh();
            }
            catch(Exception e) { Failed(e); }
        }
        public void Refresh()
        {
            if (lines.Count==0) return;
            try
            {
                float now=Time.realtimeSinceStartup;
                foreach (var item in lines)
                {
                    var next=item.Signal.Read(now);
                    if (next==item.Last) continue;
                    item.Paint.color=colors[(int)next];
                    item.Last=next;
                }
            }
            catch(Exception e) { Failed(e); }
        }
        void Failed(Exception e)
        {
            Dispose();
            Mod.Log("Collider outlines unavailable. "+e);
        }
        public void Dispose()
        {
            foreach (var item in lines)
            {
                if (item.Node) { item.Node.SetActive(false); Object.Destroy(item.Node); }
                if (item.Paint) Object.Destroy(item.Paint);
            }
            lines.Clear();
        }
    }
}
