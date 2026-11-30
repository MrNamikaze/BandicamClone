using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using ScreenRecorderLib;
using NativeRecorder = ScreenRecorderLib.Recorder;

namespace Bandicam
{
    internal sealed class VideoRecording : IMediaRecording
    {
        private readonly RecordingOptions options;
        private readonly Action<Exception> fault;
        private readonly TaskCompletionSource<bool> firstFrame = Signal(), completed = Signal();
        private readonly TaskCompletionSource<bool> firstWindowFrame = Signal();
        private readonly object updates = new object();
        private readonly List<RecordingSourceBase> sources = new List<RecordingSourceBase>();
        private NativeRecorder native;
        private System.Threading.Timer tracking;
        private Rectangle canvas, lastCrop;
        private WindowRecordingSource window;
        private MemoryStream caption;
        private bool trackingFailed;
        private volatile bool finishing;

        internal VideoRecording(RecordingOptions options, Action<Exception> fault)
        {
            this.options = options;
            this.fault = fault;
        }

        private static TaskCompletionSource<bool> Signal()
        {
            return new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        public void Start(string path)
        {
            var settings = RecorderOptions.Default;
            settings.SourceOptions.RecordingSources = sources;
            settings.AudioOptions.AudioSources = new List<AudioSourceBase>();
            if (options.SystemAudio) settings.AudioOptions.AudioSources.Add(LoopbackAudioSource.Default);
            if (!string.IsNullOrEmpty(options.Microphone))
                settings.AudioOptions.AudioSources.Add(new CaptureAudioSource(options.Microphone));
            settings.AudioOptions.IsAudioEnabled = settings.AudioOptions.AudioSources.Count != 0;
            settings.AudioOptions.Bitrate = (AudioBitrate)(options.AudioKbps * 125);
            settings.AudioOptions.Channels = AudioChannels.Stereo;
            settings.VideoEncoderOptions.Encoder = new H264VideoEncoder { BitrateMode = H264BitrateControlMode.Quality };
            settings.VideoEncoderOptions.Quality = options.Quality;
            settings.VideoEncoderOptions.Framerate = options.Fps;
            settings.VideoEncoderOptions.IsFixedFramerate = true;
            settings.VideoEncoderOptions.IsHardwareEncodingEnabled = false;
            settings.MouseOptions.IsMousePointerEnabled = options.IncludeCursor;
            settings.MouseOptions.IsMouseClicksDetected = options.ClickEffects;
            settings.MouseOptions.MouseClickDetectionMode = MouseDetectionMode.Polling;
            ConfigureSources(settings.OutputOptions);
            ConfigureOverlays(settings);
            native = NativeRecorder.CreateRecorder(settings);
            native.OnFrameRecorded += (sender, e) => firstFrame.TrySetResult(true);
            native.OnRecordingComplete += (sender, e) =>
            {
                completed.TrySetResult(true);
                if (!finishing) fault(new IOException("Sumber video berhenti sebelum rekaman selesai."));
            };
            native.OnRecordingFailed += (sender, e) =>
            {
                var error = new IOException("Media Foundation gagal merekam. " + e.Error);
                firstFrame.TrySetException(error);
                if (window != null) firstWindowFrame.TrySetException(error);
                completed.TrySetException(error);
                fault(error);
            };
            native.Record(path);
            Wait(firstFrame.Task, 20000, "Sumber tidak mengirim frame rekaman.");
            if (window != null)
            {
                // The encoder can emit a blank canvas before WGC delivers the target's first frame.
                RedrawWindow(options.Window.Handle, IntPtr.Zero, IntPtr.Zero, 0x0081);
                Wait(firstWindowFrame.Task, 5000, "Jendela belum mengirim gambar. Pulihkan jendela dan coba lagi.");
                window.IsVideoFramePreviewEnabled = false;
                native.GetDynamicOptionsBuilder().SetUpdatedRecordingSource(window).Apply();
            }
            if (options.FollowMouse || window != null)
                tracking = new System.Threading.Timer(UpdateCrop, null, 40, 40);
        }

        private void ConfigureSources(OutputOptions output)
        {
            if (options.Camera != null)
            {
                sources.Add(new VideoCaptureRecordingSource(options.Camera));
                return;
            }
            if (options.Window != null)
            {
                lastCrop = CaptureSources.WindowCaptureRect(options.Window, options.WindowCrop);
                window = new WindowRecordingSource(options.Window.Handle)
                {
                    IsBorderRequired = false, IsCursorCaptureEnabled = options.IncludeCursor,
                    SourceRect = Rect(lastCrop), OutputSize = EvenSize(lastCrop.Size),
                    IsVideoFramePreviewEnabled = true, VideoFramePreviewSize = new ScreenSize(16,16)
                };
                window.OnFrameRecorded += (s,e) => firstWindowFrame.TrySetResult(true);
                sources.Add(window);
                output.OutputFrameSize = EvenSize(lastCrop.Size);
                return;
            }
            if (options.GameDisplay != null)
            {
                sources.Add(Display(options.GameDisplay));
                return;
            }
            var target = options.Bounds;
            var screens = Screen.AllScreens.Where(s => options.FollowMouse || s.Bounds.IntersectsWith(target)).ToArray();
            if (screens.Length == 0 || target.Width < 1 || target.Height < 1)
                throw new InvalidOperationException("Area layar tidak tersedia.");
            canvas = screens.Select(s => s.Bounds).Aggregate(Rectangle.Union);
            foreach (var screen in screens)
            {
                var display = Display(screen.DeviceName);
                display.Position = new ScreenPoint(screen.Bounds.X - canvas.X, screen.Bounds.Y - canvas.Y);
                sources.Add(display);
            }
            lastCrop = Relative(target);
            output.SourceRect = Rect(lastCrop);
            output.OutputFrameSize = EvenSize(target.Size);
        }

        private DisplayRecordingSource Display(string device)
        {
            return new DisplayRecordingSource(device) { RecorderApi = RecorderApi.DesktopDuplication, IsCursorCaptureEnabled = options.IncludeCursor };
        }

        private Rectangle Relative(Rectangle area) { area.Offset(-canvas.X, -canvas.Y); return area; }
        [DllImport("user32.dll")] private static extern bool RedrawWindow(IntPtr window, IntPtr rect, IntPtr region, uint flags);
        private static ScreenRect Rect(Rectangle r) { return new ScreenRect(r.Left, r.Top, r.Width, r.Height); }
        private static ScreenSize EvenSize(Size s) { return new ScreenSize((s.Width+1)&~1, (s.Height+1)&~1); }

        private void UpdateCrop(object unused)
        {
            lock (updates)
            {
                if (native == null || trackingFailed || native.Status != RecorderStatus.Recording) return;
                try
                {
                    Rectangle crop;
                    if (window != null) crop = CaptureSources.WindowCaptureRect(options.Window, options.WindowCrop);
                    else
                    {
                        var pointer = Cursor.Position;
                        var view = options.FollowDisplay ? Screen.FromPoint(pointer).Bounds :
                            RecordingArea.Viewport(canvas, pointer, options.Bounds.Size);
                        crop = Relative(view);
                    }
                    if (crop == lastCrop) return;
                    var update = native.GetDynamicOptionsBuilder();
                    if (window == null) update.SetDynamicOutputOptions(new DynamicOutputOptions { SourceRect = Rect(crop) });
                    else { window.SourceRect = Rect(crop); update.SetUpdatedRecordingSource(window); }
                    if (!update.Apply()) throw new IOException("Area rekam tidak dapat diperbarui.");
                    lastCrop = crop;
                }
                catch (Exception ex) { trackingFailed = true; fault(ex); }
            }
        }

        private void ConfigureOverlays(RecorderOptions settings)
        {
            var overlays = new List<RecordingOverlayBase>();
            if (!string.IsNullOrEmpty(options.OverlayCamera))
                overlays.Add(new VideoCaptureOverlay(options.OverlayCamera) { AnchorPoint = Anchor.BottomRight,
                    Size = new ScreenSize(160, 100), Offset = new ScreenSize(-12,-12), Stretch = StretchMode.Uniform });
            if (!string.IsNullOrWhiteSpace(options.Caption))
            {
                using (var font = new Font("Segoe UI", 16))
                {
                    var size = TextRenderer.MeasureText(options.Caption, font);
                    using (var image = new Bitmap(size.Width+10, size.Height+8))
                    {
                        using (var graphics = Graphics.FromImage(image))
                        {
                            graphics.Clear(Color.FromArgb(160,0,0,0));
                            graphics.DrawString(options.Caption,font,Brushes.White,4,3);
                        }
                        caption = new MemoryStream();
                        image.Save(caption, System.Drawing.Imaging.ImageFormat.Png);
                        caption.Position = 0;
                    }
                }
                overlays.Add(new ImageOverlay(caption) { AnchorPoint = Anchor.TopLeft, Offset = new ScreenSize(12,12) });
            }
            settings.OverlayOptions = new OverLayOptions { Overlays = overlays };
        }

        private static void Wait(Task task, int milliseconds, string message)
        {
            if (Task.WhenAny(task, Task.Delay(milliseconds)).GetAwaiter().GetResult() != task)
                throw new TimeoutException(message);
            task.GetAwaiter().GetResult();
        }

        public void Pause() { lock (updates) native.Pause(); }
        public void Resume() { lock (updates) native.Resume(); }
        public void Finish()
        {
            lock (updates)
            {
                tracking?.Dispose();
                finishing = true;
                native.Stop();
            }
            Wait(completed.Task, 60000, "Media Foundation belum selesai menyimpan rekaman.");
        }

        public void Dispose()
        {
            lock (updates)
            {
                finishing = true;
                tracking?.Dispose();
                native?.Dispose();
                native = null;
                foreach (var source in sources) source.Dispose();
                caption?.Dispose();
            }
        }
    }
}
