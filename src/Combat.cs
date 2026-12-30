using System;
using System.Collections.Generic;
using UnityEngine;
using StressLevelZero.Combat;
using PuppetMasta;

namespace FEETWORKS
{
    // A tracker sample may precede the physics contact by a few fixed updates.
    internal sealed class SwingHistory
    {
        Vector3 peak;
        float expires;
        public void Reset() { peak=Vector3.zero; expires=0; }
        public Vector3 Recent(float now) { return now<expires ? peak : Vector3.zero; }
        public void Observe(Vector3 swing,float now)
        {
            if (now>=expires || Vector3.Dot(swing,peak)<0 || swing.sqrMagnitude>=peak.sqrMagnitude)
            {
                peak=swing;
                expires=now+.085f;
            }
        }
    }

    // The three colliders on a side share a single cooldown.
    internal sealed class Strike
    {
        readonly Transform owner;
        readonly BootSlot slot;
        public int Gain=2;
        float readyAt,logAfter;
        bool sweepFailed;
        public bool Ready { get { return Time.time>=readyAt; } }
        public Strike(Transform root,BootSlot equipped) { owner=root; slot=equipped; }

        public static float Damage(float speed,Boot kind)
        {
            if (!(speed>1.05f)) return 0;
            float multiplier=kind==Boot.Spikes ? 1.65f : kind==Boot.DeadWeight ? 1.4f : 1;
            return Math.Min(75,(4+(speed-1.05f)*13)*multiplier);
        }

        public static float ImpactSpeed(Vector3 swing,Vector3 direction,float closing,int gain=1)
        {
            // Neither stick movement nor an object falling onto a still leg qualifies.
            float into=Vector3.Dot(swing,direction);
            if (!(closing>.25f && into>.35f && into*gain>.5f)) return 0;
            return Math.Min(swing.magnitude,into*1.5f)*gain;
        }

        public bool Candidate(Vector3 swing)
        {
            return Ready && swing.sqrMagnitude*Gain*Gain>1.05f*1.05f;
        }

        public void Sweep(Segment limb,float dt)
        {
            if (sweepFailed || !Ready || !limb.CanHit) return;
            Vector3 velocity=limb.Body.velocity;
            float speed=velocity.magnitude;
            if (speed<.35f || Vector3.Dot(velocity,limb.Recent)<=0) return;
            try
            {
                // Use the actual box/capsule. Stop at the first solid obstacle.
                RaycastHit hit;
                if (limb.Body.SweepTest(velocity/speed,out hit,Math.Min(.12f,speed*dt+.004f),
                    QueryTriggerInteraction.Ignore))
                {
                    Vector3 other=hit.rigidbody ? hit.rigidbody.GetPointVelocity(hit.point) : Vector3.zero;
                    TryHit(limb,hit.collider,hit.point,hit.normal,Vector3.Dot(other-velocity,hit.normal),"sweep");
                }
            }
            catch(Exception e)
            {
                sweepFailed=true;
                Mod.Log("Kick sweep failed, using collision contacts: "+e);
            }
        }

        public void Hit(Segment limb,Collision collision)
        {
            limb.Signal.Contact(Time.realtimeSinceStartup);
            if (!limb.CanHit || !Candidate(limb.Recent)) return;
            var contacts=collision.contacts;
            for (int i=0;i<contacts.Length && Ready;i++)
            {
                var point=contacts[i];
                float closing=Math.Abs(Vector3.Dot(collision.relativeVelocity,point.normal));
                TryHit(limb,collision.collider,point.point,point.normal,closing,"contact");
            }
        }

