using System;
using UnityEngine;
using TMPro;
using StressLevelZero.UI;
using StressLevelZero.UI.Radial;
using Object=UnityEngine.Object;
using Direction=StressLevelZero.UI.Radial.PageItem.Directions;

namespace FEETWORKS
{
    internal enum Command { Calibrate, Stop, Climb, Boots, Left, Right, Mirror, Back, Open, Options, Assist, Hitboxes }

    // Some releases close the wheel on trigger release. In that case the
    // requested page is rendered once on the next activation instead.
    internal sealed class Navigation
    {
        float expires,earliest;
        public bool Showing { get; private set; }
        public void Request(float now) { earliest=now+.15f; expires=now+15; Showing=false; }
        public void Exit() { expires=0; Showing=false; }
        public bool Tick(bool active,float now)
        {
            if (!active) Showing=false;
            if (!active || now<earliest || now>=expires) return false;
            expires=0;
            Showing=true;
            return true;
        }

        public static int Free(int occupied)
        {
            // Prefer a diagonal. Leave cardinal positions for built-in actions.
            for (int i=0;i<8;i++)
            {
                int slot=(i*2+1+i/4)%8;
                if ((occupied & (1<<slot))==0) return slot;
            }
            return -1;
        }
    }

    internal sealed class Wheel : IDisposable
    {
        readonly Navigation nav=new Navigation();
        readonly Settings settings;
        readonly Action<Command> execute;
        PageView view;
        Page home,main,options;
        PageItem entry;
        Command? pending;
        float nextCheck,held;
        bool latched,inOptions;
        static readonly Command[] order={ Command.Calibrate,Command.Climb,Command.Right,
            Command.Boots,Command.Back,Command.Stop,Command.Left,Command.Options };
        static readonly Command[] extra={ Command.Assist,Command.Hitboxes,Command.Back,Command.Mirror };

        public Wheel(Settings config,Action<Command> run)
        {
            settings=config;
            execute=run;
        }
        PageItem Item(string title,int position,Command action)
        {
            // Callbacks enqueue work to avoid changing the page inside Trigger.
            Action callback=()=>pending=action;
            return new PageItem(title,(Direction)position,callback);
        }
        void Attach(PageView current,Page page)
        {
            if (page.items==null) return;
            if (view!=current || home==null || !Same(home,page))
            {
                Detach();
                view=current;
                home=page;
            }
            int occupied=0;
            for (int i=0;i<home.items.Count;i++)
            {
                PageItem item=home.items[i];
                if (item==null) continue;
                if (item.name=="FEETWORKS") return;
                occupied|=1<<(int)item.direction;
            }
            int slot=Navigation.Free(occupied);
            if (slot<0 || home.items.Count>=8) return;
            entry=Item("FEETWORKS",slot,Command.Open);
            home.items.Add(entry);
            Mod.Log("Added FEETWORKS to the radial menu.");
        }
        static bool Same(Page a,Page b)
        {
#if OFFLINE_TEST
            return a==b;
#else
            return a.Pointer==b.Pointer;
#endif
        }
        static string State(bool on) { return on ? "ON" : "OFF"; }
        void Render()
        {
            if (inOptions)
                RenderPage(ref options,extra,new[]{"Kicks "+settings.KickAssist+"x",
                    "Hitboxes "+State(settings.Hitboxes),"Back","Mirror "+State(settings.Mirror)});
            else
                RenderPage(ref main,order,new[]{"Calibrate","Climb "+State(settings.Climb),"R "+settings.Right,
                    "Boots "+State(settings.Slots),"Back","Stop FBT","L "+settings.Left,"Options"});
        }
        void RenderPage(ref Page page,Command[] commands,string[] labels)
        {
            if (page==null)
            {
                page=new Page();
#if !OFFLINE_TEST
                if (page.items==null) page.items=new Il2CppSystem.Collections.Generic.List<PageItem>();
#endif
                for (int i=0;i<commands.Length;i++) page.items.Add(Item(labels[i],8*i/commands.Length,commands[i]));
            }
            else for (int i=0;i<commands.Length;i++) page.items[i].name=labels[i];
            view.Render(page);
        }
        public void Tick(float now)
        {
            var popup=PopUpMenuView.instance;
            if (!popup || !popup.radialPageView) return;
            var current=popup.radialPageView;
            bool active=popup.isActive && current.gameObject.activeInHierarchy;
#if !OFFLINE_TEST
            active=active && current.m_IsActivated;
#endif
            if (view!=current || now>=nextCheck)
            {
                var page=current.GetHomePage();
                if (page==null) return;
                Attach(current,page);
                nextCheck=now+.6f;
            }
            if (!view || home==null) return;
            // Alternative entry if another mod has filled all eight directions.
            if (active && current.controller && current.controller.GetThumbStick())
            {
                if (!latched && (held+=Time.unscaledDeltaTime)>.75f)
                {
                    latched=true;
                    pending=Command.Open;
                }
            }
            else { held=0; latched=false; }

            if (pending.HasValue)
            {
                var command=pending.Value;
                pending=null;
                if (command==Command.Open || command==Command.Options || (command==Command.Back && inOptions))
                {
                    inOptions=command==Command.Options;
                    nav.Request(now);
                    if (command!=Command.Back) execute(command);
                }
                else
                {
                    nav.Exit();
                    if (command!=Command.Back) execute(command);
                    if (active)
                    {
                        if (command==Command.Back || command==Command.Stop || command==Command.Calibrate)
                            view.Render(home);
                        else nav.Request(now);
                    }
                }
            }
            if (nav.Tick(active,now)) Render();
        }
        void Detach()
        {
            nav.Exit();
            pending=null;
            if (view && home!=null && entry!=null) home.items.Remove(entry);
            view=null;
            home=main=options=null;
            inOptions=false;
            entry=null;
        }
        public void Dispose() { Detach(); }
    }

    internal sealed class Notice : IDisposable
    {
        GameObject node;
        TextMeshPro text;
        float until;
        public void Show(string message,float seconds,bool aboveMirror)
        {
            var camera=Camera.main;
            if (!camera) return;
            if (!node)
            {
                node=new GameObject("FEETWORKS feedback");
                text=node.AddComponent<TextMeshPro>();
                text.alignment=TextAlignmentOptions.Center;
                text.fontSize=3;
                text.enableWordWrapping=false;
                text.rectTransform.sizeDelta=new Vector2(32,3);
                text.color=new Color(.65f,1f,.91f,1);
            }
            node.transform.SetParent(camera.transform,false);
            node.transform.localRotation=Quaternion.identity;
            node.transform.localPosition=new Vector3(0,aboveMirror?.33f:-.17f,1.05f);
            node.transform.localScale=Vector3.one*.085f;
            text.text=message;
            node.SetActive(true);
            until=Time.realtimeSinceStartup+seconds;
        }
        public void Tick(float now)
        {
            if (node && node.activeSelf && now>=until) node.SetActive(false);
        }
        public void Dispose() { if (node) Object.Destroy(node); node=null; text=null; }
    }
}
