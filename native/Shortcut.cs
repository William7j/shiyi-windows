using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Shiyi
{
    static class Shortcut
    {
        // Called only by the explicit button in Desktop settings. Preserve unrelated shortcuts.
        internal static bool Create(string directory)
        {
            string path=Path.Combine(directory,"拾义.lnk");
            var type=Type.GetTypeFromProgID("WScript.Shell",true);
            object shell=Activator.CreateInstance(type),link=null;
            try
            {
                link=type.InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{path});
                object Property(string key) => link.GetType().InvokeMember(key,BindingFlags.GetProperty,null,link,null);
                void Set(string key,string value)=>link.GetType().InvokeMember(key,BindingFlags.SetProperty,null,link,new object[]{value});
                if(File.Exists(path))
                {
                    var target=Convert.ToString(Property("TargetPath"));
                    if(string.Equals(target,Application.ExecutablePath,StringComparison.OrdinalIgnoreCase)&&
                        string.IsNullOrEmpty(Convert.ToString(Property("Arguments"))))return false;
                    throw new UserNotice("桌面已有另一个「拾义」快捷方式，未覆盖。请先为原快捷方式改名。");
                }
                Set("TargetPath",Application.ExecutablePath);
                Set("WorkingDirectory",AppDomain.CurrentDomain.BaseDirectory);
                Set("IconLocation",Application.ExecutablePath+",0");
                Set("Description","拾义 · 划词阅读");
                link.GetType().InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);
                if(!File.Exists(path))throw new UserNotice("未能写入快捷方式，请检查桌面目录权限。");
                return true;
            }
            finally
            {
                if(link!=null&&Marshal.IsComObject(link))Marshal.FinalReleaseComObject(link);
                if(Marshal.IsComObject(shell))Marshal.FinalReleaseComObject(shell);
            }
        }
    }
}