        void TryHit(Segment limb,Collider target,Vector3 position,Vector3 normal,float closing,string method)
        {
            if (!owner || !target || target.isTrigger || target.transform.IsChildOf(owner)) return;
            Vector3 direction=-normal;
            float speed=ImpactSpeed(limb.Recent,direction,closing,Gain);
            Boot kind=limb==slot.Foot ? slot.Kind : Boot.None;
            float damage=Damage(speed,kind);
            if (damage<=0 || target.GetComponentInParent<PlayerDamageReceiver>()) return;
            var enemy=target.GetComponentInParent<EnemyDamageReceiver>();
            var zombie=target.GetComponentInParent<ZombieDamageReciever>();
            var muscle=target.GetComponentInParent<MuscleCollisionBroadcaster>();
            var prop=target.GetComponentInParent<Prop_DamageReceiver>();
            var receiver=target.GetComponentInParent<AttackReceiver>();
            var generic=target.GetComponentInParent<GenericAttackReceiver>();
            if (!enemy && !zombie && !muscle && !prop && !receiver && !generic)
            {
                if (target.attachedRigidbody && Time.time>=logAfter)
                {
                    Mod.Log("Kick contacted "+target.name+" without a damage receiver");
                    logAfter=Time.time+2;
                }
                return;
            }
            var attack=new Attack {
                origin=position, normal=normal, collider=target,
                attackType=kind==Boot.Spikes ? AttackType.Stabbing : AttackType.Blunt,
                force=direction*Math.Min(speed*limb.Body.mass,24), damage=damage
            };
            readyAt=Time.time+.22f;
            string result;
            bool reduced=false;
            string targetName=target.name;
            if (enemy)
            {
                var hp=enemy.e_health;
                float before=hp ? hp.cur_Health : 0;
                enemy.ReceiveAttack(attack);
                reduced=hp && hp.cur_Health<before;
                result=hp ? string.Format("enemy HP {0:F1} -> {1:F1}",before,hp.cur_Health) : "enemy";
            }
            else if (zombie) { zombie.ReceiveAttack(attack); result="zombie"; }
            else if (muscle) result=HitMuscle(muscle,attack,out reduced);
            else if (prop) { prop.ReceiveAttack(attack); result="prop"; }
            else if (receiver) { receiver.ReceiveAttack(attack); result="receiver"; }
            else { generic.ReceiveAttack(attack); result="generic"; }
            limb.Signal.Attack(Time.realtimeSinceStartup,reduced);
            Mod.Log(string.Format("{0} {1} {2} at {3:F2} m/s x{4}, {5}, attack {6:F1}, {7}",
                limb.Node.name,method,targetName,speed/Gain,Gain,kind,damage,result));
        }

        static SubBehaviourHealth HealthOf(MuscleCollisionBroadcaster muscle)
        {
            if (!muscle.puppetMaster) return null;
            var behaviours=muscle.puppetMaster.behaviours;
            if (behaviours==null) return null;
            foreach (var b in behaviours)
            {
                if (!b || !b.enabled) continue;
#if OFFLINE_TEST
                var nav=b as BehaviourBaseNav;
                var gun=b as BehaviourGunther;
                var head=b as BehaviourHead;
                var hover=b as BehaviourHovercraft;
#else
                var nav=b.TryCast<BehaviourBaseNav>();
                var gun=b.TryCast<BehaviourGunther>();
                var head=b.TryCast<BehaviourHead>();
                var hover=b.TryCast<BehaviourHovercraft>();
#endif
                if (nav) return nav.health;
                if (gun) return gun.health;
                if (head) return head.health;
                if (hover) return hover.health;
            }
            return null;
        }
        static float LimbHP(SubBehaviourHealth hp)
        {
            return hp.cur_arm_lf+hp.cur_arm_rt+hp.cur_leg_lf+hp.cur_leg_rt;
        }
        static string HitMuscle(MuscleCollisionBroadcaster muscle,Attack attack,out bool reduced)
        {
            reduced=false;
            var hp=HealthOf(muscle);
            if (hp==null) { muscle.ReceiveAttack(attack); return "muscle"; }
            float before=hp.cur_hp,limbs=LimbHP(hp);
            int index=muscle.muscleIndex;
            muscle.ReceiveAttack(attack);
            // Some puppet broadcasters only relay the physical reaction. Never
            // repeat damage if the native event already changed body or limb HP.
            if (before>0 && hp.cur_hp==before && LimbHP(hp)==limbs && index>=0 &&
                hp.muscles!=null && index<hp.muscles.Length)
                hp.TakeDamage(index,attack);
            reduced=hp.cur_hp<before || LimbHP(hp)<limbs;
            return string.Format("muscle {0}, HP {1:F1} -> {2:F1}, limb delta {3:F1}",
                index,before,hp.cur_hp,limbs-LimbHP(hp));
        }
    }

    public sealed class StrikeSensor : MonoBehaviour
    {
        internal static readonly Dictionary<int,Segment> Sources=new Dictionary<int,Segment>();
#if !OFFLINE_TEST
        public StrikeSensor(IntPtr ptr) : base(ptr) {}
#endif
        public void OnCollisionEnter(Collision collision) { Contact(collision); }
        public void OnCollisionStay(Collision collision) { Contact(collision); }
        void Contact(Collision collision)
        {
            try
            {
                Segment limb;
                if (Sources.TryGetValue(GetInstanceID(),out limb)) limb.Combat.Hit(limb,collision);
            }
            catch(Exception e)
            {
                Sources.Remove(GetInstanceID());
                Mod.Log("Damage disabled for this collider: "+e);
            }
        }
    }
}
