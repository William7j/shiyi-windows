using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Interop.UIAutomationClient;
using static Interop.UIAutomationClient.TextUnit;
using static Interop.UIAutomationClient.UIA_PatternIds;
using static Interop.UIAutomationClient.UIA_ControlTypeIds;
using static Interop.UIAutomationClient.TextPatternRangeEndpoint;

namespace Shiyi
{
    sealed class Selection
    {
        internal Source Source;
        internal Rectangle Anchor,Clearance;
        internal string Text,Identity;
        internal bool Editable,LastGlyphOnly,Inferred,FromOcr;
        internal Dictionary<string, string> Context=new Dictionary<string, string>();
        internal bool Same(Selection b) => b!=null && Text==b.Text && Identity==b.Identity &&
            Source.Handle==b.Source.Handle && Source.Pid==b.Source.Pid && Editable==b.Editable && Inferred==b.Inferred && FromOcr==b.FromOcr &&
            (Anchor==b.Anchor || ((LastGlyphOnly||b.LastGlyphOnly) && Anchor.Top==b.Anchor.Top &&
                Anchor.Bottom==b.Anchor.Bottom && Math.Abs(Anchor.Right-b.Anchor.Right)<=1 &&
                Anchor.IntersectsWith(b.Anchor))) &&
            Context.Count==b.Context.Count && Context.All(kv=>b.Context.TryGetValue(kv.Key,out var value)&&value==kv.Value);
    }

    sealed class ProtectedSelectionException:Exception {}
    sealed class SelectionTooLongException:Exception {}

