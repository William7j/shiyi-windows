using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;
using Point=System.Drawing.Point;
using static Shiyi.ChatSelection;

namespace Shiyi
{
    static class ChatHighlight
    {
        internal const string NoMark="微信 W2 · 没有找到完整的单行高亮。请在一条文字气泡内拖选两三个字，鼠标停在高亮处再试。";
        internal const string NoText="微信 W3 · 已找到高亮，但本机未识别出文字。请扩大选区或手动粘贴。";
        internal const string NoEngine="微信 W4 · Windows 本机文字识别不可用。请手动粘贴。";
        internal const string NoCell="微信 W1 · 未定位到聊天文字区域。请把鼠标放回已高亮的普通聊天文字。";
        internal const string Occluded="微信 W5 · 选区被遮挡、已移动或不在微信前台窗口内。";
        internal const string NoProvider="微信 W6 · 当前微信窗口没有提供可用的无障碍控件。";
        internal const string Disabled="微信 W7 · 微信聊天气泡取词已关闭。可在「桌面与应用」中开启。";

        static int Gray(int c)=>(((c>>16)&255)*77+((c>>8)&255)*150+(c&255)*29)>>8;
        static bool Near(int c,int b)=>Difference(c,b)<=4;

        // Find a single block around the pointer. Check all four corners, the
        // colour outside both horizontal edges, the interior and real ink.
        // A chat background, unselected green bubble or solid icon must not pass.
        internal static Rectangle Find(int[] data,int w,int h,Point p,double scale,bool knownItem)
        {
            if(data==null||w<9||h<12||w>6000||h>600||data.Length!=w*h||!(scale>=.5&&scale<=8)||
               p.X<0||p.Y<0||p.X>=w||p.Y>=h)return Rectangle.Empty;
            int D(int n)=>Math.Max(1,Win.Px(n,scale));
            bool Mostly(int y,int a,int b,int color,double frac)
            {
                if(y<0||y>=h)return false;
                int misses=(int)((b-a)*(1-frac));
                for(int x=a;x<b;x++)if(!Near(data[y*w+x],color)&&--misses<0)return false;
                return true;
            }
            int maxGap=D(22),low=D(10),high=D(33),inset=D(2);
            var best=Rectangle.Empty;
            for(int y=Math.Max(inset,p.Y-D(36));y<=Math.Min(h-low-inset,p.Y+D(6));y++)
            {
                int start=y*w;
                for(int x=1;x<w-1;)
                {
                    int color=data[start+x],l=x++;
                    while(x<w&&Near(data[start+x],color))x++;
                    int r=x,len=r-l;
                    if(l<inset||r>w-inset||len<D(3)||len>D(740)||p.X<l-maxGap||p.X>r+maxGap||!Tinted(color))continue;
                    int mid=(l+r)/2,outer=data[(y-inset)*w+mid];
                    if(Difference(color,outer)<12||!Mostly(y-inset,l,r,outer,.72)||
                       !Mostly(y-1,l,r,outer,.74)||!Mostly(y+1,l,r,color,.78))continue;
                    if(Difference(data[start+l-1],color)<10||Difference(data[start+r],color)<10)continue;
                    for(int b=y+low;b<=Math.Min(h-inset,y+high);b++)
                    {
                        if(p.Y>b+D(6)||!Near(data[(b-1)*w+l],color)||!Near(data[(b-1)*w+r-1],color)||
                           !Mostly(b-1,l,r,color,.88)||!Mostly(b,l,r,outer,.74)||!Mostly(b+inset-1,l,r,outer,.70))continue;
                        int bg=0,ink=0,edge=0,baseGray=Gray(color);
                        for(int j=y;j<b;j++)
                        {
                            if(Near(data[j*w+l-inset],outer))edge++;
                            if(Near(data[j*w+r+inset-1],outer))edge++;
                            for(int i=l;i<r;i++)
                            {
                                int c=data[j*w+i];
                                if(Near(c,color))bg++;
                                else if(Math.Abs(Gray(c)-baseGray)>60)ink++;
                            }
                        }
                        int total=len*(b-y);
                        if(edge<2*(b-y)*.65||bg<total*.36||ink<Math.Max(3,total*.009)||ink>total*.54)continue;
                        if(!knownItem)
                        {
                            // Without a text item insist on the bubble's padding.
                            // Ignore buttons and selection colours on the bare window.
                            int up=y-D(5),down=b+D(5);
                            if(!Mostly(up,l,r,outer,.70)||!Mostly(down,l,r,outer,.70))continue;
                            if(Difference(color,outer)<18)continue;
                            // A generic Qt window can also contain a search field,
                            // tabs and labels. Require a visible bubble boundary.
                            int above=y-D(13),below=b+D(13);
                            if(above<0||below>=h)continue;
                            int outside=data[above*w+mid];
                            if(Difference(outside,outer)<6||!Mostly(above,l,r,outside,.70)||
                               !Mostly(below,l,r,outside,.70))continue;
                        }
                        if(!best.IsEmpty)return Rectangle.Empty;
                        best=Rectangle.FromLTRB(l,y,r,b);
                        break;
                    }
                }
            }
            return best;
        }

