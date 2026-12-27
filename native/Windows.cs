using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Shiyi
{
    static class Win
    {
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] internal static extern IntPtr GetAncestor(IntPtr hwnd,uint mode);
        [DllImport("user32.dll")] internal static extern IntPtr WindowFromPoint(Point pt);
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd,StringBuilder name,int size);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Rect rect);
        [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] internal static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] internal static extern IntPtr MonitorFromPoint(Point pt,uint fallback);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor,int type,out uint x,out uint y);
        [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll",SetLastError=true)] internal static extern bool RegisterHotKey(IntPtr handle,int id,uint mask,uint vk);
        [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr handle,int id);
        [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int cx,int cy,uint flags);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int attribute,ref int value,int size);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint flags,bool inherit,int id);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process,int flags,StringBuilder path,ref int size);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        [StructLayout(LayoutKind.Sequential)] struct Rect { internal int Left,Top,Right,Bottom; }
        internal static IntPtr Root(IntPtr h) => h==IntPtr.Zero ? h : GetAncestor(h,2);
        internal static string Class(IntPtr h)
        {
            var b=new StringBuilder(256);
            return GetClassName(h,b,b.Capacity)>0?b.ToString():"";
        }
        internal static string ImageName(int pid)
        {
            var process=OpenProcess(0x1000,false,pid);
            if (process==IntPtr.Zero) return "";
            try
            {
                var size=32768;
                var path=new StringBuilder(size);
                if (!QueryFullProcessImageName(process,0,path,ref size)) return "";
                return Path.GetFileName(path.ToString()).ToLowerInvariant();
            }
            finally {CloseHandle(process);}
        }
        internal static Rectangle Bounds(IntPtr h) =>
            GetWindowRect(h,out var r) ? Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom) : Rectangle.Empty;
        internal static double Scale(Point p)
        {
            return GetDpiForMonitor(MonitorFromPoint(p,2),0,out uint dpi,out _)==0 && dpi>0 ? dpi/96d : 1d;
        }
        internal static int Px(int x,double scale) => (int)Math.Round(x*scale);
        internal static void Style(IntPtr h,bool dark,bool rounded)
        {
            int night=dark?1:0, radius=rounded?2:0;
            DwmSetWindowAttribute(h,20,ref night,sizeof(int));
            DwmSetWindowAttribute(h,33,ref radius,sizeof(int));
        }
    }

    sealed class Source
    {
        static readonly int OwnId=Process.GetCurrentProcess().Id;
        static readonly Regex Deny=new Regex(
            @"^(?:sm(?:\d{1,3}(?:[a-z_-]\w*)?)?\.exe$|supermemo|smwin|smassistan|排版助手|1password|keepass|bitwarden|lastpass|dashlane|nordpass|enpass|passwordsafe|passbolt|keeperpassword|proton.?pass|roboform|sticky.?password|kaspersky.?password|safeincloud|password.?manager|credentialuibroker|credwiz|logonui|consent\.exe|lockapp\.exe|windowssecurity|securityhealth|msedgewebview2\.exe|拾义\.exe)",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        internal readonly IntPtr Handle;
        internal readonly int Pid;
        internal readonly string App;
        internal Source(IntPtr handle,int pid,string app){Handle=handle;Pid=pid;App=app;}
        internal static bool Protected(string name,string cls) =>
            string.IsNullOrWhiteSpace(name) || Deny.IsMatch(name) ||
            cls=="TElWind" || cls=="Shell_TrayWnd" || cls=="Shell_SecondaryTrayWnd" ||
            cls=="Progman" || cls=="WorkerW" || cls=="#32768" || cls=="Credential Dialog Xaml Host";
        internal static Source Identify(IntPtr h)
        {
            if (h==IntPtr.Zero || Win.Root(h)!=h || !Win.IsWindowVisible(h) || Win.IsIconic(h)) return null;
            Win.GetWindowThreadProcessId(h,out int pid);
            if (pid<=0 || pid==OwnId) return null;
            string app=Win.ImageName(pid);
            if (Protected(app,Win.Class(h))) return null;
            return new Source(h,pid,app);
        }
        internal bool Active
        {
            get
            {
                if(Handle!=Win.GetForegroundWindow() || !Win.IsWindowVisible(Handle)||Win.IsIconic(Handle))return false;
                Win.GetWindowThreadProcessId(Handle,out var pid);
                return pid==Pid;
            }
        }
        internal bool At(Point p) => Win.Root(Win.WindowFromPoint(p))==Handle;
    }

    // Coordinates are physical pixels throughout the native host, including negative monitor origins.
    static class Placement
    {
        internal static int Clamp(int n,int min,int max) => Math.Max(min,Math.Min(n,max));
        internal static Rectangle Fit(Rectangle r,Rectangle work)
        {
            int w=Math.Min(work.Width,r.Width),h=Math.Min(work.Height,r.Height);
            return new Rectangle(Clamp(r.X,work.Left,work.Right-w),Clamp(r.Y,work.Top,work.Bottom-h),w,h);
        }
        internal static Rectangle Near(Rectangle anchor, Size size,Rectangle work,int gap,bool reading)
        {
            int x=anchor.Right-size.Width/2, y=anchor.Top-size.Height-gap;
            if(y<work.Top) y=anchor.Bottom+gap;
            if(reading)
            {
                if(anchor.Right+gap+size.Width<=work.Right){x=anchor.Right+gap;y=anchor.Top-gap;}
                else if(anchor.Left-gap-size.Width>=work.Left){x=anchor.Left-size.Width-gap;y=anchor.Top-gap;}
                else if(y+size.Height>work.Bottom && anchor.Top-work.Top>work.Bottom-anchor.Bottom)y=anchor.Top-gap-size.Height;
            }
            return Fit(new Rectangle(x,y,size.Width,size.Height),work);
        }
    }
}
