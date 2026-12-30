using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FEETWORKS
{
    internal enum Boot { None, Spikes, DeadWeight, Spring }

    internal struct BootGeometry
    {
        public readonly Vector3 Offset,Scale,Center,Size;
        public float Toe { get { return Center.z+Size.z*.5f; } }
        public BootGeometry(Boot kind)
        {
            bool spike=kind==Boot.Spikes;
            Offset=spike ? new Vector3(0,0,.135f) : new Vector3(0,.068f,-.04f);
            Scale=spike ? new Vector3(.045f,.055f,.045f) :
                kind==Boot.DeadWeight ? new Vector3(.15f,.085f,.13f) : Vector3.one*.105f;
            var half=new Vector3(.056f,.045f,.1275f);
            Vector3 min=-half,max=half;
            if (kind!=Boot.None)
            {
                // Unity's capsule is two units high and rotated onto the toe axis.
                Vector3 extent=spike ? new Vector3(Scale.x*.5f,Scale.z*.5f,Scale.y) : Scale*.5f;
                min=Vector3.Min(min,Offset-extent);
                max=Vector3.Max(max,Offset+extent);
            }
            Center=(min+max)*.5f;
            Size=max-min;
        }
    }

    internal static class Support
    {
        public static Vector3 BlockedMotion(Vector3 error,Vector3 normal)
        {
            // A supporting surface can block penetration, never lift-off or a slide.
            return normal*Math.Max(0,Vector3.Dot(error,normal));
        }

        // Position error is a virtual spring. No tension and no friction
        // without pressure. Units are metres and metres per second squared.
        public static Vector3 Reaction(Vector3 error,Vector3 normal,float friction)
        {
            float depth = Vector3.Dot(error,normal);
            if (depth <= .004f) return Vector3.zero;
            float push = Math.Min(14f,(depth-.004f)*240);
            Vector3 tangent = error - depth*normal;
            return normal*push + Vector3.ClampMagnitude(tangent*240,friction*push);
        }
    }

    internal sealed class Segment
    {
        public readonly GameObject Node;
        public readonly Rigidbody Body;
        public readonly Collider Shape;
        public readonly BoxCollider Box;
        public readonly CapsuleCollider Capsule;
        public readonly ImpactSignal Signal=new ImpactSignal();
        Vector3 last;
        public Strike Combat;
        public Vector3 Swing;
        readonly SwingHistory history=new SwingHistory();
        public Vector3 Recent { get { return history.Recent(Time.realtimeSinceStartup); } }
        public void Sample(Vector3 swing,float dt)
        {
            Swing=swing;
            if (!CanHit) { history.Reset(); return; }
            history.Observe(swing,Time.realtimeSinceStartup);
            if (Combat.Candidate(Recent))
                Combat.Sweep(this,dt);
        }
        public bool CanHit;
        public int SensorId;
        public void Arm(Strike combat)
        {
            Combat=combat;
            SensorId=Node.AddComponent<StrikeSensor>().GetInstanceID();
            StrikeSensor.Sources.Add(SensorId,this);
        }
        bool live;

        public Segment(string name,float length,float radius)
        {
            Node=new GameObject("FEETWORKS "+name);
            Node.SetActive(false);
            Body=Node.AddComponent<Rigidbody>();
            Body.useGravity=false;
            Body.mass=1.6f;
            Body.maxAngularVelocity=24;
            Body.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
            if (length>0)
            {
                var cap=Capsule=Node.AddComponent<CapsuleCollider>();
                cap.radius=radius;
                // Small overlap where the two capsules meet, even on a bent knee.
                cap.height=length+radius*.65f;
                Shape=cap;
            }
            else
            {
                Shape=Box=Node.AddComponent<BoxCollider>();
                Box.size=new BootGeometry(Boot.None).Size;
            }
        }

        public void Off()
        {
            if (Node) Node.SetActive(false);
            history.Reset();
            Signal.Reset();
            Swing=Vector3.zero;
            CanHit=live=false;
        }

        public bool Follow(Vector3 p,Quaternion q,float dt)
        {
            Vector3 step=p-last;
            last=p;
            if (!live || step.sqrMagnitude>.45f*.45f || (p-Body.position).sqrMagnitude>.65f*.65f)
            {
                Node.SetActive(true);
                Body.position=p;
                Body.rotation=q;
                Body.velocity=Body.angularVelocity=Vector3.zero;
                CanHit=false; live=true;
                return false;
            }
            CanHit=step.sqrMagnitude<.25f*.25f;
            Vector3 desired=Vector3.ClampMagnitude(step/dt,7f)+(p-Body.position)*32;
            Body.velocity=Vector3.MoveTowards(Body.velocity,Vector3.ClampMagnitude(desired,9),dt*115);
            Quaternion delta=q*Quaternion.Inverse(Body.rotation);
            float angle;
            Vector3 axis;
            delta.ToAngleAxis(out angle,out axis);
            if (angle>180) angle-=360;
            Body.angularVelocity=Math.Abs(angle)<.1f ? Vector3.zero :
                Vector3.ClampMagnitude(axis*(angle*.65f),22);
            return true;
        }

        public void Link(Vector3 a,Vector3 b,float dt)
        {
            Follow((a+b)*.5f,Quaternion.FromToRotation(Vector3.up,b-a),dt);
        }
    }

    internal sealed class BootSlot : IDisposable
    {
        public readonly Segment Foot;
        readonly PhysicMaterial grip;
        GameObject marker;
        Material paint;
        public Boot Kind {get; private set;}
        public BootGeometry Geometry {get; private set;}
        public BootSlot(Segment foot)
        {
            Foot=foot;
            Geometry=new BootGeometry(Boot.None);
            grip=new PhysicMaterial();
            foot.Shape.sharedMaterial=grip;
        }
        public void Set(Boot kind,bool climb)
        {
            float mu=climb ? 1.15f : .45f;
            grip.staticFriction=mu;
            grip.dynamicFriction=mu*.85f;
            grip.frictionCombine=climb ? PhysicMaterialCombine.Maximum : PhysicMaterialCombine.Average;
            if (Kind==kind) return;
            Clear();
            Kind=kind;
            Geometry=new BootGeometry(kind);
            Foot.Box.center=Geometry.Center;
            Foot.Box.size=Geometry.Size;
            Foot.Signal.Reset();
            Foot.Body.mass=kind==Boot.DeadWeight ? 8 : 1.6f;
            if (kind==Boot.None) return;
            bool spike=kind==Boot.Spikes, heavy=kind==Boot.DeadWeight;
            marker=GameObject.CreatePrimitive(spike ? PrimitiveType.Capsule :
                heavy ? PrimitiveType.Cube : PrimitiveType.Sphere);
            marker.name="FEETWORKS "+kind;
            marker.GetComponent<Collider>().enabled=false;
            marker.transform.SetParent(Foot.Node.transform,false);
            marker.transform.localPosition=Geometry.Offset;
            marker.transform.localRotation=spike ? Quaternion.Euler(90,0,0) : Quaternion.identity;
            marker.transform.localScale=Geometry.Scale;
            paint=marker.GetComponent<Renderer>().material;
            paint.color=spike ? new Color(1,.12f,.06f,1) : heavy ?
                new Color(.8f,.3f,1,1) : new Color(.05f,1,.65f,1);
        }
        void Clear()
        {
            if (marker) Object.Destroy(marker);
            if (paint) Object.Destroy(paint);
        }
        public void Dispose() { Clear(); if (grip) Object.Destroy(grip); }
    }

    internal sealed class PhysicalLeg : IDisposable
    {
        readonly Leg leg;
        readonly Segment thigh,shin;
        public readonly BootSlot Slot;
        readonly Rig rig;
        readonly List<Segment> all;
        readonly float hipHeight;
        float hitAfter;
        bool wasActive,wasWalking;
        public bool Grounded;

        public PhysicalLeg(Rig owner, Leg limb, List<Segment> parts)
        {
            rig=owner; leg=limb; all=parts;
            hipHeight=rig.Pelvis.position.y-leg.Ankle.position.y;
            var side=limb==owner.Left ? "L " : "R ";
            parts.Add(thigh=new Segment(side+"thigh",leg.Upper,.071f));
            parts.Add(shin=new Segment(side+"shin",leg.Lower,.055f));
            var foot=new Segment(side+"foot",0,0);
            parts.Add(foot);
            Slot=new BootSlot(foot);
            var combat=new Strike(owner.Root,Slot);
            // Keep the proxies out of the stock floor and crouch probes.
            thigh.Node.layer=shin.Node.layer=foot.Node.layer=owner.PlayerLayer;
            thigh.Arm(combat);
            shin.Arm(combat);
            foot.Arm(combat);
        }

        bool Contact(Vector3 direction,float reach,out RaycastHit hit,float along=0)
        {
            var foot=Slot.Foot.Body;
            if (!Physics.Raycast(foot.position+foot.rotation*Vector3.forward*along,direction,out hit,reach,
                -5,QueryTriggerInteraction.Ignore)) return false;
            var col=hit.collider;
            if (!col || col.transform.IsChildOf(rig.Root)) return false;
            foreach (var s in all) if (s.Shape==col) return false;
            return true;
        }

        public void Disable()
        {
            leg.Blocked=wasActive=Grounded=false;
            thigh.Off(); shin.Off(); Slot.Foot.Off();
        }

        public Vector3 Step(float dt,bool climb)
        {
            leg.Blocked=Grounded=false;
            if (wasWalking!=rig.NativeWalk)
            {
                Disable();
                wasWalking=rig.NativeWalk;
            }
            if (!leg.Active && !rig.NativeWalk) { if (wasActive) Disable(); return Vector3.zero; }
            thigh.Link(leg.RootPoint,leg.Bend,dt);
            shin.Link(leg.Bend,leg.Sole.P,dt);
            var foot=Slot.Foot;
            Vector3 target=leg.Sole.P+leg.Sole.Q*new Vector3(0,-.04f,.047f);
            bool steady=foot.Follow(target,leg.Sole.Q,dt);
            if (!wasActive)
            {
                // Unity resets ignored pairs on deactivation.
                foreach (var s in new[]{thigh,shin,foot})
                {
                    foreach (var col in rig.Self)
                        if (col && col.enabled && col.gameObject.activeInHierarchy)
                            Physics.IgnoreCollision(s.Shape,col,true);
                    foreach (var other in all)
                        if (other!=s && other.Node.activeSelf) Physics.IgnoreCollision(s.Shape,other.Shape,true);
                }
                wasActive=true;
            }
            // The native walk still carries the three shapes and boot graphics.
            // Never score stick movement as a kick, climb or spring jump.
            if (rig.NativeWalk) return Vector3.zero;
            foot.Sample(leg.Swing,dt);
            shin.Sample(leg.ShinSwing,dt);
            thigh.Sample(leg.ThighSwing,dt);
            if (!steady) return Vector3.zero;
            Rigidbody body=foot.Body;
            RaycastHit hit;
            Vector3 error=body.position-target;
            Vector3 response=Vector3.zero;
            leg.Resistance=Vector3.zero;
            Vector3 down=body.rotation*Vector3.down;
            if ((Contact(down,.054f,out hit) || Contact(down,.054f,out hit,Slot.Geometry.Toe-.0325f) ||
                Contact(down,.054f,out hit,-.095f)) && hit.normal.y>.45f)
            {
                Grounded=true;
                leg.Resistance=Support.BlockedMotion(error,hit.normal);
                // Ordinary floor locomotion stays with the game's ball.
                if (climb && rig.Pelvis.position.y-hit.point.y < hipHeight-.06f &&
                    (!hit.rigidbody || hit.rigidbody.isKinematic))
                    response=Support.Reaction(error,hit.normal,1.15f);
            }
            Vector3 toe=body.rotation*Vector3.forward;
            if (Contact(toe,Slot.Geometry.Toe+.0125f,out hit))
            {
                leg.Resistance+=Support.BlockedMotion(error-leg.Resistance,hit.normal);
                var other=hit.rigidbody;
                if (other && !other.isKinematic)
                {
                    float speed=Vector3.Dot(body.velocity-other.GetPointVelocity(hit.point),toe);
                    int gain=foot.Combat.Gain;
                    if (Slot.Kind==Boot.Spikes && Time.time>=hitAfter && speed*gain>1.3f && Vector3.Dot(leg.Swing,toe)*gain>1.3f)
                    {
                        other.AddForceAtPosition(toe*Math.Min(10,speed*gain*2.2f),hit.point,ForceMode.Impulse);
                        hitAfter=Time.time+.22f;
                    }
                }
                else if (climb && Math.Abs(hit.normal.y)<.65f)
                    response+=Support.Reaction(error,hit.normal,1.15f);
            }
            leg.Blocked=leg.Resistance.sqrMagnitude>.000001f;
            return response;
        }
        public void Dispose() { Slot.Dispose(); }
    }

    internal sealed class Legs : IDisposable
    {
        readonly List<Segment> parts=new List<Segment>();
        readonly Rig rig;
        readonly PhysicalLeg left,right;
        readonly Hitboxes outlines=new Hitboxes();
        float lastHeight,armedUntil,jumpAfter;
        public Legs(Rig owner)
        {
            rig=owner;
            try
            {
                left=new PhysicalLeg(rig,rig.Left,parts);
                right=new PhysicalLeg(rig,rig.Right,parts);
            }
            catch { Dispose(); throw; }
        }
        public void Equip(Boot l,Boot r,bool climb,int gain,bool show)
        {
            bool changed=left.Slot.Kind!=l || right.Slot.Kind!=r;
            left.Slot.Set(l,climb);
            right.Slot.Set(r,climb);
            left.Slot.Foot.Combat.Gain=right.Slot.Foot.Combat.Gain=gain;
            outlines.Configure(parts,show,changed);
        }
        public void Pause()
        {
            left.Disable(); right.Disable();
            armedUntil=lastHeight=0;
        }
        public void Step(bool climb,float height)
        {
            float dt=Time.fixedDeltaTime;
            Vector3 force=left.Step(dt,climb)+right.Step(dt,climb);
            outlines.Refresh();
            if (climb && force.sqrMagnitude>0)
                rig.Pelvis.AddForce(Vector3.ClampMagnitude(force,18),ForceMode.Acceleration);
            bool spring=(left.Grounded && left.Slot.Kind==Boot.Spring) ||
                        (right.Grounded && right.Slot.Kind==Boot.Spring);
            if (!spring) armedUntil=0;
            else if (height<-.16f) armedUntil=Time.time+.55f;
            if (spring && Time.time<armedUntil && Time.time>jumpAfter &&
                height>-.1f && height-lastHeight>.3f*dt)
            {
                rig.Pelvis.AddForce(Vector3.up*3.6f,ForceMode.VelocityChange);
                jumpAfter=Time.time+1;
                armedUntil=0;
            }
            lastHeight=height;
        }
        public void Dispose()
        {
            outlines.Dispose();
            if (left!=null) left.Dispose();
            if (right!=null) right.Dispose();
            foreach (var p in parts) {
                StrikeSensor.Sources.Remove(p.SensorId);
                if (p.Node) { p.Off(); Object.Destroy(p.Node); }
            }
        }
    }
}
