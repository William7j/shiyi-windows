using System;
using System.Text;
using System.Drawing;
using Accessibility;
using System.Runtime.InteropServices;
using Shiyi;
class AccProbe
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [MTAThread]
    static void Main(string[] args){
        Console.OutputEncoding = new UTF8Encoding(false);
        var hwnd=new IntPtr(long.Parse(args[0]));
        for(int repeat=0;repeat<3 && GetForegroundWindow()==hwnd;repeat++){
            try{
                var pt=new Point(int.Parse(args[1]),int.Parse(args[2]));
                int hr=Accessible.AccessibleObjectFromPoint(pt,out var el,out var child);
                Console.WriteLine($"hr={hr:X} child={child}");
                if(el==null)continue;
                for(int n=0;el!=null&&n<14&&GetForegroundWindow()==hwnd;n++,el=el.accParent as IAccessible){
                    int state=Convert.ToInt32(el.get_accState(0));
                    if((state&0x20000000)!=0){Console.WriteLine("protected");break;}
                    Accessible.WindowFromAccessibleObject(el,out var h);
                    var role=el.get_accRole(0);
                    var t=Accessible.Query<IAccessibleText>(el);
                    Console.Write($"role={role} hwnd={h} state={state:X} text={t!=null} ");
                    if(t!=null){
                        int ret=t.Selections(out var selections);
                        t.Characters(out var chars);
                        Console.Write($"sel={ret:X}/{selections} chars={chars}");
                        if (selections==1 && t.Selection(0,out var s,out var e)==0 && Math.Abs(e-s)<120){
                            t.Text(Math.Min(s,e), Math.Max(s,e),out var text);
                            var r=t.CharacterExtents(s,0,out var x,out var y,out var w,out var height);
                            Console.Write($" {s}:{e} {text} at {r}/{x} {y} {w} {height}");
                        }
                    }
                    Console.WriteLine();
                    if(Convert.ToString(role)=="15")break;
                }
            }catch(Exception e){Console.WriteLine(e.GetType().Name+" "+e.HResult.ToString("X")+" "+e.Message);}
            System.Threading.Thread.Sleep(250);
        }
    }
}
