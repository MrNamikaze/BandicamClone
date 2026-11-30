using System;
using System.Drawing;

namespace Bandicam
{
    internal static class RecordingArea
    {
        internal static Rectangle Viewport(Rectangle desktop, Point pointer, Size size)
        {
            if (size.Width < 2 || size.Height < 2 || size.Width > desktop.Width || size.Height > desktop.Height)
                throw new ArgumentOutOfRangeException("size", "Ukuran area harus muat di desktop.");
            return new Rectangle(Math.Max(desktop.Left, Math.Min(desktop.Right - size.Width, pointer.X - size.Width / 2)),
                Math.Max(desktop.Top, Math.Min(desktop.Bottom - size.Height, pointer.Y - size.Height / 2)), size.Width, size.Height);
        }

    }
}
