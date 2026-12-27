using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using Interop.UIAutomationClient;

namespace Shiyi
{
    // Prefer exact message text from the Qt list item under the gesture.
    // A separate, single-line OCR fallback can read a verified highlight
    // if this mapping fails. Neither path uses the clipboard.
    static class ChatSelection
    {
        internal const string CellClass="mmui::ChatTextItemView";
        internal static bool Matches(Source src) => src.App=="weixin.exe"||src.App=="wechat.exe";

        sealed class Patch
        {
            internal int L=int.MaxValue,T=int.MaxValue,R=-1,B=-1,Count;
            internal void Add(int x,int y)
            {
                L=Math.Min(L,x);R=Math.Max(R,x);T=Math.Min(T,y);B=Math.Max(B,y);Count++;
            }
            internal Rectangle Box=>Rectangle.FromLTRB(L,T,R+1,B+1);
        }
        internal static int Difference(int a,int b) =>
            Math.Max(Math.Abs((a&255)-(b&255)),Math.Max(Math.Abs(((a>>8)&255)-((b>>8)&255)),Math.Abs(((a>>16)&255)-((b>>16)&255))));
        internal static bool Tinted(int c)
        {
            int r=(c>>16)&255,g=(c>>8)&255,b=c&255;
            return Math.Max(g,b)-r>=14;
        }
        static int Distance(Rectangle box,Point p) =>
            Math.Max(Math.Max(box.Left-p.X,p.X-box.Right),Math.Max(box.Top-p.Y,p.Y-box.Bottom));
        static bool BlockEdges(int[] colors,int width,Rectangle r,int color)
        {
            int lines=0;
            for(int y=r.Top;y<r.Bottom;y++)
            {
                int count=0;
                for(int x=r.Left;x<r.Right;x++)if(colors[y*width+x]==color)count++;
                if(count>=r.Width*.86)lines++;
            }
            return lines>=Math.Max(2,r.Height/7);
        }
        // A wrapped selection can use one colour on several consecutive
        // lines. Split on the line gap or on a clear change of solid edges.
        // Interior glyphs must never turn a single line into several words.
        static Rectangle[] Bands(int[] data,int w,Rectangle region,int color,double scale)
        {
            int D(int n)=>Math.Max(1,Win.Px(n,scale));
            var parts=new List<Rectangle>();
            var band=new Patch();
            int prevL=-1,prevR=-1;
            bool Close()
            {
                if(band.Count==0)return true;
                var box=band.Box;
                if(parts.Count>=40||box.Width<D(2)||box.Height<D(10)||box.Height>D(55)||
                   band.Count<box.Width*box.Height*.37||!BlockEdges(data,w,box,color))return false;
                if(parts.Count>0)
                {
                    var last=parts[parts.Count-1];
                    if(box.Top-last.Bottom>D(5)||Math.Abs(box.Height-last.Height)>D(3))return false;
                }
                parts.Add(box);band=new Patch();prevL=prevR=-1;
                return true;
            }
            for(int y=region.Top;y<region.Bottom;y++)
            {
                int l=region.Right,r=-1,n=0;
                for(int x=region.Left;x<region.Right;x++)
                    if(data[y*w+x]==color){l=Math.Min(l,x);r=x;n++;}
                if(n==0){if(!Close())return null;continue;}
                if(n>=(r-l+1)*.94)
                {
                    if(prevL>=0&&band.Count>0&&y-band.T>=D(10)&&
                       (Math.Abs(l-prevL)>D(3)||Math.Abs(r-prevR)>D(3))&&!Close())return null;
                    prevL=l;prevR=r;
                }
                band.Add(l,y);band.R=Math.Max(band.R,r);band.Count+=n-1;
            }
            return Close()&&parts.Count>0?parts.ToArray():null;
        }