    sealed class SelectionReader
    {
        const TextPatternRangeEndpoint Start=TextPatternRangeEndpoint_Start, End=TextPatternRangeEndpoint_End;
        const int Max=4000;
        readonly IUIAutomation automation;
        readonly IUIAutomationTreeWalker walker;
        internal SelectionReader()
        {
            automation=new CUIAutomation8();
            var control=(IUIAutomation2)automation;
            control.ConnectionTimeout=650;
            control.TransactionTimeout=750;
            walker=automation.RawViewWalker;
        }
        // A renderer process may differ from the browser process. Prove ownership by the
        // first native window up the raw ancestry chain. Never search the desktop.
        List<IUIAutomationElement> Chain(IUIAutomationElement node,Source source)
        {
            var result=new List<IUIAutomationElement>();
            for(int i=0;node!=null && i<40;i++,node=walker.GetParentElement(node))
            {
                if(node.CurrentIsPassword!=0) throw new ProtectedSelectionException();
                result.Add(node);
                var h=node.CurrentNativeWindowHandle;
                if(h!=IntPtr.Zero)
                {
                    if(Win.Root(h)!=source.Handle) return null;
                    return result;
                }
            }
            return null;
        }
        static bool Editable(IUIAutomationElement e)
        {
            int type=e.CurrentControlType;
            if(type==UIA_EditControlTypeId||type==UIA_ComboBoxControlTypeId) return true;
            if(type==UIA_DocumentControlTypeId||type==UIA_GroupControlTypeId||type==UIA_TextControlTypeId)
            {
                var value=e.GetCurrentPattern(UIA_ValuePatternId) as IUIAutomationValuePattern;
                if(value?.CurrentIsReadOnly==0)return true;
                var role=e.CurrentAriaRole;
                if(role=="textbox"||role=="searchbox"||role=="combobox")return true;
            }
            return false;
        }
        static bool? ReadOnly(IUIAutomationTextRange r)
        {
            try
            {
                var value=r.GetAttributeValue(UIA_TextAttributeIds.UIA_IsReadOnlyAttributeId);
                return value is bool flag ? flag : (bool?)null;
            }
            catch(COMException){return null;}
        }
        static string Clean(string s) => (s??"").Replace("\r\n","\n").Replace('\r','\n').Replace("\0","").Trim();
        static string Limit(string s,int limit,bool tail=false)
        {
            if(s.Length<=limit)return s;
            int index=tail?s.Length-limit+1:limit-1;
            if(char.IsLowSurrogate(s[index]))index+=tail?1:-1;
            return tail ? "…"+s.Substring(index) : s.Substring(0,index)+"…";
        }
        static string Owner(List<IUIAutomationElement> nodes)
        {
            if(nodes==null)return "";
            foreach(var e in nodes)
            {
                if(e.CurrentControlType==UIA_EditControlTypeId || e.CurrentControlType==UIA_DocumentControlTypeId ||
                   (e.CurrentClassName??"").StartsWith("markdown-preview-view") || Editable(e))
                    return string.Join(".",e.GetRuntimeId());
            }
            return "";
        }
        string Neighbour(IUIAutomationTextRange p,int direction,Source source,bool? readOnly,string owner)
        {
            var other=p.Clone();
            if(other.Move(TextUnit_Paragraph,direction)!=direction || !source.Active) return "";
            if(direction<0?other.CompareEndpoints(End,p,Start)>0:other.CompareEndpoints(Start,p,End)<0)return "";
            if(Chain(other.GetEnclosingElement(),source)==null||string.IsNullOrEmpty(owner))return "";
            var s=Clean(other.GetText(361)).TrimEnd('\uFFFC','\r','\n',' ','\t');
            if(s.Contains("\uFFFC")||s.Contains("\u2022\u2022\u2022"))return "";
            if(direction<0&&s.Length>360)
            {
                var start=other.Clone();
                start.MoveEndpointByRange(Start,other,End);
                start.MoveEndpointByUnit(Start,TextUnit_Character,-359);
                if(start.CompareEndpoints(Start,other,Start)>=0)s="…"+Clean(start.GetText(359));
            }
            if(s.Length==0)return "";
            // Chromium may include the start of a different control at a paragraph
            // boundary. Check the exact text range, not its trailing separator.
            var exact=other.FindText(s.TrimStart('…'),0,0);
            if(exact==null)return "";
            if(ReadOnly(exact)!=readOnly||Owner(Chain(exact.GetEnclosingElement(),source))!=owner)
            {
                // Chromium may include a trailing line break in FindText. Remove
                // just that boundary and require the entire original text to match.
                if(exact.MoveEndpointByUnit(End,TextUnit_Character,-1)!=-1 ||
                   Clean(exact.GetText(361))!=s ||
                   ReadOnly(exact)!=readOnly||Owner(Chain(exact.GetEnclosingElement(),source))!=owner)return "";
            }
            return Limit(s,360,direction<0);
        }
        void Context(Selection hit,IUIAutomationTextRange r,string mode)
        {
            if(mode=="none"||hit.Text.Length>1200||!hit.Source.Active)return;
            try
            {
                var para=r.Clone();
                para.ExpandToEnclosingUnit(TextUnit_Paragraph);
                if(para.CompareEndpoints(Start,r,Start)>0||para.CompareEndpoints(End,r,End)<0)return;
                if(Chain(para.GetEnclosingElement(),hit.Source)==null)return;
                var view=para.Clone();
                var s=Clean(view.GetText(1201));
                if(s.Length>1200)
                {
                    var side=Math.Max(0,(1198-hit.Text.Length)/2);
                    view=r.Clone();
                    view.MoveEndpointByUnit(Start,TextUnit_Character,-side);
                    view.MoveEndpointByUnit(End,TextUnit_Character,side);
                    if(view.CompareEndpoints(Start,para,Start)<0)view.MoveEndpointByRange(Start,para,Start);
                    if(view.CompareEndpoints(End,para,End)>0)view.MoveEndpointByRange(End,para,End);
                    s=(view.CompareEndpoints(Start,para,Start)>0?"…":"")+Clean(view.GetText(1198))+(view.CompareEndpoints(End,para,End)<0?"…":"");
                }
                if(!s.Contains(hit.Text)||s.Contains("\uFFFC")||s.Contains("\u2022\u2022\u2022"))return;
                if(s!=hit.Text)hit.Context["paragraph"]=s;
                if(mode!="near")return;
                var owner=Owner(Chain(r.GetEnclosingElement(),hit.Source));
                foreach(int dir in new[]{-1,1})
                {
                    var value=Neighbour(para,dir,hit.Source,ReadOnly(r),owner);
                    if(value.Length>0 && value!=s)hit.Context[dir<0?"before":"after"]=value;
                }
                if(hit.Context.Count>0&&!hit.Context.ContainsKey("paragraph"))hit.Context["paragraph"]=s;
            }
            catch(Exception ex) when (ex is COMException || ex is ArgumentException || ex is ProtectedSelectionException || ex is UnauthorizedAccessException)
            {
                // A missing or protected paragraph must never turn into document-wide fallback text.
            }
        }
        static Rectangle Locate(double[] values,Source source,Point pointer,bool hot)
        {
            Rectangle best=Rectangle.Empty;
            if(values==null||values.Length%4!=0)return best;
            var bounds=Win.Bounds(source.Handle);
            double distance=double.MaxValue;
            int tolerance=Win.Px(28,Win.Scale(pointer));
            for(int i=0;i<values.Length;i+=4)
            {
                if(!(values[i+2]>0&&values[i+3]>0))continue;
                var r=new Rectangle((int)Math.Round(values[i]),(int)Math.Round(values[i+1]),Math.Max(1,(int)Math.Round(values[i+2])),Math.Max(1,(int)Math.Round(values[i+3])));
                r.Intersect(bounds);
                if(r.Width<=0||r.Height<=0)continue;
                int dx=Math.Max(0,Math.Max(r.Left-pointer.X,pointer.X-r.Right)),dy=Math.Max(0,Math.Max(r.Top-pointer.Y,pointer.Y-r.Bottom));
                var d=(double)dx*dx+(double)dy*dy;
                if(!hot && (dx>tolerance||dy>tolerance||d>=distance))continue;
                var center=new Point(r.Left+r.Width/2,r.Top+r.Height/2);
                if(!source.At(center))continue;
                distance=d;best=r;
                if(!hot&&d==0)break;
            }
            return best;
        }
        // Some older Chromium versions return a valid TextPattern but zero-sized
        // rectangles. Use only the matching MSAA/IA2 selection for its geometry.
        static Rectangle LegacyRect(Source source,Point pointer,string expected)
        {
            if(!source.At(pointer)||!Win.Class(Win.WindowFromPoint(pointer)).StartsWith("Chrome_RenderWidgetHost"))return Rectangle.Empty;
            if(Accessible.AccessibleObjectFromPoint(pointer,out var obj,out var child)!=0 || !(child is int index) || index!=0)return Rectangle.Empty;
            for(int n=0;n<5&&obj!=null;n++,obj=obj.accParent as Accessibility.IAccessible)
            {
                if((Convert.ToInt32(obj.get_accState(0))&0x20000000)!=0)throw new ProtectedSelectionException();
                if(Accessible.WindowFromAccessibleObject(obj,out var h)!=0 || Win.Root(h)!=source.Handle)break;
                var text=Accessible.Query<IAccessibleText>(obj);
                if(text==null || text.Selections(out var count)!=0 || count!=1 || text.Selection(0,out int a,out int b)!=0)continue;
                if(a<0||b<0||a==b||Math.Abs(a-b)>Max)continue;
                if(text.Text(Math.Min(a,b),Math.Max(a,b),out var s)!=0 || Clean(s)!=expected)continue;
                if(text.CharacterExtents(Math.Max(a,b)-1,0,out var x,out var y,out var w,out var height)==0)
                    return Locate(new double[]{x,y,w,height},source,pointer,false);
            }
            return Rectangle.Empty;
        }
        string chatReason;
        internal string ChatReason => chatReason;
        Selection ReadChat(Source source,IUIAutomationElement cell,List<IUIAutomationElement> pointed,
            Point pointer,string context,bool chatBubbles,Selection recheck)
        {
            if(!chatBubbles){chatReason=ChatHighlight.Disabled;return null;}
            if(pointed[0].CurrentProcessId!=source.Pid||pointed[0].CurrentIsOffscreen!=0)
            {chatReason=ChatHighlight.Occluded;return null;}
            var clip=Rectangle.Empty;
            if(cell!=null)
            {
                if(cell.CurrentIsPassword!=0||cell.CurrentProcessId!=source.Pid||cell.CurrentIsOffscreen!=0)return null;
                var rect=cell.CurrentBoundingRectangle;
                clip=Rectangle.FromLTRB(rect.left,rect.top,rect.right,rect.bottom);
                if(!clip.Contains(pointer)){chatReason=ChatHighlight.Occluded;return null;}
                if(recheck?.FromOcr!=true)
                {
                    var direct=ChatSelection.Read(source,cell,pointer,context);
                    if(direct!=null)return direct;
                }
            }
            else
            {
                // Some Qt builds expose the view but no text row. Require
                // a verified window ancestor AND actual chat-like geometry.
                bool view=pointed.Any(node=>{
                    string cls=node.CurrentClassName??"";
                    return cls.IndexOf("Chat",StringComparison.OrdinalIgnoreCase)>=0||
                           cls.IndexOf("MainWindow",StringComparison.OrdinalIgnoreCase)>=0||
                           cls.StartsWith("Qt",StringComparison.OrdinalIgnoreCase);
                });
                if(!view||pointed.Any(node=>{
                    var cls=node.CurrentClassName??"";
                    return cls.IndexOf("Login",StringComparison.OrdinalIgnoreCase)>=0||
                           node.CurrentControlType==UIA_ButtonControlTypeId||
                           Editable(node);
                })){chatReason=ChatHighlight.NoCell;return null;}
            }
            return ChatHighlight.Read(source,pointer,clip,recheck,out chatReason);
        }

