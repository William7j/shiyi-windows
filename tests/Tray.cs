using System;
using System.Diagnostics;
using System.Text;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;
using Interop.UIAutomationClient;
using Shiyi;
using static Interop.UIAutomationClient.UIA_PropertyIds;
class TrayTest
{
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls,string name);
    static readonly string[] ShellClasses={"Shell_TrayWnd","TopLevelWindowForOverflowXamlIsland","NotifyIconOverflowWindow"};
    [MTAThread] static int Main(string[] args)
    {
        Console.OutputEncoding=new UTF8Encoding(false);
        if(args[0]=="exclusion")
        {
            // Read process name & window class only. Never access the collection or interact with study controls.
            var list=Process.GetProcessesByName("sm20").Where(p=>p.MainWindowHandle!=IntPtr.Zero).ToArray();
            if(list.Length==0)return 4;
            foreach(var p in list)
            {
                Console.WriteLine("sm20.exe class="+Win.Class(p.MainWindowHandle)+" excluded="+(Source.Identify(p.MainWindowHandle)==null));
                if(Source.Identify(p.MainWindowHandle)!=null)return 3;
            }
            return 0;
        }
        IUIAutomation a=new CUIAutomation8();
        var shell=args[0]=="tray";
        var handles=shell?ShellClasses.Select(c=>FindWindow(c,null)):args.Skip(1).Select(x=>new IntPtr(long.Parse(x)));
        foreach(var h in handles)
        {
            if(h==IntPtr.Zero||!Win.IsWindowVisible(h))continue;
            try
            {
                var parent=a.ElementFromHandle(h);
                var all=parent.FindAll(TreeScope.TreeScope_Descendants,a.CreateTrueCondition());
                for(int i=0;i<all.Length;i++)
                {
                    var e=all.GetElement(i);
                    string name=e.CurrentName??"",id=e.CurrentAutomationId??"";
                    var rect=e.CurrentBoundingRectangle;
                    if(rect.right<=rect.left||rect.bottom<=rect.top)continue;
                    bool candidate=name.StartsWith("拾义")||name.Contains("显示隐藏")||name.Contains("隐藏的图标")||
                    name.Contains("Show hidden icons")||id.Contains("Chevron");
                    if(shell&&!candidate)continue;
                    if(!shell && !name.Contains("拾义")&&!name.Contains("暂停")&&!name.Contains("恢复")&&!name.Contains("粘贴文字")&&
                       !name.Contains("更新")&&!name.Contains("有新版")&&!name.Contains("离线练习")&&!name.Contains("阅读记录")&&!name.Contains("新手教程")&&name!="设置")continue;
                    Console.WriteLine(Json.Encode(new{window=h.ToInt64(),label=name,automationId=id,x=(rect.left+rect.right)/2,y=(rect.top+rect.bottom)/2}));
                }
            }
            catch(COMException){}
        }
        return 0;
    }
}
