using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Web.WebView2.Core;
using Fields=System.Collections.Generic.Dictionary<string,object>;

[assembly:AssemblyTitle("拾义")]
[assembly:AssemblyProduct("拾义独立版")]
[assembly:AssemblyVersion("1.2.0.0")]
[assembly:AssemblyFileVersion("1.2.0.0")]
[assembly:AssemblyDescription("Windows 划词阅读、追问与本地回顾")]

namespace Shiyi
{
    static class Program
    {
        [STAThread] static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            ServicePointManager.SecurityProtocol=SecurityProtocolType.SystemDefault;
            ServicePointManager.DefaultConnectionLimit=12;
            var data=System.Environment.GetEnvironmentVariable("SHIYI_PROFILE");
            bool custom=!string.IsNullOrWhiteSpace(data);
            data=custom?Path.GetFullPath(data):Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),"Shiyi","Desktop");
            try
            {
                Directory.CreateDirectory(data);
                if(!(args.Length==2&&args[0]=="--verify-update"&&Guid.TryParseExact(args[1],"N",out _))&&Recovery.Pending())return;
                string identity;
                using(var sha=SHA256.Create())identity=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(data.TrimEnd('\\').ToUpperInvariant()))).Replace("-","").Substring(0,20);
                using(var mutex=new Mutex(true,@"Local\Shiyi.Desktop."+identity,out bool first))
                using(var show=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Shiyi.Show."+identity))
                {
                    if(!first){if(!args.Contains("--background"))show.Set();return;}
                    try
                    {
                        using(var desktop=new Desktop(data,custom,show,args))Application.Run(desktop);
                    }
                    finally{mutex.ReleaseMutex();}
                }
            }
            catch(Exception ex)
            {
                MessageBox.Show(ex is UserNotice?ex.Message:"无法启动拾义。请检查本机数据目录权限和程序文件是否完整。\n"+ex.GetType().Name,"拾义",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
        }
    }

    sealed partial class Desktop:ApplicationContext
    {
        readonly string data;
        readonly bool custom;
        readonly Library library;
        readonly InputController input;
        readonly NotifyIcon tray;
        readonly ContextMenuStrip menu;
        readonly RegisteredWaitHandle wake;
        readonly List<ReaderWindow> windows=new List<ReaderWindow>();
        internal readonly Icon Logo;
        internal readonly Preferences Prefs;
        Task<CoreWebView2Environment> webEnvironment;
        bool quitting;
        internal bool Quitting=>quitting;
        internal bool Exiting {get;private set;}
        Workspace workspace;
        internal Workspace Main=>workspace==null||workspace.IsDisposed?(workspace=new Workspace(this)):workspace;
        long revision;
        const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
        const string StartupName="Shiyi.Desktop";
        internal Desktop(string folder,bool alternate,EventWaitHandle show,string[] args)
        {
            data=folder;custom=alternate;
            if(!File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ui","guide.html")))
                throw new UserNotice("找不到本地界面。请将整个压缩包解压到同一个文件夹，再运行拾义.exe。");
            try{CoreWebView2Environment.GetAvailableBrowserVersionString();}
            catch{throw new UserNotice("本机缺少 Microsoft Edge WebView2 运行时。请按使用说明安装后重试。");}
            Logo=Icon.ExtractAssociatedIcon(Application.ExecutablePath)??SystemIcons.Application;
            Prefs=new Preferences(data);
            library=new Library(data);
            input=new InputController(Prefs,Logo);
            input.Open+=Read;
            input.Paste+=msg=>Paste(msg);
            input.Pause+=ToggleApp;
            input.Options+=()=>Open("options");
            input.Warning+=Notify;
            InitUpdates();
            menu=new ContextMenuStrip{ShowImageMargin=false,Font=new Font("Microsoft YaHei UI",9.5f)};
            BuildMenu();
            menu.Opening+=(s,e)=>{BuildMenu();e.Cancel=false;};
            tray=new NotifyIcon{Text=TrayLabel,Icon=Logo,ContextMenuStrip=menu,Visible=true};
            tray.MouseDoubleClick+=(s,e)=>{if(e.Button==MouseButtons.Left)Open("library");};
            tray.MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left)menu.Show(Cursor.Position);};
            wake=ThreadPool.RegisterWaitForSingleObject(show,(_,timed)=>Later(()=>Open(Prefs.Values.Flag("welcomed")?"library":"guide")),null,-1,false);
            SystemEvents.DisplaySettingsChanged+=ScreensChanged;
            SystemEvents.SessionSwitch+=Session;
            Application.ThreadException+=ThreadError;
            health=args.Length==2&&args[0]=="--verify-update"?args[1]:"";
            validating=Guid.TryParseExact(health,"N",out _);
            Later(()=>
            {
                if(validating)Open("library");
                else if(args.Contains("--updated-failed"))Open("options","updates");
                else if(args.Contains("--paste"))Paste("");
                else if(args.Contains("--settings"))Open("options");
                else if(args.Contains("--history"))Open("library");
                else if(args.Contains("--guide"))Open("guide");
                else if(args.Contains("--practice"))Open("practice");
                else if(!args.Contains("--background"))Open(Prefs.Values.Flag("welcomed")?"library":"guide");
                if(input.Conflict!="")Notify(input.Conflict);
                if(Prefs.KeyUnreadable)Notify("无法用当前 Windows 账户解密密钥，请重新配置。");
            });
        }
        void Later(Action action)
        {
            if(quitting)return;
            try{input.BeginInvoke((Action)(()=>{if(!quitting)action();}));}catch(InvalidOperationException){}
        }
        void ThreadError(object sender,ThreadExceptionEventArgs e)
        {
            if(!quitting)Notify(e.Exception is UserNotice?e.Exception.Message:"操作未完成，请重试。");
        }
        void Session(object sender,SessionSwitchEventArgs e)
        {
            if(e.Reason!=SessionSwitchReason.SessionLock&&e.Reason!=SessionSwitchReason.RemoteDisconnect)return;
            Later(()=>{input.Dismiss();foreach(var w in windows.Where(w=>w.Page=="panel").ToArray())w.Close();});
        }
        void ScreensChanged(object sender,EventArgs e)=>Later(()=>
        {
            input.Dismiss();
            if(workspace!=null&&workspace.WindowState==FormWindowState.Normal)workspace.Bounds=Placement.Fit(workspace.Bounds,Screen.FromRectangle(workspace.Bounds).WorkingArea);
            foreach(var w in windows)if(w.Page=="panel"&&w.WindowState==FormWindowState.Normal)
                w.Bounds=Placement.Fit(w.Bounds,Screen.FromRectangle(w.Bounds).WorkingArea);
        });
        internal Task<CoreWebView2Environment> Environment()
        {
            if(webEnvironment==null||webEnvironment.IsFaulted)
                webEnvironment=CoreWebView2Environment.CreateAsync(null,Path.Combine(data,"WebView"),new CoreWebView2EnvironmentOptions("--disable-background-networking --disable-sync --no-first-run"));
            return webEnvironment;
        }
        internal void Failed(Exception ex)
        {
            Later(()=>MessageBox.Show("无法载入阅读界面。请检查 WebView2 运行时和程序文件。\n"+ex.GetType().Name+" · "+ex.HResult.ToString("X"),"拾义",MessageBoxButtons.OK,MessageBoxIcon.Warning));
        }
        internal void Notify(string text)
        {
            if(!quitting)tray.ShowBalloonTip(2600,"拾义",text,ToolTipIcon.Info);
        }
        void BuildMenu()
        {
            var app=input.Recent?.App;
            var old=menu.Items.Cast<ToolStripItem>().ToArray();
            menu.Items.Clear();
            foreach(var entry in old)entry.Dispose();
            void Add(string title,Action action,bool active=true)
            {
                var item=new ToolStripMenuItem(title.Replace("&","&&")){Enabled=active};
                item.Click+=(s,e)=>Later(action);menu.Items.Add(item);
            }
            Add("阅读记录",()=>Open("library"));
            Add("粘贴文字解释",()=>Paste(""));
            var panel=windows.LastOrDefault(w=>w.Page=="panel");
            if(panel!=null)Add("回到阅读浮窗",()=>panel.BringUp());
            menu.Items.Add(new ToolStripSeparator());
            Add(app==null?"暂停当前应用":(Prefs.Contains("pausedApps",app)?"恢复 ":"暂停 ")+app+" 划词",()=>ToggleApp(app),app!=null);
            Add(Prefs.Paused?"恢复全部划词":"暂停全部划词",()=>Change(new Fields{["paused"]=!Prefs.Paused}));
            menu.Items.Add(new ToolStripSeparator());
            Add("新手教程",()=>Open("guide"));
            Add("离线练习",()=>Open("practice"));
            Add("设置",()=>Open("options"));
            menu.Items.Add(new ToolStripSeparator());
            AddUpdateItems((label,action)=>Add(label,action));
            Add("退出拾义",()=>RequestExit(false));
        }
        void ToggleApp(string app)
        {
            if(string.IsNullOrEmpty(app))return;
            Prefs.TogglePause(app);Changed();
            Notify((Prefs.Contains("pausedApps",app)?"已暂停 ":"已恢复 ")+app+" 的划词。");
        }
        ReaderWindow Open(string page,string section="",object seed=null,Selection selection=null)
        {
            if(Exiting)return null;
            input.Dismiss();
            var window=windows.LastOrDefault(w=>w.Page==page&&!w.IsDisposed);
            if(page=="panel")window=null;
            if(window==null)
            {
                window=new ReaderWindow(this,page,section!=""?"#"+section:"",seed,selection);
                windows.Add(window);
            }
            else if(section!="")window.Signal("section",section);
            window.BringUp();
            return window;
        }
        void Read(Selection hit,string action)
        {
            if(Exiting||!hit.Source.Active)return;
            foreach(var w in windows.Where(w=>w.Page=="panel"&&!w.Pinned&&!w.Generating).ToArray())
            {
                w.Signal("replace");
            }
            var src=new Fields();
            if(Prefs.SaveSource)src["app"]=hit.Source.App;
            var seed=new{term=hit.Text,action,context=hit.Context,source=src,inferred=hit.Inferred,ocr=hit.FromOcr};
            Open("panel","",seed,hit);
        }
        void Paste(string message)
        {
            string section="paste";
            var prior=windows.FirstOrDefault(w=>w.Page=="library");
            if(prior==null)Open("library",section,new{message});
            else{prior.BringUp();prior.Signal("paste",message);}
        }
        internal void WindowClosed(ReaderWindow w)=>windows.Remove(w);
        void Broadcast(string type,object value=null)
        {
            foreach(var w in windows.ToArray())w.Signal(type,value);
        }
        void Changed(bool reviewOnly=false)
        {
            revision++;
            if(workspace!=null&&workspace.IsHandleCreated)Win.Style(workspace.Handle,Prefs.Dark,false);
            input.Dismiss();tray.Text=TrayLabel;
            foreach(var w in windows.ToArray())w.RefreshTheme();
            Broadcast("prefs",new {reviewOnly});
        }
        bool StartupEnabled()
        {
            if(custom)return false;
            using(var key=Registry.CurrentUser.OpenSubKey(RunKey,false))
                return string.Equals(key?.GetValue(StartupName) as string,"\""+Application.ExecutablePath+"\" --background",StringComparison.OrdinalIgnoreCase);
        }
        void Startup(bool enable)
        {
            if(custom)throw new UserNotice("独立测试目录不更改系统的开机启动设置。");
            using(var key=Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if(enable&&key.GetValue(StartupName)!=null&&!StartupEnabled())throw new UserNotice("另一份拾义已设置为开机启动，请先在那里关闭。");
                if(enable)key.SetValue(StartupName,"\""+Application.ExecutablePath+"\" --background",RegistryValueKind.String);
                else if(StartupEnabled())key.DeleteValue(StartupName,false);
            }
        }
        internal void ValidateRevision(Fields config)
        {
            if(config.Num("revision",-1)!=revision)throw new UserNotice("设置刚刚发生变化，请确认后重试。");
        }
        Fields Settings()
        {
            var state=Prefs.Snapshot();
            state["version"]=ReleaseInfo.VersionText;state["update"]=updates.Snapshot();state["hotkeyError"]=input.Conflict;state["revision"]=revision;
            state["startup"]=StartupEnabled();
            state["recentApp"]=input.Recent?.App??"";
            state["profile"]=data;
            return state;
        }
        Fields Change(Fields fields)
        {
            string oldKey=Prefs.Hotkey,priorContext=Prefs.Context;
            bool newHotkey=fields.ContainsKey("hotkey")&&(oldKey!=fields.Str("hotkey")||input.Conflict!="");
            bool wasStartup=StartupEnabled(),changeStartup=fields.ContainsKey("startup")&&wasStartup!=fields.Flag("startup");
            if(newHotkey)input.ChangeHotkey(fields.Str("hotkey"));
            try
            {
                if(changeStartup)Startup(!wasStartup);
                Prefs.Patch(fields);
            }
            catch
            {
                if(newHotkey)input.ChangeHotkey(oldKey);
                if(changeStartup&&!custom)Startup(wasStartup);
                throw;
            }
            Changed(priorContext==Prefs.Context&&fields.Keys.All(k=>k=="review"||k=="size"||k=="theme"||k=="mode"||k=="context"));return Settings();
        }
        internal object Dispatch(ReaderWindow w,string op,Fields data)
        {
            switch(op)
            {
                case "ready":
                    object seed=w.Seed;w.Seed=null;
                    return new{settings=Settings(),seed};
                case "settings":return Settings();
                case "activeView" when custom:return new{visible=w.Visible,focus=w.ContainsFocus,current=workspace?.ActivePage==w};
                case "loaded":Loaded(w);return Settings();
                case "updates" when w.Page=="options":return UpdateAction(data);
                case "openUpdate":Later(()=>Open("options","updates"));return true;
                case "setDirect" when w.Page=="library"||w.Page=="panel":
                    if(!(data.Value("enabled") is bool enabled))throw new UserNotice("请确认发送方式。");
                    return Change(new Fields{["review"]=!enabled});
                case "options":case "history":case "guide":case "practice":
                    string page=op=="history"?"library":op;
                    string section=data.Str("section");
                    if(!new[]{"model","privacy","reading","instructions","windows","updates"}.Contains(section))section="";
                    Later(()=>Open(page,section));return true;
                case "paste":Later(()=>Paste(""));return true;
                case "patch":
                    var changes=data.Map("changes");
                    if(w.Page!="options" && !(w.Page=="guide"&&changes.Keys.All(k=>k=="welcomed"||k=="extensionApps")))
                        throw new UserNotice("请从设置页修改偏好。");
                    return Change(changes);
                case "connection" when w.Page=="options":
                    Prefs.Connection(data.Map("config"),data.Str("key"));Changed();return Settings();
                case "forget" when w.Page=="options":Prefs.Forget();Changed();return Settings();
                case "getKey" when w.Page=="options":
                    Later(()=>Process.Start(new ProcessStartInfo("https://platform.deepseek.com/api_keys"){UseShellExecute=true}));return true;
                case "shortcut" when w.Page=="options":
                    return Shortcut.Create(System.Environment.GetFolderPath(System.Environment.SpecialFolder.DesktopDirectory));
                case "folder" when w.Page=="options":
                    Later(()=>Process.Start(new ProcessStartInfo("explorer.exe","\""+this.data+"\""){UseShellExecute=true}));return true;
                case "catalog" when w.Page=="library":return library.Catalog(data);
                case "note":return library.Get(data.Str("id"));
                case "recent":return library.Recent(data.Num("limit",250));
                case "children":return library.Children(data.Str("id"));
                case "save" when w.Page=="library"||w.Page=="panel":
                    var saved=library.Save(data.Map("note"),data.Str("operation"),Prefs);
                    Broadcast("records",new{id=saved.Str("id"),starred=saved.Flag("starred"),rev=saved.Num("rev")});
                    return saved;
                case "delete" when w.Page=="library":
                    library.Delete(data.Str("id"));Broadcast("records",new{id=data.Str("id"),deleted=true});return true;
                case "clear" when w.Page=="library":
                    library.Clear(data.Flag("keepStars"));Broadcast("records");return true;
                case "copy" when w.Page=="library"||w.Page=="panel"||w.Page=="practice":
                    var body=data.Str("text");
                    if(body.Length>0&&body.Length<=60000){Clipboard.SetText(body);return true;}
                    return false;
                case "testConnection":case "generate":break;
            }
            throw new UserNotice("此窗口不支持该操作。");
        }
        internal int Export(ReaderWindow w,Fields filter)
        {
            if(w.Page!="library")return 0;
            using(var dlg=new SaveFileDialog{Title="导出阅读记录",Filter="Markdown 文件|*.md",AddExtension=true,
                DefaultExt="md",FileName="拾义-"+DateTime.Now.ToString("yyyy-MM-dd")+".md",OverwritePrompt=true,RestoreDirectory=true})
            {
                if(dlg.ShowDialog(workspace)!=DialogResult.OK)return 0;
                if(!dlg.FileName.EndsWith(".md",StringComparison.OrdinalIgnoreCase))throw new UserNotice("请使用 .md 文件名。");
                return library.Export(filter,dlg.FileName);
            }
        }
        protected override void ExitThreadCore()
        {
            if(quitting)return;
            quitting=true;
            SystemEvents.PowerModeChanged-=ResumeUpdates;
            SystemEvents.DisplaySettingsChanged-=ScreensChanged;SystemEvents.SessionSwitch-=Session;
            Application.ThreadException-=ThreadError;
            wake.Unregister(null);
            tray.Visible=false;updates.Dispose();
            foreach(var window in windows.ToArray()){window.CancelAll();window.Dispose();}
            workspace?.Dispose();
            input.Dispose();menu.Dispose();tray.Dispose();library.Dispose();Logo.Dispose();
            base.ExitThreadCore();
        }
    }
}