        internal static bool Locate(int[] data,int w,int h,Point at,double scale,out Rectangle bubble,out Rectangle highlight)
        {
            bool ok=LocateRows(data,w,h,at,scale,out bubble,out var rows);
            highlight=ok&&rows.Length==1?rows[0]:Rectangle.Empty;
            return !highlight.IsEmpty;
        }

        // Ignore the avatar, sender name and bubble outline. Work exclusively
        // on the already clipped UIA item under the release point.
        internal static bool LocateRows(int[] data,int w,int h,Point at,double scale,out Rectangle bubble,out Rectangle[] rows)
        {
            bubble=Rectangle.Empty;
            rows=null;
            if(w<=0||h<=0||w>6000||h>1900||data==null||data.Length!=w*h||
               at.X<0||at.X>=w||at.Y<0||at.Y>=h||scale<.5||double.IsNaN(scale)||scale>8)return false;
            int D(int x)=>Math.Max(1,Win.Px(x,scale));
            int fill=0,left=0,right=0;
            // Group conversations insert a sender name above the bubble.
            // Keep the normal scan first, extending it only when no strip
            // was found. Never inspect the next list item or go below the pointer.
            int limit=Math.Min(h,Math.Min(at.Y+1,D(64)));
            for(int y=0;y<limit;y++)
            {
                if(y==D(18)&&right-left>=D(22))break;
                int i=y*w,bg=data[i],bg2=data[i+w-1];
                for(int x=1;x<w;)
                {
                    int color=data[i+x],begin=x++;
                    while(x<w&&data[i+x]==color)x++;
                    if(x-begin<=right-left||x-begin<D(22)||color==bg||color==bg2)continue;
                    if(at.X<begin-D(25)||at.X>x+D(25))continue;
                    fill=color;left=begin;right=x;
                    if(y>=D(18))limit=Math.Min(limit,y+D(6));
                }
            }
            if(right-left<D(22))return false;
            int top=h,bot=0;
            var patches=new Dictionary<int,Patch>();
            for(int y=0;y<h;y++)
            {
                int baseCount=0;
                for(int x=left+D(4);x<right-D(4);x++)
                {
                    int c=data[y*w+x];
                    if(c==fill){baseCount++;continue;}
                    if(!Tinted(c)||Difference(c,fill)<20)continue;
                    if(!patches.TryGetValue(c,out var patch))
                    {
                        if(patches.Count>=4096)return false;
                        patches.Add(c,patch=new Patch());
                    }
                    patch.Add(x,y);
                }
                if(baseCount>=(right-left)*.42){top=Math.Min(top,y);bot=Math.Max(bot,y+1);}
            }
            if(bot-top<D(20))return false;
            bubble=Rectangle.FromLTRB(left,top,right,bot);
            int budget=4*data.Length;
            foreach(var pair in patches)
            {
                var box=pair.Value.Box;
                if(box.Width<D(2)||box.Height<D(10)||!bubble.Contains(box))continue;
                if(box.Left-left<D(6)||right-box.Right<D(6)||box.Top-top<D(3)||bot-box.Bottom<D(3))continue;
                if(Distance(box,at)>D(36)||pair.Value.Count<Math.Max(4,D(2)*D(10)/3))continue;
                if((budget-=box.Width*box.Height)<0)return false;
                Rectangle[] found=null;
                if(box.Height>D(26))found=Bands(data,w,box,pair.Key,scale);
                if(found==null&&box.Height<=D(55)&&pair.Value.Count>=box.Width*box.Height*.37&&BlockEdges(data,w,box,pair.Key))
                    found=new[]{box};
                if(found==null||!found.Any(b=>Distance(b,at)<=D(36)))continue;
                if(rows!=null)return false;
                rows=found;
            }
            return rows!=null;
        }

