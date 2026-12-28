using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using Fields=System.Collections.Generic.Dictionary<string,object>;

namespace Shiyi
{
    sealed partial class Desktop
    {
        Updates updates;
        bool validating;
        string health;
        string TrayLabel=>Prefs.Paused?"拾义 · 划词已暂停":updates.Ready?"拾义 · 重启更新":updates.Available?"拾义 · 有新版":"拾义";
        void InitUpdates()
        {
            updates=new Updates(custom,state=>{
                Broadcast("update",state);
                if(tray!=null)tray.Text=TrayLabel;
            });
            SystemEvents.PowerModeChanged+=ResumeUpdates;
        }
        void ResumeUpdates(object sender,PowerModeChangedEventArgs e)
        {
            if(e.Mode==PowerModes.Resume)Later(updates.Due);
        }
        void AddUpdateItems(Action<string,Action> add)
        {
            add(updates.Ready?"重启更新…":updates.Available?"有新版…":"检查更新",()=>{
                Open("options","updates");
                if(!updates.Available)updates.Start(false);
            });
            menu.Items.Add(new ToolStripSeparator());
        }
        object UpdateAction(Fields data)
        {
            switch(data.Str("action"))
            {
                case "check":updates.Start(false);break;
                case "download":updates.Start(true);break;
                case "cancel":updates.Cancel();break;
                case "auto":updates.SetAuto(data.Flag("value"));break;
                case "restart":Later(()=>RequestExit(true));break;
                default:throw new UserNotice("未知更新操作");
            }
            return updates.Snapshot();
        }
        internal async void RequestExit(bool restart)
        {
            if(Exiting||quitting)return;
            Exiting=true;
            try
            {
                if(restart&&!updates.Ready)throw new UserNotice("尚未准备好更新。");
                var views=windows.Where(w=>!w.IsDisposed).ToArray();
                foreach(var view in views)view.Enabled=false;
                var results=await Task.WhenAll(views.Select(w=>w.Inspect()));
                var busy=Array.IndexOf(results,"busy");
                var unsaved=Array.FindIndex(results,r=>r!="");
                if(busy>=0||windows.Any(w=>!views.Contains(w)||w.Generating||w.Exporting))
                {
                    if(busy>=0&&!views[busy].IsDisposed)views[busy].BringUp();
                    throw new UserNotice("还有页面正在处理请求、保存或等待响应。请在完成后重试。");
                }
                bool temp=Prefs.HasKey&&!Prefs.Values.Flag("remember");
                if(unsaved>=0||restart&&temp||!restart&&updates.Running)
                {
                    string text=unsaved>=0?"仍有未发送的内容或未保存的更改。继续会放弃它们。\n":"";
                    if(temp)text+="本次使用的密钥不会保存，下次需要重新输入。\n";
                    if(!restart&&updates.Running)text+="正在进行的检查或下载将停止。\n";
                    if(MessageBox.Show(text+(restart?"继续重启并更新吗？":"继续退出拾义吗？"),"拾义",
                        MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)
                    {
                        if(unsaved>=0&&!views[unsaved].IsDisposed)views[unsaved].BringUp();
                        return;
                    }
                }
                if(restart)updates.Apply();
                ExitThread();
            }
            catch(Exception ex)
            {
                MessageBox.Show(ex is UserNotice?ex.Message:"暂时无法确认所有窗口的状态，请稍后再试。","拾义",MessageBoxButtons.OK,MessageBoxIcon.Information);
            }
            finally
            {
                if(!quitting)foreach(var w in windows.ToArray())if(!w.IsDisposed)w.Enabled=true;
                Exiting=false;
            }
        }
        internal void Loaded(ReaderWindow w)
        {
            if(!validating||w.Page!="library")return;
            using(var signal=EventWaitHandle.OpenExisting(@"Local\Shiyi.Health."+health))signal.Set();
            validating=false;
        }
    }
}
