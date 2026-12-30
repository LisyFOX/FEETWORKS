using System;
using UnityEngine;
using StressLevelZero.Rig;
using StressLevelZero.VRMK;

namespace FEETWORKS
{
    internal sealed class Rig
    {
        public readonly Transform Root, Eyes, Hip;
        public readonly Rigidbody Pelvis;
        public readonly SkinnedMeshRenderer BodyMesh;
        public Region Driven
        {
            get
            {
                return (waistActive?Region.Waist:Region.Native) |
                    (Left.HasPose?Region.Left:Region.Native) |
                    (Right.HasPose?Region.Right:Region.Native);
            }
        }
        public readonly Leg Left, Right;
        public readonly float Floor, Height, FloorOffset, TrackingScale;
        public readonly int PlayerLayer;
        readonly float hipLift;
        Frame solvedHip;
        readonly ControllerRig controls;
        readonly Walking walking=new Walking();
        public bool NativeWalk { get { return walking.Active; } }
        bool waistActive;
        public readonly Collider[] Self;

        public Rig()
        {
            var rm = UnityEngine.Object.FindObjectOfType<RigManager>();
            if (!rm || !Camera.main) throw new InvalidOperationException("Load a playable level before calibrating.");
            controls=rm.ControllerRig;
            Root = rm.transform;
            Eyes = Camera.main.transform;
            Pelvis = rm.physicsRig.physBody.rbPelvis;
            if (!Pelvis) throw new InvalidOperationException("Missing PhysBody.rbPelvis");
            var world = rm.gameWorldSkeletonRig;
            var visual = world ? (Component)world : rm;
            var blender = world && world.body ? world.body.ArtToBlender : null;
            if (!blender) blender = visual.GetComponentInChildren<SLZ_BodyBlender>();
            if (!blender) blender = rm.GetComponentInChildren<SLZ_BodyBlender>();
            var bones = blender ? blender.bones : null;
            if (bones != null && bones.hip && bones.lfAnkle && bones.rtAnkle)
            {
                Hip = bones.hip;
                Left = new Leg(bones.lfUpLeg,bones.lfKnee,bones.lfAnkle,false);
                Right = new Leg(bones.rtUpLeg,bones.rtKnee,bones.rtAnkle,true);
            }
            else
            {
                var anim = world && world.characterAnimationManager ? world.characterAnimationManager.animator : null;
                if (!anim || !anim.isHuman)
                    foreach (var candidate in visual.GetComponentsInChildren<Animator>())
                        if (candidate.isHuman) { anim=candidate; break; }
                if (!anim || !anim.isHuman) throw new InvalidOperationException("No player body blender or humanoid animator.");
                Hip = anim.GetBoneTransform(HumanBodyBones.Hips);
                Left = new Leg(anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg),
                    anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg),anim.GetBoneTransform(HumanBodyBones.LeftFoot),false);
                Right = new Leg(anim.GetBoneTransform(HumanBodyBones.RightUpperLeg),
                    anim.GetBoneTransform(HumanBodyBones.RightLowerLeg),anim.GetBoneTransform(HumanBodyBones.RightFoot),true);
            }
            if (!Hip || Hip.GetComponent<Rigidbody>()) throw new InvalidOperationException("Expected visual hips.");
            if (blender && blender.bodyMesh01)
            {
                BodyMesh=blender.bodyMesh01;
                bool leftBound=false,rightBound=false;
                foreach (var bone in blender.bodyMesh01.bones)
                {
                    if (bone==Left.Ankle) leftBound=true;
                    if (bone==Right.Ankle) rightBound=true;
                }
                Mod.Log("Body mesh uses tracked ankles L/R "+leftBound+"/"+rightBound);
            }
            var body=rm.physicsRig.physBody;
            // Use the physical arm layer so feet interact with the same NPC hitboxes.
            PlayerLayer=body.lfForearmCol ? body.lfForearmCol.gameObject.layer :
                body.pelvisCol ? body.pelvisCol.gameObject.layer : 2;
            if (PlayerLayer==0) PlayerLayer=2; // Ignore Raycast if no dedicated player layer.
            var sample=new HeightSample(rm,Eyes);
            Height=sample.Height;
            Floor=sample.Floor;
            FloorOffset=sample.FloorOffset;
            TrackingScale=sample.TrackingScale;
            float eyeHeight=Eyes.position.y-Floor;
            if (!(eyeHeight>.85f && eyeHeight<2.7f))
                throw new InvalidOperationException("Stand on level ground before calibration.");
            // The body animation can be mid-stride or crouched when the wheel closes.
            // Use the physical floor and measured bone lengths for a neutral stance.
            float riseL=Left.StandingRootY(Floor)-Left.Thigh.position.y;
            float riseR=Right.StandingRootY(Floor)-Right.Thigh.position.y;
            hipLift=Mathf.Clamp(Math.Min(riseL,riseR),0,.22f);
            Mod.Log(string.Format("BodyVitals height {0:F3}m floor offset {1:F3}m, VR scale {2:F3}, "+
                "eye above ball floor {3:F3}m, hip correction {4:F3}m, layer {5}, mesh {6}",
                Height,FloorOffset,TrackingScale,eyeHeight,hipLift,PlayerLayer,
                blender && blender.bodyMesh01 ? blender.bodyMesh01.name : "Animator"));
            var colliders = rm.GetComponentsInChildren<Collider>(true);
            Self = new Collider[colliders.Length];
            for (int i=0;i<Self.Length;i++) Self[i]=colliders[i];
        }

        public Frame Neutral(Role role)
        {
            var f=new Frame(Bone(role));
            if (role==Role.Waist) f.P.y+=hipLift;
            if (role==Role.LeftFoot || role==Role.RightFoot) f.P.y=Floor+HeightModel.Ankle;
            return f;
        }

        Transform Bone(Role role)
        {
            switch(role)
            {
                case Role.LeftKnee: return Left.Knee;
                case Role.RightKnee: return Right.Knee;
                case Role.LeftFoot: return Left.Ankle;
                case Role.RightFoot: return Right.Ankle;
                default: return Hip;
            }
        }

        public void Solve(Calibration c, float dt)
        {
            float separation,lift;
            bool both=c.Stance(out separation,out lift);
            float axis=0;
            if (controls && controls.locoEnabled)
            {
                var move=controls.isRightHanded ? controls.leftController : controls.rightController;
                if (move) axis=move.GetThumbStickAxis().magnitude;
            }
            bool previous=NativeWalk;
            bool walk=walking.Update(both,axis,separation,lift,dt);
            if (previous!=walk) Mod.Log(walk ? "Using joystick walk animation" : "Resuming tracked legs");
            if (walk)
            {
                waistActive=false;
                Left.Native();
                Right.Native();
                return;
            }

            // Solve in memory. Never move the native hip or spine, which are
            // also ancestors of the arms and the first-person hand meshes.
            Frame waist;
            waistActive=c.Target(Role.Waist,out waist);
            Frame original=new Frame(Hip);
            solvedHip=waistActive ? new Frame(
                original.P+Vector3.ClampMagnitude(waist.P-original.P,.24f),
                Quaternion.RotateTowards(original.Q,waist.Q,75)) : original;
            Frame delta=solvedHip*original.Inverse();
            Left.Solve(c,dt,delta);
            Right.Solve(c,dt,delta);
        }

        public Frame SkinPose(Transform source,Region part)
        {
            if (part==Region.Waist) return solvedHip;
            return (part==Region.Left?Left:Right).SkinPose(source);
        }
    }

    internal struct HeightSample
    {
        public readonly float Height,Floor,FloorOffset,TrackingScale;
        public HeightSample(RigManager rm,Transform eyes)
        {
            var vitals=rm.bodyVitals;
            var body=rm.physicsRig.physBody;
            var controller=rm.ControllerRig;
            Height=HeightModel.Meters(vitals.realWorldHeight,3);
            if (!(Height>1 && Height<2.6f)) Height=HeightModel.Meters(vitals.playerHeight,3);
            FloorOffset=HeightModel.Meters(vitals.floorOffset,1);
            TrackingScale=controller && controller.vrRoot ? Math.Abs(controller.vrRoot.lossyScale.y) : 1;
            if (!(TrackingScale>.5f && TrackingScale<2)) TrackingScale=1;
            var ball=body.rbFeet ? body.rbFeet.GetComponent<SphereCollider>() : null;
            if (ball && ball.enabled) Floor=ball.bounds.min.y;
            else if (body.rbFeet && body.footballRadius>.01f)
                Floor=body.rbFeet.worldCenterOfMass.y-body.footballRadius;
            else Floor=eyes.position.y-(Height-.11f)*TrackingScale;
        }
    }

    internal static class HeightModel
    {
        public const float Ankle=.085f;
        public static float Meters(float value,float threshold)
        {
            return Math.Abs(value)>threshold ? value*.01f : value;
        }

        public static float StandingRise(float length,float horizontalSquared)
        {
            float reach=length*.993f;
            return (float)Math.Sqrt(Math.Max(0,reach*reach-horizontalSquared));
        }

        public static float Correction(float rawEye,float offset,float gameEye,float rootScale)
        {
            // Different rig modes expose the floor adjustment with different signs.
            // Select the correction consistent with the physical eye-to-floor span.
            // The camera is already corrected, so never add this to its Y again.
            float expected=gameEye/rootScale;
            float adjusted=rawEye+offset;
            if (Math.Abs(rawEye-offset-expected)<Math.Abs(adjusted-expected)) adjusted=rawEye-offset;
            if (Math.Abs(rawEye-expected)<Math.Abs(adjusted-expected)) adjusted=rawEye;
            return adjusted-rawEye;
        }
        public static float Scale(float rawEye,float offset,float gameEye,float rootScale)
        {
            float adjusted=rawEye+Correction(rawEye,offset,gameEye,rootScale);
            return adjusted>.5f ? Mathf.Clamp(gameEye/adjusted,rootScale*.9f,rootScale*1.1f) : rootScale;
        }
    }

    internal static class TwoBone
    {
        public static Vector3 Bend(Vector3 root, ref Vector3 end, Vector3 hint, float a, float b)
        {
            Vector3 delta = end-root;
            float d = Mathf.Clamp(delta.magnitude,Math.Abs(a-b)+.001f,a+b-.0001f);
            Vector3 axis = delta.sqrMagnitude < 1e-8f ? Vector3.down : delta.normalized;
            end = root+axis*d;
            Vector3 pole = Vector3.ProjectOnPlane(hint-root,axis);
            if (pole.sqrMagnitude < .000001f)
                pole = Vector3.ProjectOnPlane(Math.Abs(axis.z)<.9f ? Vector3.forward : Vector3.up,axis);
            float along = (a*a-b*b+d*d)/(2*d);
            return root + axis*along + pole.normalized*(float)Math.Sqrt(Math.Max(0,a*a-along*along));
        }
    }

    internal sealed class Leg
    {
        public readonly Transform Thigh,Knee,Ankle;
        readonly bool right;
        public readonly float Upper,Lower;
        public readonly Quaternion SoleOffset;
        public bool Active,Blocked;
        public Vector3 Resistance;
        Frame smooth,upperPose,kneePose,anklePose;
        public bool HasPose {get; private set;}
        public Vector3 RootPoint { get { return upperPose.P; } }
        public float MaxTravel;
        Vector3 startLocal;
        public float StandingRootY(float floor)
        {
            Vector3 flat=Thigh.position-Ankle.position;
            flat.y=0;
            return floor+HeightModel.Ankle+HeightModel.StandingRise(Upper+Lower,flat.sqrMagnitude);
        }
        public Frame SkinPose(Transform source)
        {
            if (source==Thigh) return upperPose;
            if (source==Knee) return kneePose;
            if (source==Ankle) return anklePose;
            // Keep the original local offsets of toes, twist bones and clothing.
            if (source.IsChildOf(Ankle)) return anklePose*new Frame(Ankle).Inverse()*new Frame(source);
            if (source.IsChildOf(Knee)) return kneePose*new Frame(Knee).Inverse()*new Frame(source);
            return upperPose*new Frame(Thigh).Inverse()*new Frame(source);
        }
        public void Native()
        {
            HasPose=Active=Blocked=false;
            upperPose=new Frame(Thigh);
            Bend=Knee.position;
            Sole=new Frame(Ankle.position,Ankle.rotation*SoleOffset);
            Resistance=Swing=ShinSwing=ThighSwing=Vector3.zero;
        }
        public float VisualY { get { return HasPose?anklePose.P.y:Ankle.position.y; } }
        public Frame Sole;
        public Vector3 Bend,Swing,ThighSwing,ShinSwing;
        Vector3 lastLocal,lastKnee,lastHip;
        public Leg(Transform thigh,Transform knee,Transform ankle,bool isRight)
        {
            Thigh=thigh; Knee=knee; Ankle=ankle; right=isRight;
            if (!thigh || !knee || !ankle) throw new InvalidOperationException("Incomplete player leg.");
            Upper=Vector3.Distance(thigh.position,knee.position);
            Lower=Vector3.Distance(knee.position,ankle.position);
            if (!(Upper>.1f && Lower>.1f)) throw new InvalidOperationException("Invalid leg lengths.");
            SoleOffset = Quaternion.Inverse(ankle.rotation) * Quaternion.LookRotation(
                Vector3.ProjectOnPlane(Camera.main.transform.forward,Vector3.up));
        }
        public void Solve(Calibration c,float dt,Frame hipDelta)
        {
            Frame foot,knee;
            bool tracked = c.Target(right?Role.RightFoot:Role.LeftFoot,out foot);
            bool pole = c.Target(right?Role.RightKnee:Role.LeftKnee,out knee);
            HasPose=tracked || pole;
            bool continued=Active && tracked;
            if (!tracked && !pole) { Active=false; return; }
            if (!tracked) foot = new Frame(Ankle);
            Frame local=c.World.Inverse()*foot;
            Vector3 change=local.P-lastLocal;
            lastLocal=local.P;
            if (!continued) startLocal=local.P;
            MaxTravel=Math.Max(MaxTravel,Vector3.Distance(local.P,startLocal));
            Swing=continued && change.sqrMagnitude<.25f*.25f && dt>.001f ?
                c.World.Q*Vector3.ClampMagnitude(change/dt,10) : Vector3.zero;
            float blend = Active ? 1f-(float)Math.Exp(-45*dt) : 1f;
            smooth = new Frame(Vector3.Lerp(smooth.P,local.P,blend),
                Active ? Quaternion.Slerp(smooth.Q,local.Q,blend) : local.Q);
            Active=tracked;
            Frame filtered=c.World*smooth;
            Vector3 end = filtered.P;
            Quaternion orientation = filtered.Q*SoleOffset;
            Frame upper=hipDelta*new Frame(Thigh);
            Vector3 root=upper.P;
            Vector3 hint = pole ? knee.P : root + orientation*Vector3.forward*.45f;
            Bend = TwoBone.Bend(root,ref end,hint,Upper,Lower);
            Frame inverse=c.World.Inverse();
            Vector3 localKnee=inverse.Q*Bend+inverse.P;
            Vector3 localHip=inverse.Q*root+inverse.P;
            Vector3 kneeDelta=localKnee-lastKnee, hipStep=localHip-lastHip;
            lastKnee=localKnee;
            lastHip=localHip;
            ThighSwing=ShinSwing=Vector3.zero;
            if (continued && dt>.001f && kneeDelta.sqrMagnitude<.04f && hipStep.sqrMagnitude<.04f)
            {
                Vector3 kneeVelocity=c.World.Q*Vector3.ClampMagnitude(kneeDelta/dt,10);
                ThighSwing=kneeVelocity*.8f+c.World.Q*hipStep*(.2f/dt);
                ShinSwing=(Swing+kneeVelocity)*.5f;
            }
            Sole = new Frame(end,orientation);
            Vector3 visualBend=Bend;
            if (tracked && Blocked)
            {
                // Render the resisted foot while preserving the original spring target.
                end+=Vector3.ClampMagnitude(Resistance,.18f);
                visualBend=TwoBone.Bend(root,ref end,hint,Upper,Lower);
            }
            Vector3 thighAxis=hipDelta.Q*(Knee.position-Thigh.position);
            Vector3 calfAxis=hipDelta.Q*(Ankle.position-Knee.position);
            Quaternion thighTurn=Quaternion.FromToRotation(thighAxis,visualBend-root);
            Quaternion kneeTurn=Quaternion.FromToRotation(thighTurn*calfAxis,end-visualBend);
            upperPose=new Frame(root,thighTurn*upper.Q);
            kneePose=new Frame(visualBend,kneeTurn*thighTurn*hipDelta.Q*Knee.rotation);
            anklePose=new Frame(end,filtered.Q);
        }
    }
}
