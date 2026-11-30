using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Bandicam
{
    internal enum IconKind
    {
        None,
        Area,
        Screen,
        Window,
        Device,
        Game,
        Audio,
        Home,
        General,
        Video,
        Image,
        About,
        Folder,
        Clock,
        Pin,
        Camera,
        Speaker,
        Cursor,
        Text,
        Pause,
        Resume,
        Record,
        Shot,
        Down,
        Up,
        Minimize,
        Maximize,
        Close,
        Grid,
        Chat,
        FindArea,
        AroundMouse
    }

    internal enum ButtonLayout
    {
        Icon,
        Tile,
        Navigation,
        Tab
    }

    internal sealed class StudioButton : Button
    {
        internal IconKind Icon;
        internal ButtonLayout Style;
        internal bool Selected;
        internal int SymbolSize = 24;
        private bool hover, pressed;
        internal StudioButton(IconKind icon, string label = "", ButtonLayout style = ButtonLayout.Icon)
        {
            Icon = icon;
            Style = style;
            Text = label;
            AccessibleName = label;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Dock = DockStyle.Fill;
            Margin = Padding.Empty;
            Cursor = Cursors.Hand;
            TabStop = true;
            UseVisualStyleBackColor = false;
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hover = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hover = pressed = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            pressed = true;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            pressed = false;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var back = BackColor;
            if (Enabled && pressed)
                back = ControlPaint.Dark(back, .12f);
            else if (Enabled && hover)
                back = ControlPaint.Light(back, .13f);
            g.Clear(back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var ink = Enabled ? ForeColor : Color.FromArgb(111, 120, 133);
            float scale = g.DpiX / 96f;
            int size = Math.Max(1, (int)(SymbolSize * scale));
            int x = (Width - size) / 2, y = (Height - size) / 2;
            Rectangle textBounds = ClientRectangle;
            TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter;
            if (Style == ButtonLayout.Tile)
            {
                y -= (int)(13 * scale);
                textBounds = new Rectangle(0, y + size + (int)(7 * scale), Width, (int)(32 * scale));
            }
            else if (Style == ButtonLayout.Navigation)
            {
                x = (int)(17 * scale);
                int left = x + size + (int)(12 * scale);
                textBounds = new Rectangle(left, 0, Math.Max(0, Width - left), Height);
                flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter;
            }

            if (Icon == IconKind.Record)
            {
                int d = Math.Min(Width, Height) - (int)(6 * scale);
                if (d > 4)
                {
                    if (Enabled)
                        using (var fill = new SolidBrush(Color.FromArgb(212, 50, 54)))
                            g.FillEllipse(fill, (Width - d) / 2, (Height - d) / 2, d - 1, d - 1);
                    using (var pen = new Pen(Color.FromArgb(225, 54, 59), 4 * scale))
                        g.DrawEllipse(pen, (Width - d) / 2, (Height - d) / 2, d - 1, d - 1);
                }
            }
            else if (Icon != IconKind.None)
            {
                var save = g.Save();
                g.TranslateTransform(x, y);
                g.ScaleTransform(size / 48f, size / 48f);
                DrawSymbol(g, Icon, ink);
                g.Restore(save);
            }

            if (Style != ButtonLayout.Icon || Icon == IconKind.Record)
                TextRenderer.DrawText(g, Text, Font, textBounds, ink, flags | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (Selected && Style == ButtonLayout.Tile)
                using (var pen = new Pen(Color.FromArgb(130, 184, 251), 2 * scale))
                    g.DrawRectangle(pen, 1, 1, Width - 3, Height - 3);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -4, -4), ink, back);
        }

        internal static void DrawSymbol(Graphics g, IconKind icon, Color color)
        {
            using (var p = new Pen(color, 3.3f)
            {
                LineJoin = LineJoin.Round,
                StartCap = LineCap.Round,
                EndCap = LineCap.Round
            }

            )
            using (var b = new SolidBrush(color))
            {
                switch (icon)
                {
                    case IconKind.FindArea:
                        g.DrawLines(p, new[] { new Point(23,32),new Point(4,32),new Point(4,8),new Point(39,8),new Point(39,17) });
                        g.DrawEllipse(p,24,20,15,15); g.DrawLine(p,37,33,46,42);
                        break;
                    case IconKind.AroundMouse:
                        p.DashStyle=DashStyle.Dot;
                        g.DrawRectangle(p,4,7,37,32);
                        g.FillPolygon(b,new[]{new Point(17,16),new Point(34,30),new Point(26,30),new Point(30,39),new Point(25,41),new Point(21,32),new Point(17,37)});
                        break;
                    case IconKind.Area:
                    case IconKind.Screen:
                    case IconKind.Window:
                        g.DrawRectangle(p, 3, 8, 38, 25);
                        if (icon == IconKind.Screen)
                            g.FillPolygon(b, new[] { new Point(21, 33), new Point(27, 33), new Point(31, 41), new Point(17, 41) });
                        else if (icon == IconKind.Area)
                        {
                            g.FillPolygon(b, new[] { new Point(25, 18), new Point(38, 18), new Point(25, 31) });
                            g.DrawLine(p, 28, 21, 45, 39);
                        }
                        else
                        {
                            g.DrawArc(p, 31, 22, 13, 15, 180, 180);
                            g.FillRectangle(b, 28, 29, 19, 14);
                        }

                        break;
                    case IconKind.Device:
                        g.DrawRectangle(p, 3, 10, 42, 22);
                        g.DrawEllipse(p, 27, 14, 13, 13);
                        g.FillEllipse(b, 9, 17, 6, 6);
                        g.DrawLine(p, 12, 38, 36, 38);
                        break;
                    case IconKind.Game:
                        using (var shape = new GraphicsPath())
                        {
                            shape.AddBezier(4, 24, 6, 8, 12, 8, 21, 13);
                            shape.AddLine(21, 13, 28, 13);
                            shape.AddBezier(28, 13, 37, 7, 42, 11, 45, 26);
                            shape.AddBezier(45, 26, 52, 47, 39, 42, 31, 30);
                            shape.AddLine(31, 30, 18, 30);
                            shape.AddBezier(18, 30, 8, 43, -1, 45, 4, 24);
                            shape.CloseFigure();
                            g.FillPath(b, shape);
                        }

                        using (var cut = new Pen(Color.FromArgb(62, 77, 96), 3))
                        {
                            g.DrawLine(cut, 10, 21, 20, 21);
                            g.DrawLine(cut, 15, 16, 15, 26);
                            g.DrawEllipse(cut, 31, 17, 2, 2);
                            g.DrawEllipse(cut, 37, 22, 2, 2);
                        }

                        break;
                    case IconKind.Audio:
                        g.FillEllipse(b, 18, 5, 12, 15);
                        g.FillRectangle(b, 18, 12, 12, 12);
                        g.FillEllipse(b, 18, 16, 12, 14);
                        g.DrawArc(p, 12, 13, 24, 23, 0, 180);
                        g.DrawLine(p, 24, 36, 24, 41);
                        g.DrawLine(p, 17, 42, 31, 42);
                        g.DrawArc(p, 2, 9, 12, 25, 115, 130);
                        g.DrawArc(p, 34, 9, 12, 25, -64, 130);
                        break;
                    case IconKind.Folder:
                        g.FillPolygon(b, new[] { new Point(3, 10), new Point(19, 10), new Point(23, 15), new Point(42, 15), new Point(42, 20), new Point(7, 20), new Point(4, 35) });
                        g.FillPolygon(b, new[] { new Point(10, 22), new Point(46, 22), new Point(41, 38), new Point(6, 38) });
                        break;
                    case IconKind.Clock:
                        g.DrawEllipse(p, 5, 5, 38, 38);
                        g.DrawLine(p, 24, 12, 24, 24);
                        g.DrawLine(p, 24, 24, 34, 24);
                        break;
                    case IconKind.Camera:
                        g.DrawEllipse(p, 10, 5, 27, 27);
                        g.DrawEllipse(p, 17, 12, 13, 13);
                        g.DrawLine(p, 24, 32, 24, 38);
                        g.DrawLine(p, 10, 40, 38, 40);
                        break;
                    case IconKind.Home:
                        g.FillPolygon(b, new[] { new Point(1, 23), new Point(24, 3), new Point(47, 23), new Point(40, 23), new Point(40, 43), new Point(28, 43), new Point(28, 30), new Point(20, 30), new Point(20, 43), new Point(8, 43), new Point(8, 23) });
                        break;
                    default:
                        DrawFontIcon(g, icon, color);
                        break;
                }
            }
        }

        private static void DrawFontIcon(Graphics g, IconKind icon, Color color)
        {
            string glyph;
            switch (icon)
            {
                case IconKind.General:
                    glyph = "\uE713";
                    break;
                case IconKind.Video:
                    glyph = "\uE714";
                    break;
                case IconKind.Image:
                    glyph = "\uEB9F";
                    break;
                case IconKind.About:
                    glyph = "\uE946";
                    break;
                case IconKind.Pin:
                    glyph = "\uE718";
                    break;
                case IconKind.Speaker:
                    glyph = "\uE767";
                    break;
                case IconKind.Cursor:
                    glyph = "\uE7C9";
                    break;
                case IconKind.Text:
                    glyph = "\uE8D2";
                    break;
                case IconKind.Pause:
                    glyph = "\uE769";
                    break;
                case IconKind.Resume:
                    glyph = "\uE768";
                    break;
                case IconKind.Shot:
                    glyph = "\uE722";
                    break;
                case IconKind.Down:
                    glyph = "\uE70D";
                    break;
                case IconKind.Up:
                    glyph = "\uE70E";
                    break;
                case IconKind.Minimize:
                    glyph = "\uE921";
                    break;
                case IconKind.Maximize:
                    glyph = "\uE922";
                    break;
                case IconKind.Close:
                    glyph = "\uE8BB";
                    break;
                case IconKind.Grid:
                    glyph = "\uE80A";
                    break;
                default:
                    glyph = "\uE8BD";
                    break;
            }

            using (var font = new Font("Segoe MDL2 Assets", 40, GraphicsUnit.Pixel))
            using (var brush = new SolidBrush(color))
            using (var format = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center
            }

            )
                g.DrawString(glyph, font, brush, new RectangleF(-3, -2, 54, 52), format);
        }
    }
}