        internal Selection Read(Source source,Point pointer,bool hot,bool allowEditing,string context,bool chatBubbles=true,Selection recheck=null)
        {
            chatReason=null;
            if(!source.Active || (!hot&&!source.At(pointer)))return null;
            bool chat=ChatSelection.Matches(source);
            // Qt can lose keyboard focus briefly on mouse-up. For a chat bubble
            // validate the pointed chain against the foreground HWND first.
            // Never use an unrelated draft as a substitute for a chat selection.
            List<IUIAutomationElement> pointed=null;
            if(chat&&source.At(pointer))
            {
                pointed=Chain(automation.ElementFromPoint(new tagPOINT{x=pointer.X,y=pointer.Y}),source);
                if(pointed==null||pointed.Count==0){chatReason=ChatHighlight.NoProvider;return null;}
                var cell=pointed.FirstOrDefault(node=>node.CurrentClassName==ChatSelection.CellClass);
                if(cell!=null||!pointed.Any(node=>node.CurrentControlType==UIA_EditControlTypeId))
                    return ReadChat(source,cell,pointed,pointer,context,chatBubbles,recheck);
                if(recheck?.FromOcr==true)return null;
            }
            var focused=Chain(automation.GetFocusedElement(),source);
            if(focused==null)return null;
            var paths=new List<List<IUIAutomationElement>>{focused};
            bool edit=focused.Any(Editable);
            if(source.At(pointer))
            {
                if(!chat)pointed=Chain(automation.ElementFromPoint(new tagPOINT{x=pointer.X,y=pointer.Y}),source);
                if(pointed==null&&!hot)return null;
                if(pointed!=null)
                {
                    if(!hot && pointed.Any(Editable))edit=true;
                    if(!hot || focused[0].CurrentControlType!=UIA_EditControlTypeId)paths.Add(pointed);
                }
            }
            if(!allowEditing&&edit)throw new ProtectedSelectionException();
            var seen=new HashSet<string>();
            foreach(var chain in paths)
            foreach(var e in chain)
            {
                if(!source.Active)return null;
                var pat=e.GetCurrentPattern(UIA_TextPatternId) as IUIAutomationTextPattern;
                if(pat==null)continue;
                var id=e.GetRuntimeId();
                if(id==null||id.Length==0)continue;
                string identity=string.Join(".",id);
                if(!seen.Add(identity))continue;
                var ranges=pat.GetSelection();
                if(ranges==null||ranges.Length!=1)continue;
                var r=ranges.GetElement(0);
                if(r==null||r.CompareEndpoints(Start,r,End)==0)continue;
                var boundary=Chain(r.GetEnclosingElement(),source);
                if(boundary==null)continue;
                bool editable=edit||ReadOnly(r)==false||boundary.Any(Editable);
                if(editable&&!allowEditing)throw new ProtectedSelectionException();
                var raw=r.GetText(Max+1);
                if(raw==null||raw.Length==0)continue;
                if(raw.Length>Max)throw new SelectionTooLongException();
                string text=Clean(raw);
                if(text.Length==0||text.Contains("\uFFFC"))continue;
                var coords=r.GetBoundingRectangles();
                var anchor=Locate(coords,source,pointer,hot);
                bool glyph=anchor.IsEmpty;
                if(anchor.IsEmpty&&(coords==null||coords.Length==0||coords.All(x=>x==0)))
                    anchor=LegacyRect(source,pointer,text);
                if(anchor.IsEmpty)continue;
                // The first query may be supplied by the leaf, subsequent ones by its
                // document. The enclosing range identifies the same selection in both.
                var result=new Selection{Source=source,Text=text,Anchor=anchor,Editable=editable,LastGlyphOnly=glyph,Identity=string.Join(".",boundary[0].GetRuntimeId())};
                Context(result,r,context);
                if(!source.Active || (!hot&&!source.At(pointer)))return null;
                return result;
            }
            return null;
        }
    }

