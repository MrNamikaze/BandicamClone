using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Bandicam
{
    // Native ToolStrip cascading, focus and work-area placement with the recording palette.
    internal sealed class ScreenModeMenu : ContextMenuStrip
    {
        internal static readonly Color Background = Color.FromArgb(74, 105, 153);
        private readonly int dpi;
        private readonly bool topLevel;

        public ScreenModeMenu(int dpi, bool topLevel)
        {
            this.dpi = dpi;
            this.topLevel = topLevel;
            ShowImageMargin = ShowCheckMargin = false;
            Padding = new Padding(1);
            BackColor = Background;
            ForeColor = Color.White;
            Renderer = new MenuRenderer();
            Font = SystemFonts.MessageBoxFont;
        }

        internal ScreenMenuItem AddEntry(string title, Action action = null, IconKind icon = IconKind.None,
            bool tick = false, bool available = true, bool heading = false, int width = 248)
        {
            var item = new ScreenMenuItem(title, icon, dpi, topLevel, heading)
            {
                Size = new Size((topLevel ? 292 : width) * dpi / 96, (topLevel ? 68 : 39) * dpi / 96),
                Checked = tick, Enabled = available && !heading
            };
            if (action != null) item.Click += (s, e) => action();
            MinimumSize = new Size(Math.Max(MinimumSize.Width, item.Width + 1), 0);
            Items.Add(item);
            return item;
        }

        private sealed class MenuRenderer : ToolStripProfessionalRenderer
        {
            internal MenuRenderer() { RoundedEdges = false; }
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) { e.Graphics.Clear(Background); }
            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                using (var pen = new Pen(Color.FromArgb(40,53,70)))
                    e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width-1, e.ToolStrip.Height-1);
            }
        }
    }

    internal sealed class ScreenMenuItem : ToolStripMenuItem
    {
        private readonly IconKind symbol;
        private readonly float scale;
        private readonly bool root, heading;
        internal ScreenMenuItem(string title, IconKind symbol, int dpi, bool root, bool heading) : base(title)
        {
            this.symbol = symbol;
            this.root = root;
            this.heading = heading;
            scale = dpi / 96f;
            AutoSize = false;
            AutoToolTip = true;
            ToolTipText = title;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            bool hot = Selected || (HasDropDownItems && DropDown.Visible);
            g.Clear(heading ? Color.FromArgb(61,83,114) : hot ? Color.FromArgb(80,124,184) : ScreenModeMenu.Background);
            if (root && hot)
                using (var edge = new Pen(Color.FromArgb(111,157,218),2*scale))
                    g.DrawRectangle(edge,1,1,Width-3,Height-3);
            Color ink = Enabled || heading ? Color.White : Color.FromArgb(172,188,210);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int pad = (int)((root ? 80 : 32) * scale);
            if (Image != null)
            {
                var icon = (int)(19 * scale);
                g.DrawImage(Image, (int)(9 * scale), (Height-icon)/2, icon, icon);
            }
            else if (symbol != IconKind.None)
            {
                var transform = g.Save();
                float d = (root ? 41 : 17) * scale;
                g.TranslateTransform((root ? 23 : 8) * scale,(Height-d)/2);
                g.ScaleTransform(d/48f,d/48f);
                StudioButton.DrawSymbol(g, symbol, ink);
                g.Restore(transform);
            }
            if (Checked)
            {
                using (var pen = new Pen(ink, 2*scale))
                {
                    float y = Height/2f;
                    g.DrawLines(pen, new[] { new PointF(9*scale,y),new PointF(13*scale,y+4*scale),new PointF(21*scale,y-5*scale) });
                }
            }
            var textBounds = new Rectangle(pad,0,Math.Max(1,Width-pad-(int)((root?20:9)*scale)),Height);
            TextRenderer.DrawText(g, Text, Font, textBounds, ink, TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            if (HasDropDownItems)
            {
                float x=Width-12*scale,y=Height/2f;
                using(var pen=new Pen(ink,2*scale)) g.DrawLines(pen,new[]{new PointF(x-2*scale,y-3*scale),new PointF(x+scale,y),new PointF(x-2*scale,y+3*scale)});
            }
        }
    }
}
