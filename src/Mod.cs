using System;
using System.IO;
using System.Collections.Generic;
using MelonLoader;
using UnityEngine;

[assembly: MelonInfo(typeof(FEETWORKS.Mod),"FEETWORKS","0.7.0","FEETWORKS",null)]
[assembly: MelonGame("Stress Level Zero","BONEWORKS")]

namespace FEETWORKS
{
    internal sealed class Settings
    {
        public readonly Dictionary<Role,string> Manual=new Dictionary<Role,string>();
        public bool Climb,Slots;
        public bool Mirror=true;
        public bool Hitboxes;
        public int KickAssist=2;
        public Boot Left,Right;
        const string PathName="UserData/FEETWORKS.ini";
        public void Load()
        {
            Directory.CreateDirectory("UserData");
            const string legacy="UserData/Footwork.ini";
            if (!File.Exists(PathName) && File.Exists(legacy)) File.Copy(legacy,PathName);
            if (!File.Exists(PathName)) { Save(); return; }
            Manual.Clear();
            foreach (string row in File.ReadAllLines(PathName))
            {
                string[] pair=row.Split(new[]{'='},2);
                if (pair.Length!=2 || row.StartsWith("#")) continue;
                string key=pair[0].Trim(), value=pair[1].Trim();
                Role role;
                if (Enum.TryParse(key,true,out role))
                {
                    if (value.Length>0 && value!="auto") Manual[role]=value;
                }
                else switch(key)
                {
                    case "Mirror": Mirror=bool.Parse(value); break;
                    case "Hitboxes": Hitboxes=bool.Parse(value); break;
                    case "KickAssist":
                        int gain;
                        if (int.TryParse(value,out gain) && gain>=1 && gain<=3) KickAssist=gain;
                        break;
                    case "Climb": Climb=bool.Parse(value); break;
                    case "Boots": Slots=bool.Parse(value); break;
                    case "Left": Left=(Boot)Enum.Parse(typeof(Boot),value,true); break;
                    case "Right": Right=(Boot)Enum.Parse(typeof(Boot),value,true); break;
                }
            }
        }
        public void Save()
        {
            using (var file=new StreamWriter(PathName))
            {
                file.WriteLine("# SteamVR serial, auto, or - to ignore a role");
                foreach (Role role in Enum.GetValues(typeof(Role)))
                    file.WriteLine(role+"="+(Manual.ContainsKey(role)?Manual[role]:"auto"));
                file.WriteLine("Mirror="+Mirror);
                file.WriteLine("Hitboxes="+Hitboxes);
                file.WriteLine("KickAssist="+KickAssist);
                file.WriteLine("Climb="+Climb);
                file.WriteLine("Boots="+Slots);
                file.WriteLine("Left="+Left);
                file.WriteLine("Right="+Right);
            }
        }
    }

    public sealed class Mod : MelonMod
    {
        readonly Settings settings=new Settings();
        SteamTracking input;
        Calibration calibration;
        Legs physics;
        Rig rig;
        TrackedSkin skin;
        float startAt,standing,lastGood;
        bool tracking;
        float reportAt;
        int reports;
        Wheel wheel;
        TrackerPreview preview;
        bool previewFailed,mirrorFailed;
        CalibrationMirror mirror;
        float mirrorUntil;
        void HideMirror()
        {
            if (mirror!=null) mirror.Dispose();
            mirror=null;
        }
        void UpdateMirror()
        {
            if (!settings.Mirror || mirrorFailed) { HideMirror(); return; }
            try
            {
                if (startAt>0)
                {
                    if (mirror==null) mirror=new CalibrationMirror();
                    if (preview!=null) preview.Reflect(mirror);
                }
                else if (Time.realtimeSinceStartup>=mirrorUntil) HideMirror();
                if (mirror!=null) mirror.Refresh();
            }
            catch(Exception e)
            {
                HideMirror();
                mirrorFailed=true;
                Log("Mirror unavailable: "+e);
            }
        }
        void HidePreview()
        {
            if (preview!=null) preview.Dispose();
            preview=null;
        }
        readonly Notice notice=new Notice();
        int lastSecond,waitingSecond,initialCount;
        bool lateNotice;
        float retryMenu;
        bool noticeFailed;
        internal static void Log(string message) { MelonLogger.Msg("[FEETWORKS] "+message); }