    // Keep providers, retries and even unresponsive target apps off the UI thread.
    // Only the most recent gesture remains eligible to surface a result.
    sealed class SelectionWorker : IDisposable
    {
        readonly AutoResetEvent signal=new AutoResetEvent(false);
        readonly object gate=new object();
        volatile bool stopping;
        Action<SelectionReader> latest;
        int version;
        internal SelectionWorker()
        {
            var thread=new Thread(Loop){Name="Shiyi.Selection",IsBackground=true};
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
        }
        void Loop()
        {
            SelectionReader reader=null;
            while(!stopping)
            {
                signal.WaitOne();
                if(stopping)return;
                Action<SelectionReader> job;
                lock(gate){job=latest;latest=null;}
                if(job==null)continue;
                try{reader=reader??new SelectionReader();job(reader);}
                catch{reader=null;}
            }
        }
        internal void Cancel(){Interlocked.Increment(ref version);lock(gate)latest=null;}
        internal void Request(Source source,Point pointer,bool hot,bool editing,string context,bool chatBubbles,bool recheck,Action<Selection,string> callback,Selection previous=null)
        {
            int stamp=Interlocked.Increment(ref version);
            var watch=System.Diagnostics.Stopwatch.StartNew();
            lock(gate) latest=reader=>
            {
                string why="没有读到可定位的选文，请在下方粘贴。";
                Selection hit=null;
                foreach(int delay in recheck?new[]{0,55}:new[]{hot?15:55,125,245,350})
                {
                    if(delay!=0)Thread.Sleep(delay);
                    if(stopping||Volatile.Read(ref version)!=stamp||!source.Active)return;
                    if(watch.ElapsedMilliseconds>2800)break;
                    try{
                        hit=reader.Read(source,pointer,hot,hot||editing,context,chatBubbles,previous);
                        if(hit!=null)break;
                        if(ChatSelection.Matches(source))why=chatBubbles?(reader.ChatReason??ChatHighlight.NoCell):ChatHighlight.Disabled;
                        if(why==ChatHighlight.NoEngine||why==ChatHighlight.NoText)break;
                    }
                    catch(ProtectedSelectionException){why="protected";break;}
                    catch(SelectionTooLongException){why="选文超过 4,000 字符，请缩小选区或手动粘贴。";break;}
                    catch(UnauthorizedAccessException){why="Windows 不允许读取这个窗口。请手动粘贴，或将拾义放在当前账户的文档目录。";break;}
                    catch(Exception){if(ChatSelection.Matches(source))why=ChatHighlight.NoProvider;}
                }
                if(watch.ElapsedMilliseconds>3500){hit=null;if(ChatSelection.Matches(source)&&why!="protected")why="微信 W8 · 读取超时，请在窗口稳定后重试。";}
                if(!stopping&&Volatile.Read(ref version)==stamp)callback(hit,why);
            };
            signal.Set();
        }
        public void Dispose(){stopping=true;Cancel();signal.Set();}
    }
}
