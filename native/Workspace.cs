using System;
using System.Drawing;
using System.Windows.Forms;

namespace Shiyi
{
    // Native host preserves a separate WebView, message scope and in-flight
    // requests for each section. Only independent reader panels are top-level.
    sealed class Workspace : Form
    {
        internal ReaderWindow ActivePage { get; private set; }
        readonly Desktop app;
        internal Workspace(Desktop owner)
        {
            app=owner;
            Icon=owner.Logo;
            AutoScaleMode=AutoScaleMode.None;
            StartPosition=FormStartPosition.Manual;
            var p=Cursor.Position;
            var area=Screen.FromPoint(p).WorkingArea;
            int D(int v)=>Win.Px(v,Win.Scale(p));
            MinimumSize=new Size(Math.Min(area.Width,D(460)),Math.Min(area.Height,D(440)));
            int w=D(1030),h=D(810);
            Bounds=Placement.Fit(new Rectangle(area.Left+(area.Width-w)/2,area.Top+(area.Height-h)/2,w,h),area);
            BackColor=owner.Prefs.Dark?Color.FromArgb(36,33,31):Color.FromArgb(250,248,245);
            FormClosing+=(s,e)=>{
                if(e.CloseReason==CloseReason.UserClosing && !app.Quitting)
                {
                    e.Cancel=true;
                    Hide();
                }
            };
            VisibleChanged+=(s,e)=>ActivePage?.Signal("active",Visible);
        }

        protected override void WndProc(ref Message m)
        {
            if(m.Msg==0x10&&!app.Quitting){Hide();return;}
            base.WndProc(ref m);
        }
        internal void SelectPage(ReaderWindow page)
        {
            if(page.Parent==null)
            {
                page.TopLevel=false;
                page.FormBorderStyle=FormBorderStyle.None;
                page.Dock=DockStyle.Fill;
                Controls.Add(page);
            }
            if(ActivePage!=page)
            {
                ActivePage?.Signal("active",false);
                ActivePage?.Hide();
                ActivePage=page;
            }
            Text=page.Text;
            if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
            if(!Visible)Show();
            page.Show();
            page.BringToFront();
            Activate();
            Win.SetForegroundWindow(Handle);
            Win.Style(Handle,app.Prefs.Dark,false);
            page.FocusView();
            page.Signal("active",true);
        }
    }
}
