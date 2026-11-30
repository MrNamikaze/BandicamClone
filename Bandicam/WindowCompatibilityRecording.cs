using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using NAudio.MediaFoundation;
using NAudio.Wave;

namespace Bandicam
{
    // Older Windows releases have no HWND graphics-capture API. Capture only the
    // selected window's client surface, including when another window covers it.
    internal sealed class WindowCompatibilityRecording : IMediaRecording
    {
        private readonly RecordingOptions options;
        private readonly Action<Exception> fault;
        private readonly object gate = new object();
        private readonly Stopwatch clock = new Stopwatch();
        private readonly TaskCompletionSource<bool> ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        private bool stopping, paused;
        private Task worker;
        private AudioRecording audio;
        private IWaveProvider pcm;

        internal WindowCompatibilityRecording(RecordingOptions options, Action<Exception> fault)
        {
            this.options = options;
            this.fault = fault;
        }

        public void Start(string path)
        {
            worker = Task.Run(() =>
            {
                try { Encode(path); }
                catch (Exception ex) { ready.TrySetException(ex); fault(ex); throw; }
            });
            ready.Task.GetAwaiter().GetResult();
        }

        private void Encode(string path)
        {
            MediaFoundationApi.Startup();
            var initial = options.WindowCrop?.Size ?? CaptureSources.GetWindowClientSize(options.Window);
            var size = new Size((initial.Width+1)&~1,(initial.Height+1)&~1);
            IMFSinkWriter writer = null;
            try
            {
                MediaFoundationInterop.MFCreateSinkWriterFromURL(path,null,null,out writer);
                int videoIndex;
                var output = VideoType(size, true);
                var input = VideoType(size, false);
                try { writer.AddStream(output,out videoIndex); writer.SetInputMediaType(videoIndex,input,null); }
                finally { Marshal.ReleaseComObject(input); Marshal.ReleaseComObject(output); }
                int audioIndex = -1;
                if (options.SystemAudio || !string.IsNullOrEmpty(options.Microphone))
                {
                    audio = new AudioRecording(options,fault);
                    pcm = audio.OpenInputs();
                    var aac = MediaFoundationEncoder.SelectMediaType(AudioSubtypes.MFAudioFormat_AAC, pcm.WaveFormat,options.AudioKbps*1000);
                    if (aac == null) throw new NotSupportedException("Encoder AAC Windows tidak tersedia.");
                    var raw = MediaFoundationApi.CreateMediaTypeFromWaveFormat(pcm.WaveFormat);
                    try { writer.AddStream(aac.MediaFoundationObject,out audioIndex); writer.SetInputMediaType(audioIndex,raw,null); }
                    finally { Marshal.ReleaseComObject(raw); Marshal.ReleaseComObject(aac.MediaFoundationObject); }
                }
                writer.BeginWriting();
                using (var camera = options.OverlayCamera == null ? null : new CameraFrames(options.OverlayCamera, fault))
                using (var result = new Bitmap(size.Width,size.Height,PixelFormat.Format32bppRgb))
                using (var font = new Font("Segoe UI",16))
                {
                    var pixels = new byte[checked(size.Width*size.Height*4)];
                    var samples = new byte[9600];
                    long nextVideo = 0, audioFrames = 0;
                    long step = TimeSpan.TicksPerSecond / options.Fps;
                    lock (gate) clock.Start();
                    while (true)
                    {
                        long now; bool end;
                        lock (gate)
                        {
                            while (paused && !stopping) Monitor.Wait(gate);
                            now = clock.Elapsed.Ticks;
                            end = stopping;
                        }
                        if (!end && now >= nextVideo)
                        {
                            DrawWindow(result, camera, font);
                            var bits = result.LockBits(new Rectangle(Point.Empty,size), ImageLockMode.ReadOnly,result.PixelFormat);
                            try { Marshal.Copy(bits.Scan0,pixels,0,pixels.Length); }
                            finally { result.UnlockBits(bits); }
                            Write(writer,videoIndex,pixels,pixels.Length,now,step);
                            nextVideo = now + step;
                            ready.TrySetResult(true);
                        }
                        // WASAPI packets may arrive about 100 ms after their media time.
                        long until = now * 48000 / TimeSpan.TicksPerSecond - (end ? 0 : 5760);
                        while (pcm != null && audioFrames < until)
                        {
                            int count = (int)Math.Min(until-audioFrames, samples.Length/4);
                            pcm.Read(samples,0,count*4);
                            long time = audioFrames*TimeSpan.TicksPerSecond/48000;
                            audioFrames += count;
                            Write(writer,audioIndex,samples,count*4,time,audioFrames*TimeSpan.TicksPerSecond/48000-time);
                        }
                        if (end) break;
                        lock (gate) if (!stopping) Monitor.Wait(gate, 4);
                    }
                }
                writer.DoFinalize();
            }
            finally
            {
                audio?.Dispose();
                if (writer != null) Marshal.ReleaseComObject(writer);
            }
        }

