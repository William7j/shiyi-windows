using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Shiyi
{
    // A native, non-activating surface. Even the expanded menu never takes focus
    // away from the document whose selection it represents.
    sealed class Toolbar : Form
    {
        sealed class Item
        {
            public string Id,Label;
            public Rectangle Box;
            public Item(string id,string label,Rectangle area){Id=id;Label=label;Box=area;}
        }
        readonly List<Item> items=new List<Item>();
        readonly Icon book;
        readonly Action<string> choose;
        readonly Preferences prefs;
        Selection hit;
        string hover="",down="";
        bool small,open,dark;
        double scale=1;
        int barY;
        public Toolbar(Preferences settings,Icon logo,Action<string> action)
        {
            prefs=settings;book=logo;choose=action;
            Text="拾义 · 划词工具条";
            AutoScaleMode=AutoScaleMode.None;
            FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;
            StartPosition=FormStartPosition.Manual;
            DoubleBuffered=true;Cursor=Cursors.Hand;
            SetStyle(ControlStyles.Selectable,false);
            MouseLeave+=(s,e)=>{hover="";Invalidate();};
        }
        protected override bool ShowWithoutActivation=>true;
        protected override CreateParams CreateParams
        {
            get
            {
                var cp=base.CreateParams;
                cp.ExStyle|=0x08000000|0x80; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
                cp.ClassStyle|=0x00020000;
                return cp;
            }
        }
        protected override void WndProc(ref Message m)
        {
            if(m.Msg==0x21){m.Result=new IntPtr(3);return;}
            base.WndProc(ref m);
        }
        int Sc(int x)=>Win.Px(x,scale);
        static GraphicsPath Round(Rectangle r,int radius)
        {
            int d=Math.Min(Math.Min(r.Width,r.Height),2*radius);
            var path=new GraphicsPath();
            path.AddArc(r.X,r.Y,d,d,180,90);path.AddArc(r.Right-d,r.Y,d,d,270,90);
            path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.X,r.Bottom-d,d,d,90,90);
            path.CloseFigure();return path;
        }
        internal void Present(Selection selection,bool asIcon)
        {
            hit=selection;small=asIcon;open=false;dark=prefs.Dark;
            scale=Win.Scale(hit.Anchor.Location);
            Arrange();
            if(!Visible)Show();
            Win.SetWindowPos(Handle,new IntPtr(-1),Left,Top,Width,Height,0x0010|0x0040);
            Update();
        }
        internal void Dismiss()
        {
            if(Visible)Hide();
            hit=null;hover=down="";
        }
        void Arrange()
        {
            items.Clear();hover=down="";
            var work=Screen.FromRectangle(hit.Anchor).WorkingArea;
            int height=Sc(small?38:42),width=Sc(small?38:214),gap=Sc(8);
            barY=0;
            // Keep the menu and its shadow outside the message row. A recheck
            // must see the same highlight that was visible on mouse release.
            Rectangle avoid=hit.Clearance.IsEmpty?hit.Anchor:hit.Clearance;
            int top=avoid.Top-work.Top, bottom=work.Bottom-avoid.Bottom;
            if(open)
            {
                var actions=new List<KeyValuePair<string,string>>{
                    new KeyValuePair<string,string>("example","举例"),new KeyValuePair<string,string>("deeper","深入"),
                    new KeyValuePair<string,string>("before","前置知识"),new KeyValuePair<string,string>("translate","翻译"),
                    new KeyValuePair<string,string>("direct","直接问")};
                actions.AddRange(prefs.Actions());
                actions.Add(new KeyValuePair<string,string>("options","设置"));
                actions.Add(new KeyValuePair<string,string>("pause","暂停当前应用划词"));
                int row=Sc(33),pad=Sc(6);
                int capacity=Math.Max(3,(Math.Max(top,bottom)-height-2*gap-2*pad)/row);
                int cols=(actions.Count+capacity-1)/capacity;
                int rows=(actions.Count+cols-1)/cols;
                int col=Math.Min(Sc(202),(work.Width-2*pad)/cols);
                width=Math.Max(width,col*cols+2*pad);
                int extra=rows*row+pad*2;
                height+=extra;
                barY=height+gap>bottom && top>bottom?extra:0;
                for(int i=0;i<actions.Count;i++)
                {
                    var area=new Rectangle(pad+(i/rows)*col,(barY>0?0:Sc(42))+pad+(i%rows)*row,col,row);
                    items.Add(new Item(actions[i].Key,actions[i].Value,area));
                }
            }
            if(small)items.Add(new Item("expand","",new Rectangle(0,0,width,height)));
            else
            {
                int unit=(width-Sc(8))/3;
                int x=Sc(4);
                items.Add(new Item("explain","解释",new Rectangle(x,barY+Sc(4),unit,Sc(34))));
                items.Add(new Item("relate","关联",new Rectangle(x+unit,barY+Sc(4),unit,Sc(34))));
                items.Add(new Item("more","更多",new Rectangle(x+unit*2,barY+Sc(4),unit,Sc(34))));
            }
            var target=Placement.Near(avoid,new Size(width,height),work,gap,false);
            // Edge shows its own vertical text menu above the selection.
            if((open&&barY==0||hit.Source.App=="msedge.exe") && bottom>=height+gap)
                target.Y=avoid.Bottom+gap;
            Bounds=target;
            using(var outline=Round(ClientRectangle,Sc(13)))
            {
                var old=Region;Region=new Region(outline);old?.Dispose();
            }
            BackColor=dark?Color.FromArgb(46,40,36):Color.White;
            Invalidate();
        }
        string At(Point p)=>items.FirstOrDefault(b=>b.Box.Contains(p))?.Id??"";
        protected override void OnMouseMove(MouseEventArgs e)
        {
            string next=At(e.Location);
            if(next!=hover){hover=next;Invalidate();}
            base.OnMouseMove(e);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if(e.Button==MouseButtons.Left)down=At(e.Location);
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            string action=At(e.Location);
            if(hit==null||action==""||down!=action||e.Button!=MouseButtons.Left)return;
            down="";
            if(action=="expand"){small=false;Arrange();return;}
            if(action=="more"){open=!open;Arrange();return;}
            choose(action);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            Color accent=dark?Color.FromArgb(255,184,129):Color.FromArgb(160,67,11);
            Color ink=dark?Color.FromArgb(248,241,235):Color.FromArgb(56,51,46);
            Color line=dark?Color.FromArgb(82,70,60):Color.FromArgb(232,222,211);
            using(var border=new Pen(line,1.25f))
            using(var outline=Round(new Rectangle(0,0,Width-1,Height-1),Sc(13)))
            using(var font=new Font("Microsoft YaHei UI",Sc(13),FontStyle.Regular,GraphicsUnit.Pixel))
            using(var bold=new Font("Microsoft YaHei UI",Sc(13),FontStyle.Bold,GraphicsUnit.Pixel))
            using(var wash=new SolidBrush(dark?Color.FromArgb(80,48,32):Color.FromArgb(255,236,219)))
            {
                g.DrawPath(border,outline);
                if(open){int y=barY>0?barY:Sc(42);g.DrawLine(border,Sc(8),y,Width-Sc(8),y);}
                foreach(var b in items)
                {
                    var r=b.Box;
                    bool selected=hover==b.Id || open&&b.Id=="more";
                    var color=selected||b.Id=="explain"?accent:ink;
                    if(selected)using(var area=Round(r,Sc(9)))g.FillPath(wash,area);
                    if(b.Id=="expand"){g.DrawIcon(book,new Rectangle(Sc(7),Sc(7),Sc(24),Sc(24)));continue;}
                    bool main=b.Id=="explain"||b.Id=="relate"||b.Id=="more";
                    int y=r.Top+r.Height/2;
                    if(main)
                    {
                        int x=r.Left+(r.Width-Sc(49))/2;
                        using(var pen=new Pen(color,1.55f*(float)scale){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})
                        {
                            if(b.Id=="explain")
                            {
                                var state=g.Save();g.TranslateTransform(x,y);g.ScaleTransform((float)scale,(float)scale);
                                g.DrawPolygon(pen,new[]{new Point(1,-6),new Point(5,-6),new Point(8,-4),new Point(11,-6),new Point(15,-6),new Point(15,5),new Point(11,5),new Point(8,7),new Point(5,5),new Point(1,5)});
                                g.DrawLine(pen,8,-4,8,7);g.Restore(state);
                            }
                            else if(b.Id=="relate")
                            {
                                var state=g.Save();g.TranslateTransform(x+Sc(8),y);g.RotateTransform(-43);g.ScaleTransform((float)scale,(float)scale);
                                g.DrawArc(pen,-9,-3.5f,8,7,80,200);g.DrawArc(pen,1,-3.5f,8,7,260,200);g.DrawLine(pen,-4,0,4,0);g.Restore(state);
                            }
                            else
                            {
                                g.DrawLines(pen,new[]{new Point(x+Sc(38),y-Sc(2)),new Point(x+Sc(42),y+Sc(2)),new Point(x+Sc(46),y-Sc(2))});
                            }
                        }
                        r.X=x+(b.Id=="more"?Sc(1):Sc(21));r.Width=Sc(36);
                    }
                    else {r.X+=Sc(12);r.Width-=Sc(18);}
                    TextRenderer.DrawText(g,b.Label,b.Id=="explain"?bold:font,r,color,TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine);
                }
            }
        }
    }
}