        public override void OnInitializeMelon()
        {
            try
            {
                UnhollowerRuntimeLib.ClassInjector.RegisterTypeInIl2Cpp<StrikeSensor>();
                settings.Load();
                Log("Use FEETWORKS on the radial menu. F6-F11 shortcuts also available.");
            }
            catch(Exception e) { Log(e.ToString()); }
        }
        void Apply()
        {
            if (physics!=null) physics.Equip(settings.Slots?settings.Left:Boot.None,
                settings.Slots?settings.Right:Boot.None,settings.Climb,settings.KickAssist,settings.Hitboxes);
            Log("Kick assist x"+settings.KickAssist+", hitboxes "+settings.Hitboxes);
            Log("Climb "+settings.Climb+", boots "+settings.Slots+", L "+settings.Left+", R "+settings.Right);
        }
        void Stop()
        {
            HideMirror();
            HidePreview();
            startAt=0;
            tracking=false;
            calibration=null;
            input=null;
            if (skin!=null) skin.Dispose();
            skin=null;
            rig=null;
            var old=physics;
            physics=null;
            if (old!=null) old.Dispose();
        }
        void Feedback(string message,float seconds=2.2f)
        {
            if (noticeFailed) return;
            try { notice.Show(message,seconds,mirror!=null || (startAt>0 && settings.Mirror)); }
            catch(Exception e) { noticeFailed=true; Log("Headset text unavailable: "+e); }
        }
        void Fail(Exception e)
        {
            Stop();
            Log("Stopped. "+e);
            Feedback(e is InvalidOperationException ? e.Message : "Tracking stopped. Check MelonLoader log.",4);
        }
        void ResetScene()
        {
            Stop();
            notice.Dispose();
            noticeFailed=false;
            if (wheel!=null) wheel.Dispose();
            wheel=null;
            retryMenu=0;
        }
        public override void OnSceneWasLoaded(int index,string name) { ResetScene(); }
        public override void OnDeinitializeMelon()
        {
            ResetScene();
        }

        void ReportMotion()
        {
            if (reports>=6 || Time.realtimeSinceStartup<reportAt) return;
            reports++;
            reportAt=Time.realtimeSinceStartup+5;
            if (skin!=null) Log("Tracked renderer slots active: "+skin.Verify());
            Log(string.Format("Foot travel L/R {0:F3}/{1:F3}m, ankle relative to initial floor {2:F3}/{3:F3}m, joystick walk {4}",
                rig.Left.MaxTravel,rig.Right.MaxTravel,rig.Left.VisualY-rig.Floor,
                rig.Right.VisualY-rig.Floor,rig.NativeWalk));
        }

        string Status()
        {
            if (startAt>0) return "Calibrating";
            if (rig==null) return "Tracking off";
            if (!tracking) return "Headset pose lost";
            if (rig.NativeWalk) return "Joystick walk";
            return "Tracking  "+calibration.LiveRoles();
        }