        // Find the nearest typographic boundaries of a single highlighted run.
        // Font size is calibrated against the width of the complete message.
        // Reject unsupported layouts rather than silently picking extra text.
        internal static string Resolve(string message,Rectangle bubble,Rectangle mark,double scale,out int line,
            bool requireStart=false,bool requireEnd=false)
        {
            line=0;
            if(string.IsNullOrWhiteSpace(message)||message.Length>4000||mark.IsEmpty||!bubble.Contains(mark)||
               message.Any(c=>c=='\uFFFC'||c=='\t'||c>='\u0590'&&c<='\u08ff'||c>='\u202a'&&c<='\u202e'))return "";
            string[] lines=message.Split('\n');
            if(lines.Length>40)return "";
            double lineHeight=(bubble.Height-16*scale)/lines.Length;
            if(lineHeight<mark.Height*.77||lineHeight>mark.Height*1.32)return "";
            double midY=mark.Y+mark.Height*.5-bubble.Top-8*scale;
            line=(int)Math.Floor(midY/lineHeight);
            if(line<0||line>=lines.Length||Math.Abs(midY-(line+.5)*lineHeight)>Math.Max(3*scale,lineHeight*.22))return "";
            string row=lines[line];
            if(row.Length==0)return "";
            using(var surface=new Bitmap(1,1))
            using(var g=Graphics.FromImage(surface))
            using(var font=new Font("Microsoft YaHei UI",32,FontStyle.Regular,GraphicsUnit.Pixel))
            using(var format=(StringFormat)StringFormat.GenericTypographic.Clone())
            {
                g.TextRenderingHint=TextRenderingHint.AntiAlias;
                format.FormatFlags|=StringFormatFlags.MeasureTrailingSpaces|StringFormatFlags.NoWrap;
                double Width(string value)=>value.Length==0?0:g.MeasureString(value,font,int.MaxValue,format).Width;
                double max=lines.Max(Width),pad=Math.Round(12*scale);
                if(max<=0||bubble.Width<=pad*2)return "";
                double factor=(bubble.Width-2*pad)/max,em=32*factor;
                if(em<mark.Height*.57||em>mark.Height*.88)return "";
                var stops=StringInfo.ParseCombiningCharacters(row).Concat(new[]{row.Length}).ToArray();
                double EndAt(int i)=>bubble.Left+pad+Width(row.Substring(0,stops[i]))*factor;
                int Boundary(int x)
                {
                    int lo=0,hi=stops.Length-1;
                    while(lo<hi){int i=(lo+hi)/2;if(EndAt(i)<x)lo=i+1;else hi=i;}
                    int best=lo;
                    if(best>0&&Math.Abs(EndAt(best-1)-x)<Math.Abs(EndAt(best)-x))best--;
                    double diff=Math.Abs(EndAt(best)-x);
                    if(diff>Math.Max(1.7*scale,em*.19))return -1;
                    if(best>0&&Math.Abs(EndAt(best-1)-x)-diff<.35*scale)return -1;
                    if(best+1<stops.Length&&Math.Abs(EndAt(best+1)-x)-diff<.35*scale)return -1;
                    return stops[best];
                }
                int a=Boundary(mark.Left),b=Boundary(mark.Right);
                if(a<0||b<=a||requireStart&&a!=0||requireEnd&&b!=row.Length)return "";
                return row.Substring(a,b-a).Trim();
            }
        }