        static bool Han(char c)=>c>='\u3400'&&c<='\u9fff';
        static string Words(OcrResult result)
        {
            if(result.Lines.Count!=1)return "";
            var line=new StringBuilder();
            double right=0;
            foreach(var word in result.Lines[0].Words)
            {
                var s=word.Text.Trim();
                if(s.Length==0)continue;
                if(line.Length!=0&&!Han(line[line.Length-1])&&!Han(s[0])&&
                   word.BoundingRect.Left-right>word.BoundingRect.Height*.18)line.Append(' ');
                line.Append(s);
                right=word.BoundingRect.Right;
            }
            return line.ToString().Trim();
        }

        [ThreadStatic]static OcrEngine engine;
        // Only the highlighted rectangle is copied into the OCR input. Do not keep
        // neighbouring characters, message context, the sender or chat title.
        internal static string Recognize(int[] data,int w,Rectangle rect,out string failure)
        {
            failure=NoText;
            if(data==null||rect.Width<2||rect.Height<5||rect.X<0||rect.Y<0||w<=0||rect.Right>w||
               rect.Bottom>data.Length/w)return "";
            try
            {
                if(engine==null)engine=OcrEngine.TryCreateFromUserProfileLanguages();
                if(engine==null){failure=NoEngine;return "";}
                int bg=Gray(data[w*rect.Top+rect.Left]);
                int dark=0,light=0;
                for(int y=rect.Y;y<rect.Bottom;y++)
                for(int x=rect.X;x<rect.Right;x++)
                {
                    int n=Gray(data[y*w+x])-bg;
                    if(n>50)light++;else if(n< -50)dark++;
                }
                bool invert=light>dark;
                // Resampling affects the local recognizer on very short runs.
                // Prefer two agreeing results. Never guess between conflicting
                // single hits at different scales.
                var answers=new HashSet<string>(StringComparer.Ordinal);
                var elapsed=System.Diagnostics.Stopwatch.StartNew();
                foreach(int height in new[]{44,50,64,48,38})
                {
                    if(elapsed.ElapsedMilliseconds>1000)break;
                    int width=(int)Math.Round((double)height*rect.Width/rect.Height);
                    int pad=height/2,sw=width+2*pad,sh=height+2*pad;
                    if(width<1||sw>OcrEngine.MaxImageDimension)continue;
                    byte[] bytes=new byte[sw*sh];
                    try
                    {
                        for(int i=0;i<bytes.Length;i++)bytes[i]=255;
                        for(int y=0;y<height;y++)
                        {
                            int py=rect.Top+(int)((y+.5)*rect.Height/height);
                            for(int x=0;x<width;x++)
                            {
                                int px=rect.Left+(int)((x+.5)*rect.Width/width);
                                int d=(Gray(data[py*w+px])-bg)*(invert?1:-1);
                                int intensity=Math.Max(0,d-5)*255/Math.Max(40,(invert?255-bg:bg)-22);
                                bytes[(y+pad)*sw+x+pad]=(byte)(255-Math.Min(255,intensity));
                            }
                        }
                        using(var writer=new DataWriter())
                        {
                            writer.WriteBytes(bytes);
                            using(var bmp=SoftwareBitmap.CreateCopyFromBuffer(writer.DetachBuffer(),BitmapPixelFormat.Gray8,sw,sh,BitmapAlphaMode.Ignore))
                            {
                                var op=engine.RecognizeAsync(bmp);
                                var timer=System.Diagnostics.Stopwatch.StartNew();
                                try
                                {
                                    while(op.Status==AsyncStatus.Started)
                                    {
                                        if(timer.ElapsedMilliseconds>1200){op.Cancel();return "";}
                                        Thread.Sleep(5);
                                    }
                                    if(op.Status!=AsyncStatus.Completed)continue;
                                    string text=Words(op.GetResults());
                                    if(text.Length>0&&text.Length<=400&&!text.Contains("\ufffc")&&!text.Any(char.IsControl))
                                    {
                                        if(!answers.Add(text)){failure=null;return text;}
                                    }
                                }
                                finally{if(op.Status!=AsyncStatus.Started)op.Close();}
                            }
                        }
                    }
                    finally{Array.Clear(bytes,0,bytes.Length);}
                }
                if(answers.Count==1){failure=null;return answers.First();}
            }
            catch(Exception){engine=null;failure=NoEngine;}
            return "";
        }