        void Run(Command action)
        {
            switch(action)
            {
                case Command.Open:
                    Feedback("FEETWORKS  /  "+Status()+"\nReopen the wheel if closed");
                    return;
                case Command.Options:
                    Feedback("Options  /  Kick assist "+settings.KickAssist+"x\nReopen the wheel if closed");
                    return;
                case Command.Assist: settings.KickAssist=settings.KickAssist%3+1; break;
                case Command.Hitboxes: settings.Hitboxes=!settings.Hitboxes; break;
                case Command.Mirror:
                    settings.Mirror=!settings.Mirror;
                    settings.Save();
                    if (!settings.Mirror) HideMirror();
                    Feedback("Calibration mirror "+(settings.Mirror?"ON":"OFF"));
                    return;
                case Command.Stop:
                    Stop();
                    Log("Stopped");
                    Feedback("Tracking off");
                    return;
                case Command.Calibrate:
                    Stop();
                    settings.Load();
                    startAt=Time.realtimeSinceStartup+(settings.Mirror?8:4);
                    lastSecond=waitingSecond=0;
                    lateNotice=previewFailed=mirrorFailed=false;
                    Log("Calibration started. Mirror "+settings.Mirror);
                    return;
                case Command.Climb: settings.Climb=!settings.Climb; break;
                case Command.Boots: settings.Slots=!settings.Slots; break;
                case Command.Left: settings.Left=(Boot)(((int)settings.Left+1)%4); break;
                case Command.Right: settings.Right=(Boot)(((int)settings.Right+1)%4); break;
                default: return;
            }
            settings.Save();
            Apply();
            Feedback(action==Command.Assist ? "Kick assist "+settings.KickAssist+"x" :
                action==Command.Hitboxes ? (settings.Hitboxes ?
                "Yellow contact   /   Pink attack\nGreen HP loss" : "Hitboxes OFF") :
                action==Command.Climb ? "Climbing "+(settings.Climb?"ON":"OFF") :
                "Boots "+(settings.Slots?"ON":"OFF")+"  /  L "+settings.Left+"  R "+settings.Right);
        }
        void Execute(Command action)
        {
            try { Run(action); }
            catch(Exception e) { Fail(e); }
        }
        public override void OnUpdate()
        {
            float now=Time.realtimeSinceStartup;
            try
            {
                if (now>=retryMenu)
                {
                    if (wheel==null) wheel=new Wheel(settings,Execute);
                    wheel.Tick(now);
                }
            }
            catch(Exception e)
            {
                // UI initialization can lag a level load. Keep tracking independent.
                retryMenu=now+5;
                Log("Radial menu unavailable: "+e);
            }
            if (Input.GetKeyDown(KeyCode.F7)) Execute(Command.Stop);
            else if (Input.GetKeyDown(KeyCode.F6)) Execute(Command.Calibrate);
            else if (Input.GetKeyDown(KeyCode.F8)) Execute(Command.Climb);
            else if (Input.GetKeyDown(KeyCode.F9)) Execute(Command.Boots);
            else if (Input.GetKeyDown(KeyCode.F10)) Execute(Command.Left);
            else if (Input.GetKeyDown(KeyCode.F11)) Execute(Command.Right);
            notice.Tick(now);
            int seconds=(int)Math.Ceiling(startAt-now);
            if (seconds>0 && seconds!=lastSecond)
            {
                lastSecond=seconds;
                Feedback(seconds>4 ? "Check tracker positions   "+seconds : "Stand straight, feet apart\nLook forward   "+seconds,1.1f);
            }
        }
        public override void OnLateUpdate()
        {
            try
            {
                if (startAt>0)
                {
                    if (input==null) input=new SteamTracking();
                    bool headValid=input.Poll();
                    float elapsed=Time.realtimeSinceStartup-startAt;
                    if (!previewFailed)
                    {
                        try
                        {
                            if (preview==null) preview=new TrackerPreview();
                            preview.Update(input,settings.Manual);
                        }
                        catch(Exception e)
                        {
                            HidePreview();
                            previewFailed=true;
                            Log("Tracker preview unavailable: "+e);
                        }
                    }
                    UpdateMirror();
                    if (elapsed<0) return;
                    if (!headValid) throw new InvalidOperationException("No valid standing HMD pose.");
                    if (SteamTracking.Waiting(input.Connected,input.Devices.Count,elapsed))
                    {
                        int remaining=(int)Math.Ceiling(10-elapsed);
                        if (remaining!=waitingSecond)
                        {
                            waitingSecond=remaining;
                            Feedback("Keep still  /  "+input.Devices.Count+" of "+input.Connected+
                                " trackers visible\nWaiting for tracking   "+remaining,1.1f);
                        }
                        return;
                    }
                    startAt=0;
                    if (mirror!=null) mirror.ClearDots();
                    mirrorUntil=Time.realtimeSinceStartup+5;
                    HidePreview();
                    initialCount=input.Devices.Count;
                    rig=new Rig();
                    foreach (var item in input.Devices)
                        Log(string.Format("Device {0} at ({1:F3},{2:F3},{3:F3})",
                            item.Key,item.Value.P.x,item.Value.P.y,item.Value.P.z));
                    reports=0;
                    reportAt=Time.realtimeSinceStartup+2;
                    standing=input.Head.P.y;
                    calibration=new Calibration(input,rig,settings.Manual);
                    physics=new Legs(rig);
                    try { skin=new TrackedSkin(rig); }
                    catch(Exception e) { Log("Skin binding failed: "+e); }
                    Feedback("Calibrated  "+calibration.LiveRoles());
                    Apply();
                }
                if (rig==null) return;
                if (!rig.Root || !rig.Pelvis || !rig.Eyes || !rig.Root.gameObject.activeInHierarchy)
                { Stop(); return; }
                if (mirror!=null && Time.realtimeSinceStartup>=mirrorUntil) HideMirror();
                tracking=input.Poll();
                if (!tracking)
                {
                    if (skin!=null) skin.Capture(Region.Native);
                    physics.Pause();
                    return;
                }
                if (!lateNotice && input.Devices.Count>initialCount)
                {
                    lateNotice=true;
                    Feedback("More trackers visible\nCalibrate again to include them",4);
                }
                lastGood=Time.realtimeSinceStartup;
                calibration.Align(rig);
                rig.Solve(calibration,Time.unscaledDeltaTime);
                if (skin!=null) skin.Capture(rig.Driven);
                if (mirror!=null) UpdateMirror();
                ReportMotion();
            }
            catch(Exception e) { Fail(e); }
        }
        public override void OnFixedUpdate()
        {
            if (!tracking) return;
            try
            {
                if (Time.realtimeSinceStartup-lastGood>.15f) { physics.Pause(); return; }
                physics.Step(settings.Climb,input.Head.P.y-standing);
            }
            catch(Exception e) { Fail(e); }
        }
    }
}