        // Only join neighbouring runs that cover the end and beginning
        // of consecutive lines in this same item. Preserve real line breaks.
        internal static string ResolveRows(string name,Rectangle bubble,Rectangle[] rows,double scale,out int line)
        {
            line=0;
            if(rows==null||rows.Length==0||rows.Length>40||string.IsNullOrWhiteSpace(name)||
               name.Length>4000||!(scale>=.5&&scale<=8)||rows.Any(r=>r.Width<=0||r.Height<=0||!bubble.Contains(r)))return "";
            if(rows.Length==1)
            {
                var text=Resolve(name,bubble,rows[0],scale,out line);
                if(text!="")return text;
            }
            else if(name.Contains("\n"))
            {
                var words=new List<string>();
                for(int i=0;i<rows.Length;i++)
                {
                    string text=Resolve(name,bubble,rows[i],scale,out int n,i>0,i<rows.Length-1);
                    if(text=="")return "";
                    if(i==0)line=n;
                    if(n!=line+i)return "";
                    words.Add(text);
                }
                return string.Join("\n",words);
            }

            // Soft wrapping is only unambiguous here for full-width Han text.
            // Fit whole pixels per character to both edges and the line pitch.
            // Mixed punctuation, emoji and word wrapping need manual review.
            if(name.Any(c=>!(c>='\u3400'&&c<='\u4dbf'||c>='\u4e00'&&c<='\u9fff')))return "";
            line=0;
            double innerHeight=bubble.Height-16*scale;
            int pad=Win.Px(12,scale),width=bubble.Width-2*pad;
            if(width<=0||innerHeight<=0)return "";
            int selectionStart=-1,selectionEnd=-1;
            for(int count=Math.Max(2,rows.Length);count<=Math.Min(40,name.Length);count++)
            {
                double step=innerHeight/count;
                if(step<rows[0].Height*.95||step>rows[0].Height*1.15)continue;
                int first=(int)Math.Floor((rows[0].Top+rows[0].Height*.5-bubble.Top-8*scale)/step);
                if(first<0||first+rows.Length>count)continue;
                for(int logicalEm=Math.Max(1,(int)Math.Floor(step*.66/scale));logicalEm<=Math.Ceiling(step*.76/scale);logicalEm++)
                {
                    int em=Win.Px(logicalEm,scale);
                    if(em<step*.66||em>step*.76)continue;
                    int columns=(width+1)/em;
                    if(columns<2||(name.Length+columns-1)/columns!=count)continue;
                    int start=-1,end=-1;
                    bool ok=true;
                    for(int i=0;i<rows.Length;i++)
                    {
                        var mark=rows[i];
                        double expected=bubble.Top+8*scale+(first+i+.5)*step;
                        if(Math.Abs(mark.Top+mark.Height*.5-expected)>Math.Max(2*scale,step*.12)){ok=false;break;}
                        int x=mark.Left-bubble.Left-pad,y=mark.Right-bubble.Left-pad;
                        int a=(int)Math.Round((double)x/em),b=(int)Math.Round((double)y/em);
                        int offset=(first+i)*columns,len=Math.Min(columns,name.Length-offset);
                        if(a<0||b<=a||b>len||i>0&&a!=0||i<rows.Length-1&&b!=len||
                           Math.Abs(x-a*em)>Math.Max(1,em*.12)||Math.Abs(y-b*em)>Math.Max(1,em*.12))
                        {ok=false;break;}
                        if(i==0)start=offset+a;
                        end=offset+b;
                    }
                    if(!ok)continue;
                    if(selectionStart>=0&&(start!=selectionStart||end!=selectionEnd))return "";
                    selectionStart=start;selectionEnd=end;
                }
            }
            return selectionStart<0?"":name.Substring(selectionStart,selectionEnd-selectionStart);
        }

