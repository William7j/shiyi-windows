// Run only against the synthetic QA window id explicitly supplied by the test driver.
using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Interop.UIAutomationClient;
using static Interop.UIAutomationClient.TextPatternRangeEndpoint;
using static Interop.UIAutomationClient.TextUnit;
using static Interop.UIAutomationClient.UIA_PatternIds;
class Probe
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    static string Crop(string text) => (text??"").Replace("\n","\\n").Replace("\r","\\r").Substring(0,Math.Min(120,(text??"").Length));
    [MTAThread]
    static void Main(string[] a)
    {
        try{Run(a);}catch(Exception e){Console.WriteLine(e.GetType().Name+" "+e.HResult.ToString("X")+" "+e.Message+" "+e.StackTrace);}
    }
    static void Run(string[] a)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        var hwnd=new IntPtr(long.Parse(a[0]));
        if(GetForegroundWindow()!=hwnd) {Console.WriteLine("Inactive"); return;}
        IUIAutomation uia = new CUIAutomation8();
        ((IUIAutomation2)uia).TransactionTimeout=1000;
        var focus=uia.GetFocusedElement();
        if(focus==null||focus.CurrentIsPassword!=0){ Console.WriteLine("protected");return; }
        var el=a.Length>1?uia.ElementFromPoint(new tagPOINT{x=int.Parse(a[1]),y=int.Parse(a[2])}):focus;
        var walker=uia.RawViewWalker;
        for(int i=0; el!=null&&i<35 && GetForegroundWindow()==hwnd; i++, el=walker.GetParentElement(el))
        {
            if(el.CurrentIsPassword!=0){Console.WriteLine("protected");return;}
            var vp=el.GetCurrentPattern(UIA_ValuePatternId) as IUIAutomationValuePattern;
            var pat=el.GetCurrentPattern(UIA_TextPatternId) as IUIAutomationTextPattern;
            Console.WriteLine($"{i} hwnd={el.CurrentNativeWindowHandle} ctl={el.CurrentControlType} cls={Crop(el.CurrentClassName)} role={el.CurrentAriaRole} vpRO={vp?.CurrentIsReadOnly} txt={pat!=null} rid={string.Join(":",el.GetRuntimeId()??new int[0])} {el.CurrentProviderDescription}");
            if(pat!=null)try{
                var s=pat.GetSelection();
                if(s?.Length!=1){Console.WriteLine("count="+s?.Length);continue;}
                var r=s.GetElement(0);
                var b=r.GetBoundingRectangles();
                var text=r.GetText(150);
                Console.WriteLine("selection="+Crop(text)+" pos="+string.Join(",",b.Take(16))+" ro="+r.GetAttributeValue(UIA_TextAttributeIds.UIA_IsReadOnlyAttributeId));
                if(text.Length<1) continue;
                var para=r.Clone();
                para.ExpandToEnclosingUnit(TextUnit_Paragraph);
                Console.WriteLine("paragraph="+Crop(para.GetText(120))+" offsets "+para.CompareEndpoints(TextPatternRangeEndpoint_Start,r,TextPatternRangeEndpoint_Start)+"/"+para.CompareEndpoints(TextPatternRangeEndpoint_End,r,TextPatternRangeEndpoint_End));
                foreach (int dir in new[]{-1,1}) {
                    var adjacent=para.Clone();
                    var n=adjacent.Move(TextUnit_Paragraph,dir);
                    Console.WriteLine("adj"+n+"="+Crop(adjacent.GetText(90)));
                }
            }catch(Exception ex){Console.WriteLine(ex.Message);}
            if(el.CurrentNativeWindowHandle==hwnd)break;
        }
    }
}