        static bool Belongs(Source src,Rectangle box)
        {
            return src.Active&&src.At(new Point(box.Left,box.Top))&&src.At(new Point(box.Right-1,box.Top))&&
                src.At(new Point(box.Left,box.Bottom-1))&&src.At(new Point(box.Right-1,box.Bottom-1))&&
                src.At(new Point(box.Left+box.Width/2,box.Top+box.Height/2));
        }

        // A local, bounded strip of the active WeChat window, clipped further
        // to the item if available. The only image passed to OCR is the mark.
        internal static Selection Read(Source src,Point pointer,Rectangle item,Selection recheck,out string why)
        {
            why=Occluded;
            if(!Matches(src)||!src.Active||!src.At(pointer))return null;
            double scale=Win.Scale(pointer);
            if(!(scale>=.5&&scale<=8))return null;
            int half=Math.Min(2999,Win.Px(760,scale)),dy=Math.Min(295,Win.Px(44,scale));
            Rectangle area=new Rectangle(pointer.X-half,pointer.Y-dy,2*half+1,2*dy+1);
            area.Intersect(Win.Bounds(src.Handle));
            area.Intersect(System.Windows.Forms.Screen.FromPoint(pointer).Bounds);
            bool hasItem=!item.IsEmpty;
            if(hasItem)area.Intersect(item);
            if(!area.Contains(pointer)||area.Width<10||area.Height<10||area.Width*area.Height>1800000)return null;
            int[] pixels=new int[area.Width*area.Height];
            try
            {
                if(!CopyPixels(area,pixels))return null;
                var local=new Point(pointer.X-area.X,pointer.Y-area.Y);
                var box=Find(pixels,area.Width,area.Height,local,scale,hasItem);
                if(box.IsEmpty){why=NoMark;return null;}
                var absolute=box;
                absolute.Offset(area.Location);
                if(!Belongs(src,absolute))return null;
                // Recheck on timer ticks and clicks without
                // retaining imagery or recognizing the same crop repeatedly.
                ulong stamp=14695981039346656037UL;
                unchecked
                {
                    for(int y=box.Top;y<box.Bottom;y++)
                    for(int x=box.Left;x<box.Right;x++)
                        stamp=(stamp^(uint)(pixels[y*area.Width+x]&0xffffff))*1099511628211UL;
                }
                string id="chat.ocr."+stamp.ToString("X16");
                if(recheck!=null)
                {
                    if(recheck.FromOcr&&recheck.Source.Handle==src.Handle&&recheck.Source.Pid==src.Pid&&
                       recheck.Anchor==absolute&&recheck.Identity==id&&Belongs(src,absolute))return recheck;
                    return null;
                }
                string text=Recognize(pixels,area.Width,box,out why);
                if(text==""||!Belongs(src,absolute))return null;
                var gap=Rectangle.Inflate(absolute,0,Win.Px(12,scale));
                return new Selection{Source=src,Anchor=absolute,Clearance=gap,Text=text,Identity=id,Inferred=true,FromOcr=true};
            }
            finally{Array.Clear(pixels,0,pixels.Length);}
        }
    }
}