        // The caller owns the buffer and wipes it in a finally block.
        internal static bool CopyPixels(Rectangle area,int[] pixels)
        {
            using(var image=new Bitmap(area.Width,area.Height,PixelFormat.Format32bppRgb))
            {
                using(var g=Graphics.FromImage(image))g.CopyFromScreen(area.Location,Point.Empty,area.Size,CopyPixelOperation.SourceCopy);
                var raw=image.LockBits(new Rectangle(Point.Empty,area.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
                try
                {
                    if(raw.Stride!=area.Width*4)return false;
                    Marshal.Copy(raw.Scan0,pixels,0,pixels.Length);
                }
                finally{image.UnlockBits(raw);}
            }
            return true;
        }

        // If a grouped list item has a label before the message, don't
        // calibrate the text width against the label. Never use it as context.
        internal static string RecoverRow(string itemName,Rectangle bubble,Rectangle[] rows,double scale)
        {
            if(string.IsNullOrEmpty(itemName)||itemName.Length>4000||rows==null||rows.Length!=1)return "";
            int pos=itemName.LastIndexOf('\n');
            if(pos<0||pos==itemName.Length-1||itemName.IndexOf('\n')!=pos)return "";
            string content=itemName.Substring(pos+1);
            return Resolve(content,bubble,rows[0],scale,out _);
        }

        internal static Selection Read(Source source,IUIAutomationElement item,Point pointer,string mode)
        {
            if(!Matches(source)||!source.Active||!source.At(pointer)||item.CurrentClassName!=CellClass||
                item.CurrentIsPassword!=0||item.CurrentIsOffscreen!=0||item.CurrentProcessId!=source.Pid)return null;
            var r=item.CurrentBoundingRectangle;
            double scale=Win.Scale(pointer);
            // Preserve the bubble edge in group chats. The former fixed
            // inset could start inside the fill at 200% display scaling.
            int margin=r.right-r.left>Win.Px(260,scale)?Win.Px(39,scale):0;
            var area=Rectangle.FromLTRB(r.left+margin,r.top,r.right-margin,r.bottom);
            if(!area.Contains(pointer)||area.Width<30||area.Height<18||area.Width>6000||area.Height>1900||
               area.Width*area.Height>2000000||!Win.Bounds(source.Handle).Contains(area))return null;
            var pixels=new int[area.Width*area.Height];
            Rectangle bubble;
            Rectangle[] rows;
            try
            {
                if(!CopyPixels(area,pixels))return null;
                if(!LocateRows(pixels,area.Width,area.Height,new Point(pointer.X-area.X,pointer.Y-area.Y),scale,out bubble,out rows))return null;
            }
            finally{Array.Clear(pixels,0,pixels.Length);}
            bubble.Offset(area.Location);
            for(int i=0;i<rows.Length;i++)
            {
                rows[i].Offset(area.Location);
                var run=rows[i];
                if(!source.Active||!source.At(new Point(run.Left+run.Width/2,run.Top+run.Height/2)))return null;
            }
            var mark=rows[rows.Length-1];
            string original=item.CurrentName??"";
            string name=original.Replace("\r\n","\n").Replace('\r','\n');
            var text=ResolveRows(name,bubble,rows,scale,out int line);
            bool labelled=false;
            if(text.Length==0)
            {
                text=RecoverRow(name,bubble,rows,scale);
                if(text.Length==0)return null;
                labelled=true;
            }
            var current=item.CurrentBoundingRectangle;
            if(current.left!=r.left||current.top!=r.top||current.right!=r.right||current.bottom!=r.bottom||
               item.CurrentName!=original||item.CurrentIsOffscreen!=0||!source.Active)return null;
            var result=new Selection{Source=source,Anchor=mark,Text=text,Inferred=true,
                Clearance=new Rectangle(mark.Left,area.Top,mark.Width,area.Height),
                Identity="chat."+string.Join(".",item.GetRuntimeId())+"."+name.GetHashCode()+"."+string.Join("|",rows.Select(x=>x.ToString()))};
            if(!labelled&&mode!="none"&&!text.Contains("\n"))
            {
                var lines=name.Split('\n');
                if(lines[line].Trim()!=text&&lines[line].Length<=1200)result.Context["paragraph"]=lines[line].Trim();
                if(mode=="near")
                {
                    if(line>0&&lines[line-1].Length<=360&&lines[line-1].Trim()!="")result.Context["before"]=lines[line-1].Trim();
                    if(line+1<lines.Length&&lines[line+1].Length<=360&&lines[line+1].Trim()!="")result.Context["after"]=lines[line+1].Trim();
                    if(result.Context.Count>0&&lines[line].Length<=1200)result.Context["paragraph"]=lines[line].Trim();
                }
            }
            return result;
        }
    }
}