        private void DrawWindow(Bitmap output, CameraFrames camera, Font font)
        {
            var current = CaptureSources.GetWindowClientSize(options.Window);
            var from = options.WindowCrop ?? new Rectangle(Point.Empty,current);
            if (!new Rectangle(Point.Empty,current).Contains(from)) throw new IOException("Ukuran jendela berubah. Pilih ulang area.");
            using (var client = new Bitmap(current.Width,current.Height,PixelFormat.Format32bppRgb))
            using (var g = Graphics.FromImage(output))
            {
                using (var target = Graphics.FromImage(client)) CaptureSources.DrawWindow(options.Window,target);
                float scale = Math.Min(output.Width/(float)from.Width,output.Height/(float)from.Height);
                int w = (int)Math.Round(from.Width*scale), h = (int)Math.Round(from.Height*scale);
                g.Clear(Color.Black);
                g.DrawImage(client,new Rectangle((output.Width-w)/2,(output.Height-h)/2,w,h),from,GraphicsUnit.Pixel);
                camera?.Draw(g,output.Size);
                if (!string.IsNullOrWhiteSpace(options.Caption))
                {
                    var text = g.MeasureString(options.Caption,font);
                    using (var back = new SolidBrush(Color.FromArgb(160,0,0,0)))
                        g.FillRectangle(back,10,10,text.Width+6,text.Height+4);
                    g.DrawString(options.Caption,font,Brushes.White,13,12);
                }
            }
        }

        internal static readonly Guid FrameSize = new Guid("1652c33d-d6b2-4012-b834-72030849a37d");
        internal static readonly Guid Rgb32 = new Guid("00000016-0000-0010-8000-00aa00389b71");
        internal static readonly Guid Video = new Guid("73646976-0000-0010-8000-00aa00389b71");
        internal static readonly Guid Stride = new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");

        private IMFMediaType VideoType(Size size, bool compressed)
        {
            var type = MediaFoundationApi.CreateMediaType();
            type.SetGUID(MediaFoundationAttributes.MF_MT_MAJOR_TYPE, Video);
            type.SetGUID(MediaFoundationAttributes.MF_MT_SUBTYPE, compressed ? new Guid("34363248-0000-0010-8000-00aa00389b71") : Rgb32);
            type.SetUINT64(FrameSize, ((long)size.Width<<32) | (uint)size.Height);
            type.SetUINT64(new Guid("c459a2e8-3d2c-4e44-b132-fee5156c7bb0"),((long)options.Fps<<32) | 1);
            type.SetUINT64(new Guid("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6"),(1L<<32)|1);
            type.SetUINT32(new Guid("e2724bb8-e676-4806-b4b2-a8d6efb44ccd"),2);
            if (compressed)
                type.SetUINT32(MediaFoundationAttributes.MF_MT_AVG_BITRATE,
                    (int)Math.Min(50000000, Math.Max(400000,size.Width*(double)size.Height*options.Fps*options.Quality/500)));
            else type.SetUINT32(Stride,size.Width*4);
            return type;
        }

        private static void Write(IMFSinkWriter writer,int index,byte[] data,int count,long time,long duration)
        {
            var sample = MediaFoundationApi.CreateSample();
            var buffer = MediaFoundationApi.CreateMemoryBuffer(count);
            try
            {
                IntPtr ptr; int max, length;
                buffer.Lock(out ptr,out max,out length);
                try { Marshal.Copy(data,0,ptr,count); } finally { buffer.Unlock(); }
                buffer.SetCurrentLength(count);
                sample.AddBuffer(buffer); sample.SetSampleTime(time); sample.SetSampleDuration(duration);
                writer.WriteSample(index,sample);
            }
            finally { Marshal.ReleaseComObject(buffer); Marshal.ReleaseComObject(sample); }
        }

        public void Pause() { lock (gate) { paused=true; clock.Stop(); audio?.Pause(); } }
        public void Resume() { lock (gate) { audio?.Resume(); paused=false; clock.Start(); Monitor.PulseAll(gate); } }
        public void Finish()
        {
            lock (gate) { stopping=true; clock.Stop(); Monitor.PulseAll(gate); }
            worker?.GetAwaiter().GetResult();
        }
        public void Dispose() { try { Finish(); } catch { /* Reported by the worker. */ } }
    }
}
