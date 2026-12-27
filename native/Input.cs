using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Fields=System.Collections.Generic.Dictionary<string,object>;

namespace Shiyi
{
    sealed class InputController:Control
    {
        readonly Preferences prefs;
        readonly SelectionWorker worker=new SelectionWorker();
        readonly Toolbar bar;
        readonly Timer clock=new Timer{Interval=33};
        readonly Stopwatch elapsed=Stopwatch.StartNew();
        long recheckAt,shownAt,lastUp;
        int epoch,registeredId;
        bool pressed,hot,checking,committing;
        Point press,lastPoint,point;
        Source origin,lastChat;
        Point lastChatPoint;
        long lastChatAt;
        IntPtr current;
        Selection visible;
        internal Source Recent {get;private set;}
        internal string Conflict {get;private set;}="";
        internal event Action<Selection,string> Open;
        internal event Action<string> Paste;
        internal event Action<string> Pause;
        internal event Action Options;
        internal event Action<string> Warning;

        internal InputController(Preferences preferences,Icon icon)
        {
            prefs=preferences;
            bar=new Toolbar(prefs,icon,ClickAction);
            var ignored=Handle;
            try{ChangeHotkey(prefs.Hotkey);}catch(UserNotice e){Conflict=e.Message;}
            clock.Tick+=Poll;clock.Start();
        }
        internal static void ParseKey(string shortcut,out uint flags,out uint key)
        {
            var parts=shortcut.Split('+');
            flags=0x4000;key=0;
            if(parts.Length<3||parts.Length>4)throw new UserNotice("快捷键须包含至少两个修饰键和一个字母或数字。");
            foreach(var part in parts.Take(parts.Length-1))
            {
                uint bit=part=="Ctrl"?2u:part=="Shift"?4u:part=="Alt"?1u:0u;
                if(bit==0||(flags&bit)!=0)throw new UserNotice("快捷键修饰键无效。");
                flags|=bit;
            }
            string label=parts.Last();
            if(label.Length!=1||!(label[0]>='A'&&label[0]<='Z'||label[0]>='0'&&label[0]<='9'))throw new UserNotice("请选择快捷键的字母或数字。");
            key=label[0];
        }
        internal void ChangeHotkey(string value)
        {
            int id=registeredId==1?2:1;
            if(!string.IsNullOrEmpty(value))
            {
                ParseKey(value,out uint mask,out uint key);
                if(!Win.RegisterHotKey(Handle,id,mask,key))
                    throw new UserNotice(value+" 已被占用或系统不允许注册，请换一个组合。");
            }
            else id=0;
            if(registeredId!=0)Win.UnregisterHotKey(Handle,registeredId);
            registeredId=id;Conflict="";
        }
        protected override void WndProc(ref Message m)
        {
            if(m.Msg==0x0312&&m.WParam.ToInt32()==registeredId)
            {
                Dismiss();
                var h=Win.GetForegroundWindow();
                var source=Source.Identify(h);
                if(source==null)
                {
                    string cls=Win.Class(h);
                    if(!prefs.Paused&&(cls=="Progman"||cls=="WorkerW"||cls=="Shell_TrayWnd"))Paste?.Invoke("");
                    return;
                }
                if(!prefs.CanRead(source.App,true)){Warning?.Invoke("划词已暂停。可从托盘恢复，或打开粘贴文字解释。");return;}
                var trigger=Cursor.Position;
                if(ChatSelection.Matches(source)&&lastChat!=null&&lastChat.Handle==source.Handle&&lastChat.Pid==source.Pid&&
                    elapsed.ElapsedMilliseconds-lastChatAt<25000&&source.At(lastChatPoint))trigger=lastChatPoint;
                Start(source,trigger,true);
                return;
            }
            base.WndProc(ref m);
        }
        internal void Dismiss()
        {
            epoch++;worker.Cancel();visible=null;checking=committing=false;
            bar.Dismiss();
        }
        // The first poll can land near the end of a short drag. Increase
        // sampling only while a chat window can trigger automatic lookup.
        internal static int PollInterval(Source source,Preferences settings) =>
            source!=null&&ChatSelection.Matches(source)&&settings.ChatBubbles&&
            settings.CanRead(source.App,false)?15:33;

