using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace Shiyi
{
    internal static class Recovery
    {
        internal static bool Pending()
        {
            var dir=AppDomain.CurrentDomain.BaseDirectory;
            var cache=ReleaseInfo.Cache(dir);
            var journal=Path.Combine(cache,"pending.txt");
            using(var mutex=new Mutex(false,@"Local\Shiyi.Apply."+Path.GetFileName(cache)))
            {
                bool owned=false;
                try{owned=mutex.WaitOne(0);}catch(AbandonedMutexException){owned=true;}
                if(!owned)return true;
                mutex.ReleaseMutex();
            }
            if(!File.Exists(journal))return false;
            var helper=Path.Combine(cache,"Apply.exe");
            if(!File.Exists(helper))throw new UserNotice("上次更新未完成，请用安装包修复。");
            Process.Start(new ProcessStartInfo(helper,"recover "+Process.GetCurrentProcess().Id+" \""+dir.TrimEnd('\\')+"\"")
                {UseShellExecute=false,WorkingDirectory=cache,CreateNoWindow=true});
            return true;
        }
    }
}
