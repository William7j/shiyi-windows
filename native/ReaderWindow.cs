using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Fields=System.Collections.Generic.Dictionary<string,object>;

namespace Shiyi
{
    sealed class ReaderWindow : Form
    {
        const string Host="shiyi.local";
        readonly WebView2 web;
        readonly Desktop app;
        readonly Dictionary<string,CancellationTokenSource> requests=new Dictionary<string,CancellationTokenSource>();
        internal readonly string Page;
        internal object Seed;
        internal readonly IntPtr ReturnTo;
        internal bool Pinned {get;private set;}
        internal bool Generating=>requests.Count>0;
        bool ready,docked,mini;
        internal bool Exporting { get; private set; }
        internal void FocusView()=>web.Focus();
        internal async Task<string> Inspect()
        {
            if(!ready || Generating || Exporting)return "busy";
            try
            {
                var task=web.CoreWebView2.ExecuteScriptAsync("window.shiyiPending ? window.shiyiPending() : 'busy'");
                if(await Task.WhenAny(task,Task.Delay(2500))!=task)return "busy";
                return Json.Read<string>(await task)??"busy";
            }
            catch{return "busy";}
        }
        Rectangle regular,dragFrom,expanded;
        double dragScale;
        string path;
        internal ReaderWindow(Desktop owner,string page,string suffix,object seed,Selection selection)
        {
            app=owner;Page=page;Seed=seed;
            ReturnTo=selection?.Source.Handle??IntPtr.Zero;
            Icon=owner.Logo;AutoScaleMode=AutoScaleMode.None;
            StartPosition=FormStartPosition.Manual;
            bool panel=page=="panel";
            Text="拾义 · "+(panel?"阅读":page=="library"?"阅读记录":page=="options"?"设置":page=="guide"?"新手教程":"离线练习");
            BackColor=owner.Prefs.Dark?Color.FromArgb(36,33,31):Color.FromArgb(250,248,245);
            var center=selection?.Anchor.Location??Cursor.Position;
            var work=Screen.FromPoint(center).WorkingArea;
            double scale=Win.Scale(center);
            int D(int n)=>Win.Px(n,scale);
            if(panel)
            {
                FormBorderStyle=FormBorderStyle.None;
                ShowInTaskbar=false;
                var anchor=selection?.Anchor??new Rectangle(center,new Size(1,1));
                Size sz=new Size(D(466),D(620));
                Bounds=Placement.Near(anchor,sz,work,D(12),true);
            }
            else
            {
                int w=page=="options"?990:page=="library"?1030:1090;
                int h=page=="guide"?800:page=="practice"?790:810;
                MinimumSize=new Size(Math.Min(work.Width,D(460)),Math.Min(work.Height,D(440)));
                Bounds=Placement.Fit(new Rectangle(work.Left+(work.Width-D(w))/2,work.Top+(work.Height-D(h))/2,D(w),D(h)),work);
            }
            path="https://"+Host+"/"+page+".html"+suffix;
            web=new WebView2{Dock=DockStyle.Fill,DefaultBackgroundColor=BackColor,AllowExternalDrop=false};
            Controls.Add(web);
            Shown+=(sender,args)=>Init();
            FormClosed+=(sender,args)=>{CancelAll();app.WindowClosed(this);};
            DpiChanged+=(sender,args)=>{if(Page=="panel"&&docked&&!mini)BeginInvoke((Action)DockRight);};
        }
        protected override CreateParams CreateParams
        {
            get{var cp=base.CreateParams;if(Page=="panel"){cp.ClassStyle|=0x20000;cp.ExStyle|=0x80;}return cp;}
        }
        static bool Local(string address,string page=null)
        {
            return Uri.TryCreate(address,UriKind.Absolute,out var u) && u.Scheme=="https" && u.Host==Host&&u.IsDefaultPort&&
                u.UserInfo==""&&(page==null||u.AbsolutePath=="/"+page+".html");
        }
        async void Init()
        {
            try
            {
                Win.Style(Handle,app.Prefs.Dark,Page=="panel");
                var environment=await app.Environment();
                if(IsDisposed)return;
                await web.EnsureCoreWebView2Async(environment);
                if(IsDisposed)return;
                var core=web.CoreWebView2;
                core.SetVirtualHostNameToFolderMapping(Host,Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ui"),CoreWebView2HostResourceAccessKind.DenyCors);
                var set=core.Settings;
                set.AreDevToolsEnabled=false;set.IsStatusBarEnabled=false;set.AreHostObjectsAllowed=false;
                set.IsZoomControlEnabled=false;set.IsPinchZoomEnabled=false;set.IsSwipeNavigationEnabled=false;
                set.AreBrowserAcceleratorKeysEnabled=false;set.IsGeneralAutofillEnabled=false;set.IsPasswordAutosaveEnabled=false;
                set.AreDefaultContextMenusEnabled=false;set.AreDefaultScriptDialogsEnabled=false;
                core.NewWindowRequested+=(s,e)=>e.Handled=true;
                core.NavigationStarting+=(s,e)=>{if(!Local(e.Uri,Page))e.Cancel=true;};
                core.FrameNavigationStarting+=(s,e)=>{if(e.Uri!="about:blank"&&!Local(e.Uri,"panel"))e.Cancel=true;};
                core.DownloadStarting+=(s,e)=>e.Cancel=true;
                core.PermissionRequested+=(s,e)=>{e.State=CoreWebView2PermissionState.Deny;};
                core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
                core.WebResourceRequested+=(s,e)=>
                {
                    if(!Local(e.Request.Uri)&&e.Request.Uri!="about:blank"&&!e.Request.Uri.StartsWith("data:image/"))
                        e.Response=environment.CreateWebResourceResponse(new MemoryStream(),403,"Blocked","Content-Type: text/plain");
                };
                core.ProcessFailed+=(s,e)=>
                {
                    if(e.ProcessFailedKind==CoreWebView2ProcessFailedKind.RenderProcessExited||e.ProcessFailedKind==CoreWebView2ProcessFailedKind.BrowserProcessExited)
                    {
                        CancelAll();app.Notify("阅读界面意外关闭。请从托盘重新打开。");SafePost(Close);
                    }
                };
                core.NavigationCompleted+=(s,e)=>
                {
                    if(IsDisposed)return;
                    if(e.IsSuccess){if(Visible)web.Focus();}
                    else if(e.WebErrorStatus!=CoreWebView2WebErrorStatus.OperationCanceled)app.Notify("阅读界面未能载入，请检查程序旁的 ui 目录。");
                };
                core.WebMessageReceived+=Message;
                core.Navigate(path);
            }
            catch(Exception ex)
            {
                if(IsDisposed)return;
                app.Failed(ex);Close();
            }
        }
        internal void BringUp()
        {
            if(Page!="panel"){app.Main.SelectPage(this);return;}
            if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
            if(!Visible)Show();
            Activate();Win.SetForegroundWindow(Handle);
            web.Focus();
        }
        internal void Signal(string type,object value=null)
        {
            if(ready)Post(new{kind="event",type,value});
        }
        internal void RefreshTheme(){if(IsHandleCreated)Win.Style(Handle,app.Prefs.Dark,Page=="panel");}
        void Post(object obj)
        {
            if(IsDisposed||web.IsDisposed)return;
            try
            {
                if(web.CoreWebView2!=null&&Local(web.CoreWebView2.Source,Page))
                    web.CoreWebView2.PostWebMessageAsJson(Json.Encode(obj));
            }
            catch(InvalidOperationException){}
            catch(System.Runtime.InteropServices.COMException){}
        }
        void SafePost(Action work){try{if(!IsDisposed&&IsHandleCreated)BeginInvoke(work);}catch(InvalidOperationException){}}
        internal void CancelAll()
        {
            foreach(var operation in requests.Values.ToArray())operation.Cancel();
        }
        async void Message(object sender,CoreWebView2WebMessageReceivedEventArgs e)
        {
            if(!Local(e.Source,Page)||IsDisposed)return;
            string id="";
            try
            {
                var data=Json.Parse(e.WebMessageAsJson);
                string kind=data.Str("type");
                id=data.Str("id");
                var payload=data.Map("data");
                if(kind=="cancel")
                {
                    if(requests.TryGetValue(id,out var ongoing))ongoing.Cancel();
                    return;
                }
                if(kind=="window")
                {
                    if(Page=="panel")ControlPanel(payload);
                    return;
                }
                if(kind=="close"){if(Page=="panel")SafePost(Close);return;}
                if(id.Length==0||id.Length>80)return;
                if(kind=="ready")ready=true;
                if(app.Exiting && kind!="settings" && kind!="ready" && kind!="save" && kind!="loaded")throw new UserNotice("正在检查退出条件，请稍后再试。");
                object value;
                if(kind=="generate"||kind=="testConnection")
                {
                    bool testing=kind=="testConnection";
                    if((testing?Page!="options":Page!="panel"&&Page!="library")||Generating)
                        throw new UserNotice("当前窗口已有生成任务，请稍后再试。");
                    if(!testing)app.ValidateRevision(payload.Map("config"));
                    var model=ModelRequest.Prepare(app.Prefs,payload,testing);
                    using(var cts=new CancellationTokenSource())
                    {
                        requests.Add(id,cts);
                        try
                        {
                            var token=cts.Token;
                            value=await Task.Run(()=>model.Run(token,(text,stage)=>SafePost(()=>
                            {
                                if(!token.IsCancellationRequested&&requests.ContainsKey(id))Post(new{kind="progress",id,text,stage});
                            })));
                            token.ThrowIfCancellationRequested();
                        }
                        finally{requests.Remove(id);}
                    }
                }
                else if(kind=="export")
                {
                    // File dialogs must be opened after the WebView event has returned.
                    Exporting=true;
                    try{await Task.Yield();if(IsDisposed)return;value=app.Export(this,payload);}
                    finally{Exporting=false;}
                }
                else value=app.Dispatch(this,kind,payload);
                Post(new{kind="reply",id,ok=true,value});
            }
            catch(OperationCanceledException){Post(new{kind="reply",id,ok=false,stopped=true,error="已停止生成。"});}
            catch(UserNotice error){Post(new{kind="reply",id,ok=false,error=error.Message});}
            catch(Exception error)
            {
                var msg=error is UnauthorizedAccessException?"无法写入当前目录，请检查本机目录权限。":
                    error is IOException?"读写失败，请确认文件未被占用且磁盘有可用空间。":"操作未完成，请重试。";
                Post(new{kind="reply",id,ok=false,error=msg});
            }
        }
        void DockRight()
        {
            var work=Screen.FromRectangle(Bounds).WorkingArea;
            int width=Math.Min(work.Width,Math.Max(Win.Px(395,Win.Scale(Location)),regular.Width));
            Bounds=new Rectangle(work.Right-width,work.Top,width,work.Height);
        }
        void ControlPanel(Fields data)
        {
            switch(data.Str("verb"))
            {
                case "close":
                    SafePost(()=>
                    {
                        bool active=Win.GetForegroundWindow()==Handle;
                        Close();
                        if(active&&ReturnTo!=IntPtr.Zero&&Win.IsWindowVisible(ReturnTo))Win.SetForegroundWindow(ReturnTo);
                    });break;
                case "pin":Pinned=data.Flag("value");TopMost=Pinned;break;
                case "mini":
                    mini=data.Flag("value");
                    if(mini)
                    {
                        expanded=Bounds;
                        var scale=Win.Scale(Location);
                        int w=Win.Px(276,scale),h=Win.Px(50,scale);
                        Bounds=Placement.Fit(new Rectangle(docked?Right-w:Left,Top,w,h),Screen.FromRectangle(Bounds).WorkingArea);
                    }
                    else if(docked)DockRight();
                    else Bounds=Placement.Fit(new Rectangle(Location,expanded.Size),Screen.FromRectangle(Bounds).WorkingArea);
                    break;
                case "dock":
                    if(mini)break;
                    docked=data.Flag("value");
                    if(docked){regular=Bounds;DockRight();}
                    else if(!regular.IsEmpty)Bounds=Placement.Fit(regular,Screen.FromRectangle(regular).WorkingArea);
                    break;
                case "move-start":case "resize-start":
                    if(!docked){dragFrom=Bounds;dragScale=Win.Scale(Cursor.Position);}break;
                case "move":case "resize":
                    if(docked||dragFrom.IsEmpty)break;
                    var area=Screen.FromPoint(Cursor.Position).WorkingArea;
                    var box=dragFrom;
                    int x=Win.Px(data.Num("x"),dragScale),y=Win.Px(data.Num("y"),dragScale);
                    if(data.Str("verb")=="move")
                    {
                        box.Offset(x,y);
                        box.X=Placement.Clamp(box.X,area.Left-box.Width+Win.Px(100,dragScale),area.Right-Win.Px(100,dragScale));
                        box.Y=Placement.Clamp(box.Y,area.Top,area.Bottom-Win.Px(48,dragScale));
                        Bounds=box;
                    }
                    else if(!mini)
                    {
                        box.Width=Placement.Clamp(box.Width+x,Win.Px(350,dragScale),area.Right-box.Left);
                        box.Height=Placement.Clamp(box.Height+y,Win.Px(360,dragScale),area.Bottom-box.Top);
                        Bounds=Placement.Fit(box,area);
                    }
                    break;
                case "end":
                    if(!dragFrom.IsEmpty)Bounds=Placement.Fit(Bounds,Screen.FromRectangle(Bounds).WorkingArea);
                    dragFrom=Rectangle.Empty;break;
            }
        }
    }
}
