using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NAudio.CoreAudioApi;
using NAudio.MediaFoundation;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Bandicam
{
    // The AAC sink pulls PCM in media time, including silence when the render endpoint is idle.
    internal sealed class AudioRecording : IMediaRecording, IWaveProvider
    {
        private readonly RecordingOptions options;
        private readonly Action<Exception> fault;
        private readonly object gate = new object();
        private readonly Stopwatch clock = new Stopwatch();
        private readonly List<WasapiCapture> captures = new List<WasapiCapture>();
        private readonly List<MMDevice> endpoints = new List<MMDevice>();
        private readonly MixingSampleProvider mixer = new MixingSampleProvider(WaveFormat.CreateIeeeFloatWaveFormat(48000,2));
        private readonly TaskCompletionSource<bool> ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        private IWaveProvider pcm;
        private Task encoding;
        private long framesRead;
        private bool stopping, paused;
        public WaveFormat WaveFormat { get; } = new WaveFormat(48000,16,2);

        internal AudioRecording(RecordingOptions options, Action<Exception> fault)
        {
            this.options = options;
            this.fault = fault;
        }

        public void Start(string path)
        {
            MediaFoundationApi.Startup();
            OpenInputs();
            StartEncoding(path);
        }

        internal IWaveProvider OpenInputs()
        {
            using (var devices = new MMDeviceEnumerator())
            {
                if (options.SystemAudio)
                    AddDevice(devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia), true);
                if (!string.IsNullOrEmpty(options.Microphone))
                    AddDevice(devices.GetDevice(options.Microphone), false);
            }
            if (captures.Count == 0) throw new InvalidOperationException("Pilih mikrofon atau suara sistem.");
            pcm = new SampleToWaveProvider16(mixer);
            foreach (var device in captures) device.StartRecording();
            return pcm;
        }

        private void StartEncoding(string path)
        {
            clock.Start();
            encoding = Task.Run(() =>
            {
                try
                {
                    var type = MediaFoundationEncoder.SelectMediaType(AudioSubtypes.MFAudioFormat_AAC, WaveFormat, options.AudioKbps*1000);
                    if (type == null) throw new NotSupportedException("Encoder AAC Windows tidak tersedia.");
                    using (var encoder = new MediaFoundationEncoder(type) { DefaultReadBufferSize = 3840 })
                        encoder.Encode(path, this);
                }
                catch (Exception ex) { ready.TrySetException(ex); fault(ex); throw; }
            });
            if (Task.WhenAny(ready.Task, Task.Delay(10000)).GetAwaiter().GetResult() != ready.Task)
                throw new TimeoutException("Encoder AAC tidak merespons.");
            ready.Task.GetAwaiter().GetResult();
        }

        private void AddDevice(MMDevice device, bool loopback)
        {
            endpoints.Add(device);
            var capture = loopback ? new WasapiLoopbackCapture(device) : new WasapiCapture(device);
            captures.Add(capture);
            capture.WaveFormat = WaveFormat;
            var samples = new BufferedWaveProvider(WaveFormat) { ReadFully = true, DiscardOnBufferOverflow = true };
            mixer.AddMixerInput(samples.ToSampleProvider());
            capture.DataAvailable += (sender,e) =>
            {
                lock (gate)
                {
                    if (!stopping && !paused) samples.AddSamples(e.Buffer, 0, e.BytesRecorded);
                }
            };
            capture.RecordingStopped += (sender,e) =>
            {
                lock (gate)
                {
                    if (!stopping) fault(e.Exception ?? new IOException("Perangkat audio terputus."));
                }
            };
        }

        public int Read(byte[] buffer, int offset, int count)
        {
            ready.TrySetResult(true);
            lock (gate)
            {
                while (true)
                {
                    long elapsedFrames = clock.Elapsed.Ticks * 48000 / TimeSpan.TicksPerSecond;
                    // Allow WASAPI a capture packet of latency before filling gaps with silence.
                    long available = elapsedFrames - framesRead - (stopping || paused ? 0 : 5760);
                    int frames = (int)Math.Min(available, count / WaveFormat.BlockAlign);
                    if (frames > 0 && (frames >= 480 || stopping || paused))
                    {
                        framesRead += frames;
                        return pcm.Read(buffer, offset, frames * WaveFormat.BlockAlign);
                    }
                    if (stopping) return 0;
                    Monitor.Wait(gate, 10);
                }
            }
        }

        public void Pause() { lock (gate) { paused = true; clock.Stop(); Monitor.PulseAll(gate); } }
        public void Resume() { lock (gate) { paused = false; clock.Start(); Monitor.PulseAll(gate); } }

        private void RequestStop()
        {
            lock (gate) { stopping = true; clock.Stop(); Monitor.PulseAll(gate); }
        }

        public void Finish()
        {
            RequestStop();
            encoding.GetAwaiter().GetResult();
        }

        public void Dispose()
        {
            RequestStop();
            try { encoding?.GetAwaiter().GetResult(); }
            catch { /* Encoding errors are surfaced by Start, Finish or the fault callback. */ }
            foreach (var device in captures) device.Dispose();
            foreach (var endpoint in endpoints) endpoint.Dispose();
        }
    }
}
