using System;
using System.Text;
using System.Drawing;
using System.Web.Script.Serialization;
using System.Threading;
using Shiyi;

class ReadSelection
{
    [MTAThread] static int Main(string[] a)
    {
        Console.OutputEncoding=new UTF8Encoding(false);
        var h=new IntPtr(long.Parse(a[0]));
        if (Win.GetForegroundWindow()!=h)return 2;
        var source=Source.Identify(h);
        if (source==null) {Console.WriteLine("Excluded"); return 3;}
        var reader=new SelectionReader();
        var p=new Point(int.Parse(a[1]),int.Parse(a[2]));
        var json=new JavaScriptSerializer();
        foreach(var options in a[3].Split(','))
        {
            for(int num=0;num<4;num++)
            {
                if(num>0)Thread.Sleep(160);
                try
                {
                    var hit=reader.Read(source,p,options.Contains("H"),options.Contains("E")||options.Contains("H"),a.Length>4?a[4]:"near");
                    if (hit==null) {if(num==3)Console.WriteLine("None");continue;}
                    Console.WriteLine(json.Serialize(new {hit.Text,hit.Context,hit.Editable,hit.Identity,anchor=hit.Anchor.ToString(),num,options}));
                    break;
                }
                catch(ProtectedSelectionException){Console.WriteLine("Protected");break;}
                catch(Exception ex){Console.WriteLine(ex.GetType().Name+" "+ex.Message+" "+ex.StackTrace);break;}
            }
            Thread.Sleep(80);
        }
        return 0;
    }
}
