using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using NAudio.MediaFoundation;

namespace Bandicam
{
    // MF camera source reader for composing a webcam on the legacy HWND capture path.
    internal sealed class CameraFrames : IDisposable
    {
        private const int FirstVideoStream = -4;
        private readonly object gate = new object();
        private IShutdownMediaSource source;
        private IMFSourceReader reader;
        private Task worker;
        private Bitmap latest;
        private volatile bool closing;

        internal CameraFrames(string symbolicLink, Action<Exception> fault)
        {
            var attributes = MediaFoundationApi.CreateAttributes(3);
            var output = MediaFoundationApi.CreateMediaType();
            try
            {
                attributes.SetGUID(new Guid("c60ac5fe-252a-478f-a0ef-bc8fa5f7cad3"),new Guid("8ac3587a-4ae7-42d8-99e0-0a6013eef90f"));
                attributes.SetString(new Guid("58f0aad8-22bf-4f8a-bb3d-d2c4978c6e2f"),symbolicLink);
                MFCreateDeviceSource(attributes,out source);
                attributes.SetUINT32(new Guid("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d"),1);
                MFCreateSourceReaderFromMediaSource(source,attributes,out reader);
                output.SetGUID(MediaFoundationAttributes.MF_MT_MAJOR_TYPE, WindowCompatibilityRecording.Video);
                output.SetGUID(MediaFoundationAttributes.MF_MT_SUBTYPE, WindowCompatibilityRecording.Rgb32);
                reader.SetCurrentMediaType(FirstVideoStream,IntPtr.Zero,output);
                worker = Task.Run(() =>
                {
                    try { Capture(); }
                    catch (Exception ex) { if (!closing) fault(ex); }
                });
            }
            catch { Dispose(); throw; }
            finally { Marshal.ReleaseComObject(output); Marshal.ReleaseComObject(attributes); }
        }

        private void Capture()
        {
            while (!closing)
            {
                IMFSample sample; int stream; ulong timestamp; MF_SOURCE_READER_FLAG flags;
                reader.ReadSample(FirstVideoStream,0,out stream,out flags,out timestamp,out sample);
                if (sample == null)
                {
                    if (((int)flags & 3) != 0) throw new InvalidOperationException("Kamera terputus.");
                    continue;
                }
                IMFMediaType format = null;
                IMFMediaBuffer buffer = null;
                try
                {
                    reader.GetCurrentMediaType(FirstVideoStream,out format);
                    long packed;
                    format.GetUINT64(WindowCompatibilityRecording.FrameSize,out packed);
                    int width = (int)(packed >> 32), height = (int)packed;
                    int pitch;
                    try { format.GetUINT32(WindowCompatibilityRecording.Stride,out pitch); }
                    catch (COMException) { pitch = -checked(width*4); }
                    sample.ConvertToContiguousBuffer(out buffer);
                    IntPtr data; int max,length;
                    buffer.Lock(out data,out max,out length);
                    try
                    {
                        if (height <= 0 || width <= 0 || Math.Abs((long)pitch)*height > length)
                            throw new InvalidOperationException("Ukuran frame kamera tidak valid.");
                        if (pitch < 0) data = IntPtr.Add(data,checked((1-height)*pitch));
                        using (var view = new Bitmap(width,height,pitch,PixelFormat.Format32bppRgb,data))
                        {
                            var next = new Bitmap(view);
                            lock (gate) { latest?.Dispose(); latest=next; }
                        }
                    }
                    finally { buffer.Unlock(); }
                }
                finally
                {
                    if (buffer != null) Marshal.ReleaseComObject(buffer);
                    if (format != null) Marshal.ReleaseComObject(format);
                    Marshal.ReleaseComObject(sample);
                }
            }
        }

        internal void Draw(Graphics g, Size canvas)
        {
            lock (gate)
            {
                if (latest == null) return;
                double scale = Math.Min(160.0/latest.Width,100.0/latest.Height);
                int w=(int)(latest.Width*scale),h=(int)(latest.Height*scale);
                g.DrawImage(latest,Math.Max(0,canvas.Width-w-12),Math.Max(0,canvas.Height-h-12),w,h);
            }
        }

        public void Dispose()
        {
            closing=true;
            if (source != null) source.Shutdown();
            worker?.GetAwaiter().GetResult();
            if (reader != null) Marshal.ReleaseComObject(reader);
            if (source != null) Marshal.ReleaseComObject(source);
            latest?.Dispose();
        }

        [DllImport("mf.dll", ExactSpelling=true, PreserveSig=false)]
        private static extern void MFCreateDeviceSource(IMFAttributes attributes,out IShutdownMediaSource source);
        [DllImport("mfreadwrite.dll", ExactSpelling=true, PreserveSig=false)]
        private static extern void MFCreateSourceReaderFromMediaSource(IShutdownMediaSource source, IMFAttributes attributes,out IMFSourceReader reader);

        // IMFMediaSource inherits the four methods of IMFMediaEventGenerator.
        [ComImport,Guid("279a808d-aec7-40c8-9c6b-a6b492c78a66"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShutdownMediaSource
        {
            void GetEvent(); void BeginGetEvent(); void EndGetEvent(); void QueueEvent();
            void GetCharacteristics(); void CreatePresentationDescriptor(); void Start(); void Stop(); void Pause();
            [PreserveSig] int Shutdown();
        }
    }
}
