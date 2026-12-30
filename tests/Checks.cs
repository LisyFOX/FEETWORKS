using UnityEngine;
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Collections.Generic;
namespace FEETWORKS
{
    static class Checks
    {
        static int count;
        static void Check(bool success,string label)
        {
            if (!success) throw new Exception(label);
            count++;
        }
        static void CombatChecks()
        {
            var motion=Vector3.forward*.6f;
            float gentle=Strike.ImpactSpeed(motion,Vector3.forward,.55f,1);
            float boosted=Strike.ImpactSpeed(motion,Vector3.forward,.55f,2);
            Check(Strike.Damage(gentle,Boot.None)==0,"unassisted gentle motion");
            Check(Strike.Damage(boosted,Boot.None)>0 && boosted==1.2f,"assisted gentle motion");
            Check(Strike.Damage(Strike.ImpactSpeed(motion,Vector3.forward,.55f,3),Boot.None)>
                Strike.Damage(boosted,Boot.None),"third setting increases damage");
            for (int gain=1;gain<=3;gain++)
            {
                Check(Strike.ImpactSpeed(Vector3.zero,Vector3.forward,5,gain)==0,"no resting kick");
                Check(Strike.ImpactSpeed(motion,Vector3.forward,0,gain)==0,"no stationary contact");
                Check(Strike.ImpactSpeed(motion,Vector3.back,1,gain)==0,"no pullback hit");
                Check(Strike.ImpactSpeed(motion,Vector3.left,1,gain)==0,"no sliding hit");
                Check(Strike.ImpactSpeed(Vector3.forward*.3f,Vector3.forward,1,gain)==0,"reject drift");
                Check(Strike.Damage(Strike.ImpactSpeed(Vector3.forward*9,Vector3.forward,4,gain),
                    Boot.Spikes)==75,"assisted cap");
            }
            var signal=new ImpactSignal();
            signal.Contact(1);
            Check(signal.Read(1.05f)==Indicator.Contact,"passive contact visible");
            signal.Attack(1.06f,false);
            signal.Contact(1.07f);
            Check(signal.Read(1.08f)==Indicator.Attack,"dispatch without HP confirmation");
            signal.Attack(1.32f,true);
            signal.Contact(1.35f);
            Check(signal.Read(1.5f)==Indicator.Damage,"show confirmation over contact");
            Check(signal.Read(2)==Indicator.Idle,"hit flash expires");
            signal.Attack(3,true);
            signal.Reset();
            Check(signal.Read(3)==Indicator.Idle,"clear hits on pose loss");
        }
        static void GeometryChecks()
        {
            foreach (Boot kind in Enum.GetValues(typeof(Boot)))
            {
                var geo=new BootGeometry(kind);
                Vector3 low=geo.Center-geo.Size*.5f,high=geo.Center+geo.Size*.5f;
                Check(Math.Abs(low.y+.045f)<.00001f && Math.Abs(low.z+.1275f)<.00001f,"sole and heel");
                Check(Math.Abs(geo.Toe-(kind==Boot.Spikes?.19f:.1275f))<.00001f,"toe reach");
                Check(Math.Abs(high.y-(kind==Boot.DeadWeight?.1105f:kind==Boot.Spring?.1205f:.045f))<.00001f,"boot top");
                Check(Math.Abs(geo.Size.x-(kind==Boot.DeadWeight?.15f:.112f))<.00001f,"boot width");
                var wire=Hitboxes.Box(geo.Center,geo.Size);
                var edges=new HashSet<int>();
                int last=-1;
                foreach (var point in wire)
                {
                    int corner=0;
                    for (int i=0;i<3;i++)
                    {
                        if (Math.Abs(point[i]-high[i])<.00001f) corner|=1<<i;
                        else Check(Math.Abs(point[i]-low[i])<.00001f,"corner on collider");
                    }
                    if (last>=0)
                    {
                        int flip=last^corner;
                        Check(flip==1 || flip==2 || flip==4,"no diagonal through boot");
                        edges.Add(Math.Min(last,corner)*8+Math.Max(last,corner));
                    }
                    last=corner;
                }
                Check(edges.Count==12,"all box edges");
            }
            var center=Vector3.up*.03f;
            var capsule=Hitboxes.Capsule(center,.055f,.45f);
            foreach (var point in capsule)
            {
                Vector3 p=point-center;
                p.y-=Math.Max(-.17f,Math.Min(.17f,p.y));
                Check(Math.Abs(p.magnitude-.055f)<.00001f,"wire on capsule");
            }
        }
        static void SettingsChecks()
        {
            string original=Environment.CurrentDirectory;
            string temp=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());
            try
            {
                Directory.CreateDirectory(temp);
                Environment.CurrentDirectory=temp;
                Directory.CreateDirectory("UserData");
                File.WriteAllText("UserData/Footwork.ini","Waist=example\nClimb=True\nBoots=True\nLeft=DeadWeight\n");
                var legacy=new Settings();
                legacy.Load();
                Check(File.Exists("UserData/FEETWORKS.ini") && File.Exists("UserData/Footwork.ini"),"copy previous settings once");
                Check(legacy.KickAssist==2 && !legacy.Hitboxes && legacy.Left==Boot.DeadWeight,"upgrade defaults");
                legacy.KickAssist=3;
                legacy.Hitboxes=true;
                legacy.Save();
                var reloaded=new Settings();
                reloaded.Load();
                Check(reloaded.KickAssist==3 && reloaded.Hitboxes && reloaded.Slots &&
                    reloaded.Climb && reloaded.Manual[Role.Waist]=="example","persist options");
                File.AppendAllText("UserData/FEETWORKS.ini","KickAssist=0\nKickAssist=500\nKickAssist=bad\n");
                reloaded.Load();
                Check(reloaded.KickAssist==3,"ignore invalid multipliers");
            }
            finally
            {
                Environment.CurrentDirectory=original;
                if (Directory.Exists(temp)) Directory.Delete(temp,true);
            }
        }
        static void Main()
        {
            SettingsChecks();
            GeometryChecks();
            CombatChecks();
            Check(Marshal.SizeOf(typeof(SteamTracking.Pose))==80,"OpenVR pose stride");
            Check(new SteamTracking.Pose {m11=1}.Position.z==-1,"handedness");
            var d=new Dictionary<string,Frame>();
            var manual=new Dictionary<Role,string>();
            Vector3 head=Vector3.up*1.7f;
            d["left"]=new Frame(new Vector3(-.2f,.12f,0),Quaternion.identity);
            d["right"]=new Frame(new Vector3(.2f,.12f,0),Quaternion.identity);
            d["waist"]=new Frame(Vector3.up,Quaternion.identity);
            d["kneeL"]=new Frame(new Vector3(-.2f,.55f,0),Quaternion.identity);
            d["kneeR"]=new Frame(new Vector3(.2f,.55f,0),Quaternion.identity);
            var map=new Mapping(d,head,Vector3.right,manual).Bound;
            Check(map.Count==5 && map[Role.RightKnee]=="kneeR" && map[Role.LeftFoot]=="left","5 roles");
            d.Remove("kneeR"); d.Remove("kneeL");
            Check(new Mapping(d,head,Vector3.right,manual).Bound.Count==3,"3 roles");
            d.Remove("waist");
            Check(new Mapping(d,head,Vector3.left,manual).Bound[Role.LeftFoot]=="right","rotated stance");
            manual[Role.RightFoot]="-";
            manual[Role.LeftFoot]="right";
            map=new Mapping(d,head,Vector3.right,manual).Bound;
            Check(map.Count==1 && map[Role.LeftFoot]=="right","manual role");
            manual[Role.RightFoot]="right";
            try { new Mapping(d,head,Vector3.right,manual); throw new Exception("duplicate serial accepted"); }
            catch(ArgumentException) { count++; }
            Check(Math.Abs(HeightModel.Meters(176,3)-1.76f)<.0001f,"configured height");
            Check(Math.Abs(HeightModel.Meters(15,1)-.15f)<.0001f,"floor in cm");
            Check(Math.Abs(HeightModel.Meters(-.15f,1)+.15f)<.0001f,"signed floor in metres");
            Check(Math.Abs(HeightModel.Scale(1.50f,.15f,1.65f,1)-1)<.0001f,"positive floor compensation");
            Check(Math.Abs(HeightModel.Scale(1.8f,.15f,1.65f,1)-1)<.0001f,"opposite origin");
            Check(Math.Abs(HeightModel.Scale(1.65f,.15f,1.65f,1)-1)<.0001f,"already corrected floor");
            float rise=HeightModel.StandingRise(.92f,.01f);
            var standing=new Vector3(.1f,-rise,0);
            var bent=TwoBone.Bend(Vector3.zero,ref standing,Vector3.forward,.46f,.46f);
            Check(bent.z<.07f && bent.z>0,"neutral knees nearly straight");
            var lifted=standing+Vector3.up*.27f;
            var liftedKnee=TwoBone.Bend(Vector3.zero,ref lifted,Vector3.forward,.46f,.46f);
            Check(liftedKnee.z>bent.z && Math.Abs(lifted.y-standing.y-.27f)<.0001f,"lift reaches ankle and knee");
            Check(Support.BlockedMotion(Vector3.down*.15f,Vector3.up).sqrMagnitude==0,"lift off immediately");
            Check(Support.BlockedMotion(Vector3.forward*.2f,Vector3.up).sqrMagnitude==0,"no lateral foot lock");
            Check(Support.BlockedMotion(Vector3.up*.03f,Vector3.up).y>.029f,"surface blocks penetration");
            Check(SteamTracking.Waiting(3,2,4.27f),"wait for left tracker");
            Check(!SteamTracking.Waiting(3,3,4.28f),"recovered tracker");
            Check(!SteamTracking.Waiting(2,2,0),"two tracker setup");
            Check(!SteamTracking.Waiting(3,2,10),"bounded wait for hidden trackers");
            d.Clear(); manual.Clear();
            d["left"]=new Frame(new Vector3(-.2f,-.09f,0),Quaternion.identity);
            Check(new Mapping(d,Vector3.up*1.451f,Vector3.right,manual,.15f).Bound[Role.LeftFoot]=="left","foot below raw floor");
            var origin=new Frame(new Vector3(1,.15f,3),Quaternion.identity);
            var device=TrackerSpace.Device(origin,new Frame(new Vector3(-.25f,.2f,0),Quaternion.identity),1.1f);
            Check((device.P-new Vector3(.725f,.37f,3)).sqrMagnitude<.000001f,"preview world scale and origin");
            Check(TrackerPreview.Tint(Role.LeftFoot).b>TrackerPreview.Tint(Role.RightFoot).b,"left cyan");
            Check(TrackerPreview.Tint(Role.RightFoot).r>TrackerPreview.Tint(Role.LeftFoot).r,"right orange");
            Check(TrackerPreview.Tint(Role.Waist).g>TrackerPreview.Tint(Role.Waist).r,"green waist");
            Check(TrackerPreview.Tint(null).r==1 && TrackerPreview.Tint(null).b==1,"unassigned white");
            Check(TrackerPreview.Diameter(Role.LeftKnee)<TrackerPreview.Diameter(Role.LeftFoot),"knee marker size");
            var reflected=Vector3.Scale(CalibrationMirror.DisplayScale,new Vector3(-.3f,.6f,.2f));
            Check(reflected.x<0 && reflected.y>0 && reflected.z<0,"reflect depth while preserving side and height");
            var random=new System.Random(823500);
            for (int i=0;i<500;i++)
            {
                var end=new Vector3((float)random.NextDouble(),-.5f,(float)random.NextDouble());
                if (i==0) end=Vector3.zero;
                Vector3 knee=TwoBone.Bend(Vector3.zero,ref end,Vector3.forward,.48f,.42f);
                Check(Math.Abs(knee.magnitude-.48f)<.0001f && Math.Abs((end-knee).magnitude-.42f)<.0001f,"leg lengths");
            }
            Check(Support.Reaction(Vector3.up,Vector3.forward,1).sqrMagnitude==0,"no wall cling");
            Check(Support.Reaction(Vector3.down,Vector3.up,1).sqrMagnitude==0,"no pulling");
            var f=Support.Reaction(new Vector3(0,1,.05f),Vector3.forward,.8f);
            Check(f.y>0 && f.y<=.8f*f.z+.00001f && f.z<=14,"friction cone");
            Check(Strike.Damage(1,Boot.Spikes)==0,"passive contact");
            Check(Strike.Damage(3,Boot.None)>0 && Strike.Damage(3,Boot.Spikes)>Strike.Damage(3,Boot.None),"bare kick and spikes");
            Check(Strike.Damage(6,Boot.DeadWeight)>Strike.Damage(6,Boot.None) && Strike.Damage(100,Boot.None)==75,"weight and cap");
            for (int mask=0;mask<=255;mask++)
            {
                int slot=Navigation.Free(mask);
                Check(mask==255 ? slot==-1 : slot>=0 && slot<8 && (mask&(1<<slot))==0,"wheel slot "+mask);
            }
            var walk=new Walking();
            Check(!walk.Update(true,0,.24f,0,.01f),"no joystick");
            Check(!walk.Update(false,1,.24f,0,.01f),"missing tracker");
            Check(!walk.Update(true,.8f,.55f,0,.01f),"wide stance");
            Check(!walk.Update(true,.8f,.22f,.13f,.01f),"one foot up");
            Check(walk.Update(true,.7f,.32f,.03f,.01f),"native walk");
            Check(walk.Update(true,.19f,.43f,.065f,.01f),"stable boundary");
            Check(!walk.Update(true,.9f,.28f,.12f,.01f),"lift resumes tracking");
            Check(walk.Update(true,.7f,.34f,.03f,.01f),"reenter native walk");
            Check(walk.Update(true,0,.34f,.03f,.04f),"ignore brief center crossing");
            Check(!walk.Update(true,0,.34f,.03f,.1f),"stick released");
            var history=new SwingHistory();
            history.Observe(Vector3.forward*3,2);
            history.Observe(Vector3.zero,2.04f);
            Check(Strike.ImpactSpeed(history.Recent(2.06f),Vector3.forward,.8f)>2,"impact after swing");
            Check(Strike.ImpactSpeed(history.Recent(2.06f),Vector3.back,4)==0,"receding contact");
            Check(Strike.ImpactSpeed(history.Recent(2.06f),Vector3.forward,0)==0,"stationary contact");
            Check(Strike.ImpactSpeed(history.Recent(2.1f),Vector3.forward,6)==0,"expired swing");
            history.Observe(Vector3.forward*3,3);
            history.Observe(Vector3.back*2,3.01f);
            Check(history.Recent(3.02f).z<0,"reversal");
            history.Reset();
            Check(history.Recent(3.03f).sqrMagnitude==0,"reset after native walk");
            var navigation=new Navigation();
            navigation.Request(10);
            Check(!navigation.Tick(true,10.05f),"avoid trigger release frame");
            Check(!navigation.Tick(false,11),"wait for reopened wheel");
            Check(navigation.Tick(true,12) && navigation.Showing,"enter settings");
            Check(!navigation.Tick(true,13),"only render once");
            navigation.Tick(false,14);
            Check(!navigation.Showing && !navigation.Tick(true,15),"return to home");
            navigation.Request(20);
            Check(!navigation.Tick(true,36),"expire old requests");
            navigation.Request(40);
            navigation.Exit();
            Check(!navigation.Tick(true,41),"cancel pending menu");
            Console.WriteLine(count+" checks passed");
        }
    }
}
