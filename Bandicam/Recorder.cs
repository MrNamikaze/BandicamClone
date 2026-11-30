using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace Bandicam
{
    internal sealed class RecordingOptions
    {
        public string OutputPath, Camera, Microphone, OverlayCamera, Caption, GameDisplay;
        public Rectangle Bounds;
        public Rectangle? WindowCrop;
        public WindowSource Window;
        public bool FollowMouse, FollowDisplay, ClickEffects, SystemAudio, AudioOnly;
        public bool IncludeCursor = true;
        public int Fps = 30, Quality = 70, AudioKbps = 192;
    }

    internal sealed class RecordingFaultEventArgs : EventArgs
    {
        public string Message { get; private set; }
        public RecordingFaultEventArgs(string message) { Message = message; }
    }

    internal interface IMediaRecording : IDisposable
    {
        void Start(string path);
        void Pause();
        void Resume();
        void Finish();
    }

    internal sealed class Recorder : IDisposable
    {
        private enum State { Ready, Active, Paused, Saved, Closed }
        private readonly object gate = new object();
        private readonly Stopwatch clock = new Stopwatch();
        private readonly RecordingOptions options;
        private readonly string staging;
        private volatile State state;
        private IMediaRecording session;
        private bool keepStaging;
        public string OutputPath { get; private set; }
        public bool IsPaused { get { return state == State.Paused; } }
        public TimeSpan Elapsed { get { lock (clock) return clock.Elapsed; } }
        public event EventHandler<RecordingFaultEventArgs> Faulted;

        public Recorder(RecordingOptions options)
        {
            this.options = options ?? throw new ArgumentNullException(nameof(options));
            OutputPath = Path.GetFullPath(options.OutputPath);
            staging = Path.Combine(Path.GetDirectoryName(OutputPath), ".studio-" + Guid.NewGuid().ToString("N") + Path.GetExtension(OutputPath));
        }

        public Task StartAsync()
        {
            return Task.Run(() =>
            {
                lock (gate)
                {
                    if (state != State.Ready) throw new InvalidOperationException("Sesi rekaman sudah dimulai.");
                    if (File.Exists(OutputPath)) throw new IOException("Nama file tujuan sudah digunakan.");
                    Directory.CreateDirectory(Path.GetDirectoryName(OutputPath));
                    session = CreateSession();
                    session.Start(staging);
                    lock (clock) clock.Start();
                    state = State.Active;
                }
            });
        }

        private IMediaRecording CreateSession()
        {
            if (options.AudioOnly) return new AudioRecording(options, OnFault);
            if (options.Window != null)
            {
                uint major, minor, build;
                RtlGetNtVersionNumbers(out major,out minor,out build);
                if (major < 10 || (build & 0xffff) < 18362)
                    return new WindowCompatibilityRecording(options, OnFault);
            }
            return new VideoRecording(options, OnFault);
        }

        [DllImport("ntdll.dll")] private static extern void RtlGetNtVersionNumbers(out uint major,out uint minor,out uint build);

        public Task PauseAsync() { return ChangePause(true); }
        public Task ResumeAsync() { return ChangePause(false); }

        private Task ChangePause(bool pause)
        {
            return Task.Run(() =>
            {
                lock (gate)
                {
                    if (state != (pause ? State.Active : State.Paused)) throw new InvalidOperationException("Status rekaman berubah.");
                    if (pause) session.Pause(); else session.Resume();
                    lock (clock) { if (pause) clock.Stop(); else clock.Start(); }
                    state = pause ? State.Paused : State.Active;
                }
            });
        }

        public Task StopAsync()
        {
            return Task.Run(() =>
            {
                lock (gate)
                {
                    if (state == State.Saved) return;
                    if (state != State.Active && state != State.Paused) throw new InvalidOperationException("Tidak ada rekaman aktif.");
                    lock (clock) clock.Stop();
                    session.Finish();
                    session.Dispose();
                    session = null;
                    if (new FileInfo(staging).Length == 0) throw new IOException("File rekaman kosong.");
                    try { File.Move(staging, OutputPath); }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    {
                        keepStaging = true;
                        throw new IOException("Rekaman selesai. File dapat diambil di " + staging, ex);
                    }
                    state = State.Saved;
                }
            });
        }

        private void OnFault(Exception error)
        {
            Task.Run(() =>
            {
                lock (gate)
                {
                    if (state == State.Active || state == State.Paused)
                        Faulted?.Invoke(this, new RecordingFaultEventArgs(error.Message));
                }
            });
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (state == State.Closed) return;
                state = State.Closed;
                try { session?.Dispose(); }
                finally
                {
                    session = null;
                    try { if (!keepStaging) File.Delete(staging); } catch (IOException) { }
                }
            }
        }
    }
}
