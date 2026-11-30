using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Bandicam
{
    internal sealed class FullscreenControlBar : Form
    {
        private readonly Label time = new Label();
        private readonly Button record, pause, shot;
        internal FullscreenControlBar(Func<Task> toggleRecord, Func<Task> togglePause, Func<Task> screenshot)
        {
            AutoScaleMode=AutoScaleMode.Dpi;
            FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual;
            ShowInTaskbar=false;
            TopMost=true;
            Text="Fullscreen controls";
            ClientSize=new Size(292,38);
            BackColor=Color.FromArgb(42,49,59);
            var layout=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=4,RowCount=1,Margin=Padding.Empty};
            foreach(int width in new[]{28,25,24,23}) layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,width));
            time.ForeColor=Color.White;time.Dock=DockStyle.Fill;time.TextAlign=ContentAlignment.MiddleCenter;
            record=MakeButton("REC",toggleRecord);pause=MakeButton("Pause",togglePause);shot=MakeButton("Image",screenshot);
            layout.Controls.Add(time,0,0);layout.Controls.Add(record,1,0);layout.Controls.Add(pause,2,0);layout.Controls.Add(shot,3,0);
            Controls.Add(layout);
        }

        private static Button MakeButton(string text,Func<Task> action)
        {
            var b=new Button {Text=text,FlatStyle=FlatStyle.Flat,ForeColor=Color.White,BackColor=Color.FromArgb(64,82,108),
                Dock=DockStyle.Fill,Margin=new Padding(1,3,1,3),AccessibleName=text};
            b.FlatAppearance.BorderSize=0;b.Click+=async (s,e)=>await action();return b;
        }

        internal void Place(Rectangle screen)
        {
            Location=new Point(screen.Left+(screen.Width-Width)/2,screen.Top+4);
        }

        internal void UpdateTransport(Button mainRecord,StudioButton mainPause,string elapsed)
        {
            record.Text=mainRecord.Text;record.Enabled=mainRecord.Enabled;
            pause.Text=mainPause.Icon==IconKind.Resume?"Resume":"Pause";pause.Enabled=mainPause.Enabled;
            time.Text=string.IsNullOrEmpty(elapsed)?"00:00:00":elapsed;
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { var p=base.CreateParams; p.ExStyle |= 0x08000080; return p; }
        }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            SetWindowDisplayAffinity(Handle,0x11);
        }
        [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(IntPtr hwnd,uint affinity);
    }
}
