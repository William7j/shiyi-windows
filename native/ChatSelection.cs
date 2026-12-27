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
    // A Qt message is exposed as one list item, without a TextPattern. Only the
    // item at the user's gesture is eligible. Words always come from UIA, never
    // from OCR, the clipboard, the input field, or a neighbouring message.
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
        static int Difference(int a,int b) =>
            Math.Max(Math.Abs((a&255)-(b&255)),Math.Max(Math.Abs(((a>>8)&255)-((b>>8)&255)),Math.Abs(((a>>16)&255)-((b>>16)&255))));
        static bool Tinted(int c)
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
        // Use the solid strip of background above the text to find the actual
        // bubble inset. Disregard borders, avatars, text antialiasing and icons.
        internal static bool Locate(int[] data,int w,int h,Point at,double scale,out Rectangle bubble,out Rectangle highlight)
        {
            bubble=highlight=Rectangle.Empty;
            if(w<=0||h<=0||w>6000||h>1900||data==null||data.Length!=w*h)return false;
            int D(int x)=>Math.Max(1,Win.Px(x,scale));
            int fill=0,left=0,right=0;
            for(int y=0;y<Math.Min(h,D(18));y++)
            {
                int i=y*w,bg=data[i],bg2=data[i+w-1];
                for(int x=1;x<w;)
                {
                    int color=data[i+x],begin=x++;
                    while(x<w&&data[i+x]==color)x++;
                    if(x-begin<=right-left||x-begin<D(22)||color==bg||color==bg2)continue;
                    if(at.X<begin-D(25)||at.X>x+D(25))continue;
                    fill=color;left=begin;right=x;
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
            foreach(var pair in patches)
            {
                var box=pair.Value.Box;
                if(box.Width<D(2)||box.Height<D(10)||box.Height>D(55)||!bubble.Contains(box))continue;
                if(box.Left-left<D(6)||right-box.Right<D(6)||box.Top-top<D(3)||bot-box.Bottom<D(3))continue;
                if(Distance(box,at)>D(27)||pair.Value.Count<box.Width*box.Height*.37)continue;
                if(!BlockEdges(data,w,box,pair.Key))continue;
                if(!highlight.IsEmpty)return false;
                highlight=box;
            }
            return !highlight.IsEmpty;
        }

        // Find the nearest typographic boundaries of a single highlighted run.
        // Font size is calibrated against the width of the complete message.
        // Reject unsupported layouts rather than silently picking extra text.
        internal static string Resolve(string message,Rectangle bubble,Rectangle mark,double scale,out int line)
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
                if(a<0||b<=a)return "";
                return row.Substring(a,b-a).Trim();
            }
        }

        internal static Selection Read(Source source,IUIAutomationElement item,Point pointer,string mode)
        {
            if(!Matches(source)||!source.Active||!source.At(pointer)||item.CurrentClassName!=CellClass||
                item.CurrentIsPassword!=0||item.CurrentIsOffscreen!=0||item.CurrentProcessId!=source.Pid)return null;
            var r=item.CurrentBoundingRectangle;
            double scale=Win.Scale(pointer);
            int margin=Win.Px(50,scale);
            var area=Rectangle.FromLTRB(r.left+margin,r.top,r.right-margin,r.bottom);
            if(!area.Contains(pointer)||area.Width<30||area.Height<18||area.Width>6000||area.Height>1900||
               area.Width*area.Height>2000000||!Win.Bounds(source.Handle).Contains(area))return null;
            var pixels=new int[area.Width*area.Height];
            Rectangle bubble,mark;
            try
            {
                // A short-lived buffer, clipped to the current accessibility item.
                // No capture is written to disk or passed to the model or UI.
                using(var image=new Bitmap(area.Width,area.Height,PixelFormat.Format32bppRgb))
                {
                    using(var g=Graphics.FromImage(image))g.CopyFromScreen(area.Location,Point.Empty,area.Size,CopyPixelOperation.SourceCopy);
                    var raw=image.LockBits(new Rectangle(Point.Empty,area.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
                    try
                    {
                        if(raw.Stride!=area.Width*4)return null;
                        Marshal.Copy(raw.Scan0,pixels,0,pixels.Length);
                    }
                    finally{image.UnlockBits(raw);}
                }
                if(!Locate(pixels,area.Width,area.Height,new Point(pointer.X-area.X,pointer.Y-area.Y),scale,out bubble,out mark))return null;
            }
            finally{Array.Clear(pixels,0,pixels.Length);}
            mark.Offset(area.Location);bubble.Offset(area.Location);
            if(!source.Active||!source.At(new Point(mark.Left+mark.Width/2,mark.Top+mark.Height/2)))return null;
            string original=item.CurrentName??"";
            string name=original.Replace("\r\n","\n").Replace('\r','\n');
            var text=Resolve(name,bubble,mark,scale,out int line);
            if(text.Length==0)return null;
            var current=item.CurrentBoundingRectangle;
            if(current.left!=r.left||current.top!=r.top||current.right!=r.right||current.bottom!=r.bottom||
               item.CurrentName!=original||item.CurrentIsOffscreen!=0||!source.Active)return null;
            var result=new Selection{Source=source,Anchor=mark,Text=text,Inferred=true,
                Clearance=new Rectangle(mark.Left,area.Top,mark.Width,area.Height),
                Identity="chat."+string.Join(".",item.GetRuntimeId())+"."+name.GetHashCode()};
            if(mode!="none")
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
