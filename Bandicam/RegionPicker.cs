using System;
using System.Drawing;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace Bandicam
{
    internal sealed class RegionPicker : Form
    {
        private readonly Rectangle desktop;
        private readonly Bitmap snapshot;
        private Point start;
        private Rectangle selection;
        private bool dragging;
        private Size fixedSize;
        private List<KeyValuePair<WindowSource, Rectangle>> windows;
        private KeyValuePair<WindowSource, Rectangle> target;

        private RegionPicker(Rectangle desktop, Bitmap snapshot)
        {
            this.desktop = desktop;
            this.snapshot = snapshot;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            KeyPreview = true;
            Cursor = Cursors.Cross;
            MaximumSize = desktop.Size;
            Bounds = desktop;
            Text = "Pilih area rekaman";
        }

        public static Rectangle? Pick(IWin32Window owner, Size fixedSize = default(Size))
        {
            var desktop = SystemInformation.VirtualScreen;
            using (var image = CaptureSources.CaptureDesktop(desktop, false))
            using (var picker = new RegionPicker(desktop, image))
            {
                picker.fixedSize = fixedSize;
                if (picker.ShowDialog(owner) != DialogResult.OK) return null;
                var region = picker.selection;
                region.Offset(desktop.Location);
                return region;
            }
        }

        internal static WindowSource PickWindow(IntPtr exclude, out Rectangle? crop)
        {
            crop = null;
            var desktop = SystemInformation.VirtualScreen;
            var targets = new List<KeyValuePair<WindowSource, Rectangle>>();
            foreach (var window in CaptureSources.GetWindows(exclude, true))
            {
                try
                {
                    var bounds = CaptureSources.WindowClientBounds(window);
                    bounds.Offset(-desktop.X, -desktop.Y);
                    targets.Add(new KeyValuePair<WindowSource, Rectangle>(window, bounds));
                }
                catch (InvalidOperationException) { } // Window closed or minimized during enumeration.
            }
            if (targets.Count == 0) throw new InvalidOperationException("Tidak ada jendela yang dapat dipilih.");
            using (var image = CaptureSources.CaptureDesktop(desktop, false))
            using (var picker = new RegionPicker(desktop, image) { windows = targets })
            {
                if (picker.ShowDialog() != DialogResult.OK) return null;
                var chosen = picker.target;
                if (picker.selection != chosen.Value)
                {
                    var part = picker.selection;
                    part.Offset(-chosen.Value.X, -chosen.Value.Y);
                    crop = part;
                }
                return chosen.Key;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            // The initial window placement can be constrained to the owner's monitor.
            Bounds = desktop;
            UpdateSelection(PointToClient(Cursor.Position));
            Activate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Right) { DialogResult = DialogResult.Cancel; return; }
            if (e.Button != MouseButtons.Left) return;
            if (!fixedSize.IsEmpty) { UpdateSelection(e.Location); DialogResult = DialogResult.OK; return; }
            if (windows != null)
            {
                UpdateSelection(e.Location);
                if (target.Key == null) return;
            }
            start = e.Location;
            dragging = true;
            Capture = true;
            UpdateSelection(e.Location);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging || !fixedSize.IsEmpty || windows != null) UpdateSelection(e.Location);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!dragging || e.Button != MouseButtons.Left) return;
            UpdateSelection(e.Location);
            dragging = false;
            Capture = false;
            if (selection.Width >= 2 && selection.Height >= 2) DialogResult = DialogResult.OK;
            else { selection = Rectangle.Empty; Invalidate(); }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) DialogResult = DialogResult.Cancel;
        }

        private void UpdateSelection(Point current)
        {
            if (!fixedSize.IsEmpty)
            {
                selection = RecordingArea.Viewport(ClientRectangle, current, fixedSize);
                Invalidate(); return;
            }
            if (windows != null && !dragging)
            {
                target = windows.FirstOrDefault(w => w.Value.Contains(current));
                selection = target.Value;
                Invalidate(); return;
            }
            if (!dragging) return;
            var end = new Point(Math.Max(0, Math.Min(desktop.Width - 1, current.X)),
                Math.Max(0, Math.Min(desktop.Height - 1, current.Y)));
            selection = Rectangle.FromLTRB(Math.Min(start.X, end.X), Math.Min(start.Y, end.Y),
                Math.Max(start.X, end.X) + 1, Math.Max(start.Y, end.Y) + 1);
            if (windows != null)
                selection = selection.Width < 5 && selection.Height < 5 ? target.Value : Rectangle.Intersect(selection, target.Value);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.DrawImageUnscaled(snapshot, 0, 0);
            using (var shade = new SolidBrush(Color.FromArgb(115, 12, 18, 24)))
            using (var outside = new Region(ClientRectangle))
            {
                if (!selection.IsEmpty) outside.Exclude(selection);
                g.FillRegion(shade, outside);
            }
            if (!selection.IsEmpty)
            {
                using (var border = new Pen(Color.FromArgb(70, 220, 230), 2))
                    g.DrawRectangle(border, selection.X, selection.Y, selection.Width - 1, selection.Height - 1);
            }

            var message = windows != null ? "Klik jendela atau seret untuk memilih bagian jendela   ·   Esc untuk batal" :
                !fixedSize.IsEmpty ? string.Format("{0} × {1} px   ·   Klik untuk menempatkan area   ·   Esc untuk batal", fixedSize.Width, fixedSize.Height) : dragging
                ? string.Format("{0} × {1} px   ·   Lepaskan untuk memilih", selection.Width, selection.Height)
                : "Seret untuk memilih area   ·   Esc untuk batal";
            foreach (var screen in Screen.AllScreens)
            {
                var bounds = screen.Bounds;
                var size = TextRenderer.MeasureText(message, SystemFonts.MessageBoxFont);
                var badge = new Rectangle(bounds.Left - desktop.Left + (bounds.Width - size.Width - 28) / 2,
                    bounds.Top - desktop.Top + 18, size.Width + 28, size.Height + 14);
                using (var fill = new SolidBrush(Color.FromArgb(235, 21, 28, 36)))
                    g.FillRectangle(fill, badge);
                TextRenderer.DrawText(g, message, SystemFonts.MessageBoxFont, badge, Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }
        }
    }
}