        void Poll(object sender,EventArgs args)
        {
            var foreground=Win.GetForegroundWindow();
            if(foreground!=current)
            {
                Dismiss();current=foreground;origin=null;lastChat=null;
                var candidate=Source.Identify(current);
                clock.Interval=PollInterval(candidate,prefs);
                if(candidate!=null && candidate.App!="explorer.exe")Recent=candidate;
                else if(candidate==null&&current!=IntPtr.Zero)
                {
                    Win.GetWindowThreadProcessId(current,out var pid);
                    if(pid!=Process.GetCurrentProcess().Id&&Win.Class(current)!="Shell_TrayWnd"&&
                       Win.Class(current)!="NotifyIconOverflowWindow"&&Win.Class(current)!="TopLevelWindowForOverflowXamlIsland"&&
                       Win.Class(current)!="#32768")Recent=null;
                }
            }
            bool down=(Win.GetAsyncKeyState(1)&0x8000)!=0;
            long now=elapsed.ElapsedMilliseconds;
            if(down!=pressed)
            {
                pressed=down;
                var pointer=Cursor.Position;
                if(down)
                {
                    origin=null;
                    if(bar.Visible&&bar.Bounds.Contains(pointer))return;
                    Dismiss();
                    lastChat=null;
                    if(prefs.Paused)return;
                    var source=Source.Identify(current);
                    if(source!=null&&source.At(pointer)&&(prefs.CanRead(source.App,false)||
                       ChatSelection.Matches(source)&&prefs.ChatBubbles&&prefs.CanRead(source.App,true))){origin=source;press=pointer;}
                }
                else if(origin!=null)
                {
                    var start=origin;origin=null;
                    bool multi=now-lastUp<=SystemInformation.DoubleClickTime&&Math.Abs(pointer.X-lastPoint.X)<=6&&Math.Abs(pointer.Y-lastPoint.Y)<=6;
                    lastUp=now;lastPoint=pointer;
                    if(start.Active&&start.At(pointer)&&(multi||Math.Abs(pointer.X-press.X)>=3||Math.Abs(pointer.Y-press.Y)>=3))
                    {
                        if(ChatSelection.Matches(start)){lastChat=start;lastChatPoint=pointer;lastChatAt=now;}
                        if(prefs.CanRead(start.App,false))Start(start,pointer,false);
                    }
                }
            }
            if(visible==null)return;
            if(!visible.Source.Active || (!hot&&!visible.Source.At(point)) || (Win.GetAsyncKeyState(27)&0x8000)!=0 ||
               (now-shownAt>28000&&!bar.Bounds.Contains(Cursor.Position)) ||
               !prefs.CanRead(visible.Source.App,hot))
            {
                Dismiss();return;
            }
            if(!down&&!checking&&!committing&&now>=recheckAt)Check(null);
        }
        void Start(Source source,Point pointer,bool isHot)
        {
            if(!prefs.CanRead(source.App,isHot))return;
            Dismiss();hot=isHot;point=pointer;current=source.Handle;Recent=source;
            int stamp=epoch;
            worker.Request(source,point,hot,prefs.AllowEditing(source.App),prefs.Context,prefs.ChatBubbles,false,(hit,why)=>Post(()=>
            {
                if(epoch!=stamp||!source.Active||!prefs.CanRead(source.App,isHot))return;
                if(hit==null){if(isHot&&why!="protected")Paste?.Invoke(why);return;}
                if(!isHot&&(!source.At(pointer)||pressed))return;
                visible=hit;shownAt=elapsed.ElapsedMilliseconds;recheckAt=shownAt+550;
                bar.Present(hit,!hot&&prefs.Mode=="icon");
            }));
        }
        void Check(string action)
        {
            if(visible==null)return;
            var old=visible;
            int stamp=epoch;
            checking=true;
            if(action!=null)committing=true;
            // A keyboard gesture can start with the mouse anywhere (including
            // where the toolbar is about to appear). Recheck the selected text
            // at its verified position, outside our own non-activating surface.
            var target=(hot||old.Inferred)?new Point(old.Anchor.Left+old.Anchor.Width/2,old.Anchor.Top+old.Anchor.Height/2):point;
            worker.Request(old.Source,target,hot,prefs.AllowEditing(old.Source.App),prefs.Context,prefs.ChatBubbles,true,(now,why)=>Post(()=>
            {
                if(epoch!=stamp || action==null&&committing)return;
                checking=false;recheckAt=elapsed.ElapsedMilliseconds+680;
                if(!old.Source.Active||!old.Same(now)||!prefs.CanRead(old.Source.App,hot))
                {
                    Dismiss();
                    if(action!=null&&why!="protected")Warning?.Invoke("选区已移动或内容已变化，请重新划词。");
                    return;
                }
                if(action==null)return;
                Dismiss();Open?.Invoke(now,action);
            }),old);
        }
        void ClickAction(string action)
        {
            if(visible==null||committing)return;
            var source=visible.Source;
            if(!source.Active){Dismiss();return;}
            if(action=="options"){Dismiss();Options?.Invoke();return;}
            if(action=="pause"){Dismiss();Pause?.Invoke(source.App);return;}
            Check(action);
        }
        void Post(Action work)
        {
            try{if(!IsDisposed&&IsHandleCreated)BeginInvoke(work);}catch(InvalidOperationException){}
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing)
            {
                clock.Stop();clock.Dispose();worker.Dispose();bar.Dispose();
                if(registeredId!=0&&IsHandleCreated)Win.UnregisterHotKey(Handle,registeredId);
            }
            base.Dispose(disposing);
        }
    }
}
