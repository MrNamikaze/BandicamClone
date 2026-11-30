using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Bandicam
{
    internal sealed class MonitorSource
    {
        public string DeviceName { get; private set; }
        public bool Primary { get; private set; }
        public Rectangle Bounds { get; private set; }
        public string Label { get; private set; }
        public bool AllDisplays { get { return DeviceName == "*"; } }

        internal MonitorSource(Rectangle virtualBounds)
        {
            DeviceName = "*";
            Bounds = virtualBounds;
            Label = "All display";
        }

        internal MonitorSource(Screen screen)
        {
            DeviceName = screen.DeviceName;
            Primary = screen.Primary;
            Bounds = screen.Bounds;
            string number = Regex.Match(DeviceName, @"\d+$").Value;
            Label = string.Format("Monitor {0} · {1} × {2}{3}", number, Bounds.Width,
                Bounds.Height, Primary ? " (utama)" : "");
        }

        public override string ToString() { return Label; }
    }

    internal sealed class CaptureDevice
    {
        public string Name { get; private set; }
        public string InputName { get; internal set; }
        public CaptureDevice(string name) { Name = InputName = name; }
        public override string ToString() { return Name; }
    }

    internal sealed class CaptureDevices
    {
        public List<CaptureDevice> Video { get; } = new List<CaptureDevice>();
        public List<CaptureDevice> Audio { get; } = new List<CaptureDevice>();
    }

    internal sealed class WindowSource
    {
        public IntPtr Handle { get; private set; }
        public string Title { get; private set; }
        internal uint ProcessId { get; private set; }

        internal WindowSource(IntPtr handle, string title, uint processId)
        {
            Handle = handle;
            Title = title;
            ProcessId = processId;
        }

        public override string ToString() { return Title; }
    }

    internal sealed class ImageOutputOptions
    {
        public int JpegQuality = 95;
        public string LogoPath;
        public int LogoWidthPercent = 15;
    }

    internal static class CaptureSources
    {
        public static void EnableDpiAwareness()
        {
            try
            {
                if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return;
            }
            catch (EntryPointNotFoundException) { }

            try
            {
                if (SetProcessDpiAwareness(2) == 0) return;
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            SetProcessDPIAware();
        }

        public static MonitorSource[] GetMonitors()
        {
            return Screen.AllScreens.Select(screen => new MonitorSource(screen))
                .OrderByDescending(screen => screen.Primary).ThenBy(screen => screen.DeviceName)
                .ToArray();
        }

        public static WindowSource[] GetWindows(IntPtr exclude, bool frontToBack = false)
        {
            var results = new List<WindowSource>();
            IntPtr shell = GetShellWindow();
            EnumWindows((window, ignored) =>
            {
                const int extendedStyle = -20, toolWindow = 0x80;
                if (window == exclude || window == shell || !IsWindowVisible(window) ||
                    (GetWindowLong(window, extendedStyle) & toolWindow) != 0 || IsCloaked(window))
                    return true;
                int length = GetWindowTextLength(window);
                if (length == 0) return true;
                var title = new StringBuilder(length + 1);
                uint processId;
                if (GetWindowText(window, title, title.Capacity) > 0 &&
                    GetWindowThreadProcessId(window, out processId) != 0)
                    results.Add(new WindowSource(window, title.ToString(), processId));
                return true;
            }, IntPtr.Zero);
            return frontToBack ? results.ToArray() : results.OrderBy(window => window.Title, StringComparer.CurrentCultureIgnoreCase).ToArray();
        }

        internal static Rectangle WindowClientBounds(WindowSource window)
        {
            var size = GetWindowClientSize(window);
            Point origin = Point.Empty;
            if (!ClientToScreen(window.Handle, ref origin)) throw new InvalidOperationException("Posisi jendela tidak tersedia.");
            return new Rectangle(origin, size);
        }

        internal static Bitmap WindowIcon(WindowSource window)
        {
            const int smallClassIcon = -34, classIcon = -14;
            foreach (int index in new[] { smallClassIcon, classIcon })
            {
                IntPtr handle = IntPtr.Size == 8 ? GetClassLongPtr(window.Handle,index) : new IntPtr(GetClassLong(window.Handle,index));
                if (handle != IntPtr.Zero)
                {
                    try { return Icon.FromHandle(handle).ToBitmap(); }
                    catch (ArgumentException) { }
                }
            }
            return null;
        }

        private static bool IsCloaked(IntPtr window)
        {
            int cloaked;
            const int cloakedAttribute = 14;
            return DwmGetWindowAttribute(window, cloakedAttribute, out cloaked, sizeof(int)) == 0 && cloaked != 0;
        }

        public static Size GetWindowClientSize(WindowSource window)
        {
            uint processId;
            NativeRect client;
            if (window == null || GetWindowThreadProcessId(window.Handle, out processId) == 0 ||
                processId != window.ProcessId || !IsWindowVisible(window.Handle) || IsCloaked(window.Handle))
                throw new InvalidOperationException("Jendela sudah ditutup atau tidak tersedia. Pilih ulang jendela.");
            if (IsIconic(window.Handle))
                throw new InvalidOperationException("Pulihkan jendela yang diminimalkan sebelum memulai tangkapan.");
            if (!GetClientRect(window.Handle, out client) || client.Right <= 0 || client.Bottom <= 0)
                throw new InvalidOperationException("Area jendela tidak dapat dibaca.");
            return new Size(client.Right, client.Bottom);
        }

        public static void SaveWindowScreenshot(string path, WindowSource window, Rectangle? crop = null,
            bool includeCursor = false, ImageOutputOptions settings = null)
        {
            var size = GetWindowClientSize(window);
            using (var image = new Bitmap(size.Width, size.Height, PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(image))
                {
                    DrawWindow(window, g);
                    if (includeCursor && GetAncestor(WindowFromPoint(Cursor.Position), 2) == window.Handle)
                        DrawCursor(g, WindowClientBounds(window).Location);
                }
                if (crop.HasValue)
                {
                    if (!new Rectangle(Point.Empty, size).Contains(crop.Value))
                        throw new InvalidOperationException("Ukuran jendela berubah. Pilih ulang area.");
                    using (var part = image.Clone(crop.Value, image.PixelFormat)) SaveImage(path, part, settings);
                }
                else SaveImage(path, image, settings);
            }
        }

        internal static void DrawWindow(WindowSource window, Graphics graphics)
        {
            if (IsHungAppWindow(window.Handle))
                throw new InvalidOperationException("Jendela tidak merespons permintaan tangkapan.");
            var dc = graphics.GetHdc();
            try
            {
                const int clientOnly = 1, renderFullContent = 2;
                if (!PrintWindow(window.Handle, dc, clientOnly | renderFullContent) &&
                    !PrintWindow(window.Handle, dc, clientOnly))
                    throw new InvalidOperationException("Jendela tidak dapat mengirim gambar.");
            }
            finally { graphics.ReleaseHdc(dc); }
        }

        public static Task<CaptureDevices> GetDevicesAsync()
        {
            return Task.Run(() =>
            {
                NAudio.MediaFoundation.MediaFoundationApi.Startup();
                var devices = new CaptureDevices();
                foreach (var camera in ScreenRecorderLib.Recorder.GetSystemVideoCaptureDevices())
                    devices.Video.Add(new CaptureDevice(camera.FriendlyName) { InputName = camera.DeviceName });
                foreach (var mic in ScreenRecorderLib.Recorder.GetSystemAudioCaptureDevices())
                    devices.Audio.Add(new CaptureDevice(mic.FriendlyName) { InputName = mic.DeviceName });
                return devices;
            });
        }

        internal static Rectangle WindowCaptureRect(WindowSource window, Rectangle? crop)
        {
            var client = WindowClientBounds(window);
            NativeRect frame;
            if (DwmGetWindowAttribute(window.Handle, 9, out frame, Marshal.SizeOf(typeof(NativeRect))) < 0)
                throw new InvalidOperationException("Batas bingkai jendela tidak tersedia.");
            var area = crop ?? new Rectangle(Point.Empty, client.Size);
            if (!new Rectangle(Point.Empty, client.Size).Contains(area))
                throw new InvalidOperationException("Ukuran jendela berubah. Pilih ulang area.");
            area.Offset(client.Left - frame.Left, client.Top - frame.Top);
            return area;
        }

        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out NativeRect rect, int bytes);

        internal static Bitmap CaptureDesktop(Rectangle bounds, bool includeCursor)
        {
            if (bounds.Width < 1 || bounds.Height < 1 || !SystemInformation.VirtualScreen.Contains(bounds))
                throw new ArgumentException("Area tangkapan berada di luar layar yang tersedia.");
            var image = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb);
            try
            {
                using (var graphics = Graphics.FromImage(image))
                {
                    graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
                    if (includeCursor) DrawCursor(graphics, bounds.Location);
                }
                return image;
            }
            catch
            {
                image.Dispose();
                throw;
            }
        }

        public static void SaveScreenshot(string path, Rectangle bounds, bool includeCursor, ImageOutputOptions settings = null)
        {
            using (var image = CaptureDesktop(bounds, includeCursor))
                SaveImage(path, image, settings);
        }

        private static void SaveImage(string path, Bitmap image, ImageOutputOptions settings)
        {
            if (settings != null && !string.IsNullOrEmpty(settings.LogoPath))
            {
                using (var logo = Image.FromFile(settings.LogoPath))
                using (var graphics = Graphics.FromImage(image))
                {
                    int margin = Math.Min(12, Math.Min(image.Width, image.Height) / 20);
                    double scale = Math.Min((image.Width - 2*margin) * Math.Min(100, Math.Max(1, settings.LogoWidthPercent)) / (100.0*logo.Width),
                        (image.Height - 2*margin) / (double)logo.Height);
                    int width = Math.Max(1, (int)Math.Round(logo.Width*scale));
                    int height = Math.Max(1, (int)Math.Round(logo.Height*scale));
                    graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    graphics.DrawImage(logo, image.Width-width-margin, image.Height-height-margin, width, height);
                }
            }
            var directory = Path.GetDirectoryName(Path.GetFullPath(path));
            Directory.CreateDirectory(directory);
            // Publish only after the encoder has finished writing the image.
            string tempPath = Path.Combine(directory, "." + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    var extension = Path.GetExtension(path).ToLowerInvariant();
                    if (extension == ".jpg" || extension == ".jpeg")
                    {
                        var jpeg = ImageCodecInfo.GetImageEncoders().First(codec => codec.FormatID == ImageFormat.Jpeg.Guid);
                        using (var parameters = new EncoderParameters(1))
                        {
                            parameters.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality,
                                (long)Math.Min(100, Math.Max(20, settings?.JpegQuality ?? 95)));
                            image.Save(stream, jpeg, parameters);
                        }
                    }
                    else image.Save(stream, extension == ".bmp" ? ImageFormat.Bmp : ImageFormat.Png);
                }
                File.Move(tempPath, path);
            }
            finally { if (File.Exists(tempPath)) File.Delete(tempPath); }
        }

        internal static void DrawCursor(Graphics graphics, Point origin)
        {
            var cursor = new CursorInfo { Size = Marshal.SizeOf(typeof(CursorInfo)) };
            IconInfo icon;
            if (!GetCursorInfo(ref cursor) || (cursor.Flags & 1) == 0 ||
                !GetIconInfo(cursor.Handle, out icon)) return;
            try
            {
                IntPtr dc = graphics.GetHdc();
                try
                {
                    DrawIconEx(dc, cursor.Position.X - origin.X - icon.HotspotX,
                        cursor.Position.Y - origin.Y - icon.HotspotY, cursor.Handle, 0, 0, 0, IntPtr.Zero, 3);
                }
                finally { graphics.ReleaseHdc(dc); }
            }
            finally
            {
                if (icon.Mask != IntPtr.Zero) DeleteObject(icon.Mask);
                if (icon.Color != IntPtr.Zero) DeleteObject(icon.Color);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CursorInfo { public int Size, Flags; public IntPtr Handle; public Point Position; }
        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        private struct IconInfo { public int IsIcon, HotspotX, HotspotY; public IntPtr Mask, Color; }
        private delegate bool EnumWindowsProc(IntPtr window, IntPtr parameter);
        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr window, ref Point point);
        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint flags);
        [DllImport("user32.dll",EntryPoint="GetClassLongPtrW")] private static extern IntPtr GetClassLongPtr(IntPtr window,int index);
        [DllImport("user32.dll",EntryPoint="GetClassLongW")] private static extern int GetClassLong(IntPtr window,int index);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr parameter);
        [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsHungAppWindow(IntPtr window);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextLength(IntPtr window);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int capacity);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out NativeRect client);
        [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr window, IntPtr destination, int flags);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int bytes);
        [DllImport("user32.dll")] private static extern bool GetCursorInfo(ref CursorInfo info);
        [DllImport("user32.dll")] private static extern bool GetIconInfo(IntPtr handle, out IconInfo info);
        [DllImport("user32.dll")] private static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int width, int height, int step, IntPtr brush, int flags);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr handle);
        [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr context);
        [DllImport("shcore.dll")] private static extern int SetProcessDpiAwareness(int awareness);
        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
    }
}
