using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Bandicam
{
    public partial class Form1 : Form
    {
        private readonly Preferences preferences = new Preferences();
        private readonly Keys[] shortcutKeys = new Keys[3];
        private readonly bool[] localShortcuts = new bool[3];
        private Recorder recorder;
        private Control regionControls;
        private Rectangle? region;
        private string operation;
        private bool mediaReady;
        private int scanVersion;
        private bool closing, scanning, restoreOnStop;
        private FormWindowState previousState;

        public Form1()
        {
            InitializeComponent();
            deviceMenu = new ContextMenuStrip(components);
            BuildLayout();
            regionControls = Pair(areaInfo, pick, 115);
            mode.SelectedIndexChanged += (s, e) => UpdateSource();
            LoadMediaSettings();
            repeatTimer = new Timer(components);
            repeatTimer.Tick += async (s,e) =>
            {
                if (!closing && Enabled && operation == null && shot.Enabled) await CaptureImageAsync();
            };
            stopMinutes.Value = Math.Max(0, Math.Min(1440, preferences.StopMinutes));
            cursor.Checked = preferences.Cursor;
            speaker.Checked = preferences.SystemAudio;
            minimize.Checked = preferences.MinimizeOnRecord;
            hotkeys.Checked = preferences.GlobalKeys;
            folderBox.Text = preferences.Folder;
            hotkeys.CheckedChanged += (s, e) => SetHotkeys();
            record.Click += async (s, e) => await ToggleRecordingAsync();
            pause.Click += async (s, e) => await PauseAsync();
            shot.Click += async (s, e) => await ScreenshotAsync();
            pick.Click += async (s, e) => await PickAreaAsync();
            scan.Click += async (s, e) => await ScanAsync();
            monitor.SelectedIndexChanged += (s, e) => UpdateControls();
            camera.SelectedIndexChanged += (s, e) => UpdateControls();
            window.SelectedIndexChanged += (s, e) => { windowCrop = null; UpdateControls(); };
            mouseSizeButton.Click += (s, e) => ShowScreenMenu(MouseMode);
            FormClosed += (s, e) => { if (fullscreenBar != null) fullscreenBar.Dispose(); };
            gameDisplay.SelectedIndexChanged += (s, e) => UpdateControls();
            microphone.SelectedIndexChanged += (s, e) => UpdateControls();
            speaker.CheckedChanged += (s, e) => UpdateControls();
            cursor.CheckedChanged += (s, e) => UpdateControls();
            captionText.TextChanged += (s, e) => UpdateControls();
            var timer = new Timer(components) { Interval = 200 };
            timer.Tick += async (s, e) =>
            {
                UpdateClock();
                if (operation == null && recorder != null && stopMinutes.Value > 0 &&
                    recorder.Elapsed.TotalMinutes >= (double)stopMinutes.Value) await StopRecordingAsync();
            };
            timer.Start();
            Shown += async (s, e) =>
            {
                var desktop = Screen.FromControl(this).WorkingArea;
                if (Height > desktop.Height) { Height = desktop.Height; Top = desktop.Top; }
                SetHotkeys(); await ScanAsync();
            };
            FormClosing += OnClosing;
            UpdateControls();
        }

        private void UpdateSource()
        {
            var selected = mode.SelectedIndex;
            if (selected < 0) return;
            StopRepeating();
            sourceTitle.Text = new[] { "Monitor", "Area layar", "Perangkat video", "Jendela", "Monitor game", "Sumber audio", "Ukuran area di sekitar kursor" }[selected];
            sourceRow.Controls.Clear();
            if (selected == 3) RefreshWindows();
            if (selected == 4) RefreshGameDisplays();
            sourceRow.Controls.Add(new Control[] { monitor, regionControls, camera, window, gameDisplay, audioSources, mouseSizeButton }[selected], 0, 0);
            cursor.Enabled = selected == 0 || selected == 1 || selected == 4 || selected == MouseMode;
            clicks.Enabled = selected == 0 || selected == 1 || selected == MouseMode;
            UpdateControls();
        }

        private readonly Label audioSources = Caption("", 10);

        private void UpdateControls()
        {
            bool idle = recorder == null, free = operation == null;
            bool sourceReady = mode.SelectedIndex == 0 ? monitor.SelectedItem is MonitorSource :
                mode.SelectedIndex == 1 ? region.HasValue :
                mode.SelectedIndex == 2 ? camera.SelectedItem is CaptureDevice :
                mode.SelectedIndex == 3 ? window.SelectedItem is WindowSource :
                mode.SelectedIndex == 4 ? gameDisplay.SelectedItem is DxgiDisplay :
                mode.SelectedIndex == MouseMode ? FitsDesktop(MouseSize) :
                mode.SelectedIndex == 5 && (speaker.Checked || microphone.SelectedItem is CaptureDevice);
            setup.Enabled = idle && free;
            for (int i=1;i<=3;i++) pages[i].Enabled = idle && free;
            homeTiles.Enabled = idle && free;
            foreach (var tool in new[] { displayTool, deviceTool, gameTool, modeMenuButton, speakerTool })
                tool.Enabled = idle && free;
            micTool.Enabled = idle && free && !scanning;
            bool desktop = mode.SelectedIndex >= 0 && mode.SelectedIndex != 2 && mode.SelectedIndex != 5;
            webcamTool.Enabled = desktop && idle && free && !scanning;
            cursorTool.Enabled = idle && free && (mode.SelectedIndex == 0 || mode.SelectedIndex == 1 || mode.SelectedIndex == 4 || mode.SelectedIndex == MouseMode);
            textTool.Enabled = idle && free && mode.SelectedIndex != 5;
            speakerTool.ForeColor = speaker.Checked ? Color.White : Soft;
            micTool.ForeColor = microphone.SelectedItem is CaptureDevice ? Color.White : Soft;
            speakerTool.BackColor = speaker.Checked ? Blue : ToolsColor;
            micTool.BackColor = microphone.SelectedItem is CaptureDevice ? Blue : ToolsColor;
            webcamTool.BackColor = desktop && overlayDevice != null ? Blue : Color.FromArgb(24,29,36);
            if (webcam.Checked != (overlayDevice != null)) webcam.Checked = overlayDevice != null;
            webcam.Enabled = idle && free && !scanning && mode.SelectedIndex != 2 && mode.SelectedIndex != 5;
            textTool.BackColor = captionText.TextLength > 0 ? Blue : ToolsColor;
            cursorTool.BackColor = cursor.Checked && cursorTool.Enabled ? Blue : ToolsColor;
            displayTool.BackColor = mode.SelectedIndex != 2 && mode.SelectedIndex != 4 ? Blue : ModeBlue;
            modeMenuButton.BackColor = displayTool.BackColor;
            deviceTool.BackColor = mode.SelectedIndex == 2 ? Blue : ModeBlue;
            gameTool.BackColor = mode.SelectedIndex == 4 ? Blue : ModeBlue;
            for (int i=0;i<modeButtons.Length;i++) { modeButtons[i].Selected = i == mode.SelectedIndex; modeButtons[i].Invalidate(); }
            audioSources.Text = string.Join("  +  ", new[] { speaker.Checked ? "Suara sistem" : null, (microphone.SelectedItem as CaptureDevice)?.Name }.Where(n => n != null));
            if (audioSources.Text.Length == 0) audioSources.Text = "Aktifkan suara sistem atau pilih mikrofon di toolbar.";
            scan.Enabled = !scanning;
            record.Enabled = free && (!idle || (sourceReady && mediaReady && !scanning));
            pause.Enabled = free && !idle;
            shot.Enabled = free && (mode.SelectedIndex == 0 || mode.SelectedIndex == 1 || mode.SelectedIndex == 3 || mode.SelectedIndex == MouseMode) && sourceReady;
            record.Text = idle ? "REC" : "STOP";
            pause.Icon = !idle && recorder.IsPaused ? IconKind.Resume : IconKind.Pause;
            pause.Invalidate();
            string source = mode.SelectedIndex < 0 ? "Please select a recording mode" : Modes[mode.SelectedIndex];
            if (mode.SelectedIndex == MouseMode) source += "   ·   " + mouseSizeButton.Text;
            if (mode.SelectedIndex == 1 && region.HasValue) source += "   ·   " + areaInfo.Text;
            if (mode.SelectedIndex == 0 && monitor.SelectedItem != null) source += "   ·   " + monitor.SelectedItem;
            if (mode.SelectedIndex == 3 && window.SelectedItem is WindowSource) source += "   ·   " + window.SelectedItem;
            state.Text = operation ?? (idle ? source : (recorder.IsPaused ? "Paused" : "Recording") + "   ·   " + source);
            UpdateClock();
            SyncFullscreenBar();
        }

        private void UpdateClock()
        {
            var time = recorder == null ? TimeSpan.Zero : recorder.Elapsed;
            elapsed.Text = recorder == null ? "" : string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00}", (int)time.TotalHours, time.Minutes, time.Seconds);
            Text = recorder == null ? "Studio Rekam" : state.Text + "  " + elapsed.Text + "  ·  Studio Rekam";
            if (fullscreenBar != null && fullscreenBar.Visible) fullscreenBar.UpdateTransport(record, pause, elapsed.Text);
        }

        private async Task ScanAsync()
        {
            int version = ++scanVersion;
            scanning = true;
            string oldMonitor = (monitor.SelectedItem as MonitorSource)?.DeviceName;
            string oldCamera = (camera.SelectedItem as CaptureDevice)?.InputName;
            string oldMic = (microphone.SelectedItem as CaptureDevice)?.InputName;
            try
            {
                monitor.Items.Clear();
                var displays = CaptureSources.GetMonitors();
                monitor.Items.AddRange(displays);
                monitor.Items.Add(new MonitorSource(SystemInformation.VirtualScreen));
                monitor.SelectedItem = monitor.Items.OfType<MonitorSource>().FirstOrDefault(x => x.DeviceName == oldMonitor) ?? displays.FirstOrDefault();
                if (mode.SelectedIndex == 3) RefreshWindows();
                if (mode.SelectedIndex == 4) RefreshGameDisplays();
                if (region.HasValue && !SystemInformation.VirtualScreen.Contains(region.Value))
                {
                    region = null;
                    areaInfo.Text = "Area belum dipilih";
                }
                mediaReady = false;
                UpdateControls();
                info.Text = "Mencari kamera dan mikrofon…";
                var devices = await CaptureSources.GetDevicesAsync();
                if (version != scanVersion || IsDisposed) return;
                mediaReady = true;
                encoderBox.Text = "Windows Media Foundation";
                SetDevices(camera, devices.Video, oldCamera, "Kamera tidak ditemukan", false);
                if (overlayDevice != null)
                {
                    string oldId = overlayDevice.StartsWith("@device_pnp_", StringComparison.OrdinalIgnoreCase)
                        ? overlayDevice.Substring("@device_pnp_".Length) : overlayDevice;
                    overlayDevice = devices.Video.FirstOrDefault(d =>
                        string.Equals(d.InputName, oldId, StringComparison.OrdinalIgnoreCase) || d.Name == oldId)?.InputName;
                }
                SetDevices(microphone, devices.Audio, oldMic, "Tanpa mikrofon", true);
                info.Text = "Studio Rekam  ·  Windows Media Foundation";
            }
            catch (Exception ex)
            {
                if (version != scanVersion || IsDisposed) return;
                mediaReady = false;
                encoderBox.Text = "Media Foundation tidak tersedia";
                SetDevices(camera, new List<CaptureDevice>(), null, "Kamera tidak tersedia", false);
                SetDevices(microphone, new List<CaptureDevice>(), null, "Tanpa mikrofon", true);
                info.Text = ex.Message;
            }
            finally
            {
                if (version == scanVersion && !IsDisposed) { scanning = false; UpdateControls(); }
            }
        }

        private static void SetDevices(ComboBox box, List<CaptureDevice> devices, string previous, string empty, bool optional)
        {
            box.Items.Clear();
            if (optional || devices.Count == 0) box.Items.Add(empty);
            box.Items.AddRange(devices.ToArray());
            box.SelectedItem = (object)devices.FirstOrDefault(x => x.InputName == previous) ?? box.Items[0];
        }

        private void RefreshWindows()
        {
            var last = window.SelectedItem as WindowSource;
            var previousCrop = windowCrop;
            var windows = CaptureSources.GetWindows(Handle);
            window.Items.Clear();
            window.Items.AddRange(windows);
            if (windows.Length == 0) window.Items.Add("Jendela tidak ditemukan");
            window.SelectedItem = (object)windows.FirstOrDefault(w => last != null && w.Handle == last.Handle) ?? window.Items[0];
            var current = window.SelectedItem as WindowSource;
            if (last != null && current != null && last.Handle == current.Handle && last.ProcessId == current.ProcessId)
                windowCrop = previousCrop;
        }

        private void RefreshGameDisplays()
        {
            var previous = gameDisplay.SelectedItem as DxgiDisplay;
            var displays = DxgiDisplay.GetDisplays();
            gameDisplay.Items.Clear();
            gameDisplay.Items.AddRange(displays);
            if (displays.Length == 0) gameDisplay.Items.Add("Output DXGI tidak tersedia");
            gameDisplay.SelectedItem = (object)displays.FirstOrDefault(d => previous != null && d.Index == previous.Index) ?? gameDisplay.Items[0];
        }

        private Rectangle BoundsToCapture()
        {
            if (mode.SelectedIndex == MouseMode)
                return mouseFullscreen ? Screen.FromPoint(Cursor.Position).Bounds :
                    RecordingArea.Viewport(SystemInformation.VirtualScreen, Cursor.Position, MouseSize);
            Rectangle bounds = mode.SelectedIndex == 1 ? region.GetValueOrDefault() :
                (monitor.SelectedItem as MonitorSource)?.Bounds ?? Rectangle.Empty;
            if (bounds.Width < 1 || bounds.Height < 1 || !SystemInformation.VirtualScreen.Contains(bounds))
                throw new InvalidOperationException("Pilih monitor atau area yang masih terhubung.");
            return bounds;
        }

        private async Task PickAreaAsync(Size fixedSize = default(Size), bool selectMode = false)
        {
            if (operation != null || recorder != null) return;
            bool pickedAreaDuringOperation = false;
            BeginOperation("Memilih area…");
            try
            {
                Hide();
                await Task.Delay(200);
                var chosen = RegionPicker.Pick(null, fixedSize);
                if (chosen.HasValue)
                {
                    UseArea(chosen.Value);
                    pickedAreaDuringOperation = true;
                }
            }
            catch (Exception ex) { Report(ex); }
            finally { Show(); Activate(); EndOperation(); }
            if (selectMode && pickedAreaDuringOperation) SelectMode(1);
        }

        private string NewPath(string prefix, string extension)
        {
            Directory.CreateDirectory(preferences.Folder);
            return Path.Combine(preferences.Folder, prefix + " " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss-fff", CultureInfo.InvariantCulture) + extension);
        }

        private async Task ToggleRecordingAsync()
        {
            if (operation != null || !record.Enabled) return;
            if (recorder != null) { await StopRecordingAsync(); return; }
            BeginOperation("Menyiapkan rekaman…");
            try
            {
                var options = new RecordingOptions
                {
                    OutputPath = NewPath("Rekaman", mode.SelectedIndex == 5 ? ".m4a" : ".mp4"),
                    AudioOnly = mode.SelectedIndex == 5,
                    OverlayCamera = mode.SelectedIndex != 2 && mode.SelectedIndex != 5 ? overlayDevice : null,
                    Caption = mode.SelectedIndex == 5 ? "" : captionText.Text,
                    Camera = mode.SelectedIndex == 2 ? ((CaptureDevice)camera.SelectedItem).InputName : null,
                    Window = mode.SelectedIndex == 3 ? (WindowSource)window.SelectedItem : null,
                    WindowCrop = mode.SelectedIndex == 3 ? windowCrop : null,
                    FollowMouse = mode.SelectedIndex == MouseMode,
                    FollowDisplay = mode.SelectedIndex == MouseMode && mouseFullscreen,
                    GameDisplay = mode.SelectedIndex == 4 ? ((DxgiDisplay)gameDisplay.SelectedItem).DeviceName : null,
                    Microphone = (microphone.SelectedItem as CaptureDevice)?.InputName,
                    Bounds = mode.SelectedIndex >= 2 && mode.SelectedIndex != MouseMode ? Rectangle.Empty : BoundsToCapture(),
                    Fps = preferences.Fps, Quality = QualityLevels[preferences.Quality], AudioKbps = preferences.AudioKbps,
                    ClickEffects = clicks.Checked && (mode.SelectedIndex == 0 || mode.SelectedIndex == 1 || mode.SelectedIndex == MouseMode),
                    IncludeCursor = (mode.SelectedIndex < 2 || mode.SelectedIndex == 4 || mode.SelectedIndex == MouseMode) && cursor.Checked,
                    SystemAudio = speaker.Checked
                };
                recorder = new Recorder(options);
                recorder.Faulted += RecorderFaulted;
                restoreOnStop = minimize.Checked && WindowState != FormWindowState.Minimized;
                if (restoreOnStop)
                {
                    previousState = WindowState;
                    WindowState = FormWindowState.Minimized;
                    await Task.Delay(250);
                }
                await recorder.StartAsync();
                info.Text = "Sedang merekam  ·  " + Path.GetFileName(options.OutputPath);
            }
            catch (Exception ex) { ReleaseRecorder(); Report(ex); }
            finally { EndOperation(); }
        }

        private async Task PauseAsync()
        {
            if (operation != null || recorder == null) return;
            bool resume = recorder.IsPaused;
            BeginOperation(resume ? "Melanjutkan…" : "Menjeda…");
            try
            {
                if (resume) await recorder.ResumeAsync(); else await recorder.PauseAsync();
            }
            catch (Exception ex) { ReleaseRecorder(); Report(ex); }
            finally { EndOperation(); }
        }

        private async Task StopRecordingAsync()
        {
            if (operation != null || recorder == null) return;
            BeginOperation("Menyimpan rekaman…");
            var session = recorder;
            try
            {
                await session.StopAsync();
                info.Text = "Tersimpan  ·  " + session.OutputPath;
                if (pageIndex == 0 && tabIndex > 0) RefreshLibrary();
            }
            catch (Exception ex) { ReleaseRecorder(); Report(ex); }
            finally { ReleaseRecorder(); EndOperation(); }
        }

        private void RecorderFaulted(object sender, RecordingFaultEventArgs args)
        {
            if (!IsHandleCreated || IsDisposed) return;
            BeginInvoke(new Action(() =>
            {
                if (recorder != sender) return;
                ReleaseRecorder(); UpdateControls(); Report(new IOException(args.Message));
            }));
        }

        private void ReleaseRecorder()
        {
            if (recorder != null)
            {
                recorder.Faulted -= RecorderFaulted;
                recorder.Dispose(); recorder = null;
            }
            if (restoreOnStop && WindowState == FormWindowState.Minimized && !closing)
            {
                WindowState = previousState;
                Activate();
            }
            restoreOnStop = false;
        }

        private bool restoreAfterRepeat;
        private FormWindowState repeatWindowState;

        private void StopRepeating()
        {
            if (repeatTimer == null || !repeatTimer.Enabled) return;
            repeatTimer.Stop();
            shot.Icon = IconKind.Shot;
            shot.Invalidate();
            if (restoreAfterRepeat && WindowState==FormWindowState.Minimized && !closing) WindowState=repeatWindowState;
            restoreAfterRepeat=false;
            info.Text="Tangkapan berulang dihentikan.";
        }

        private async Task ScreenshotAsync()
        {
            if (repeatTimer.Enabled) { StopRepeating(); return; }
            if (!shot.Enabled || operation != null) return;
            bool startRepeat=repeat.Checked;
            if (startRepeat)
            {
                repeatTimer.Interval=(int)(interval.Value*1000);
                repeatTimer.Start();
                shot.Icon=IconKind.Pause; shot.Invalidate();
                restoreAfterRepeat=mode.SelectedIndex!=3 && WindowState!=FormWindowState.Minimized;
                if (restoreAfterRepeat) { repeatWindowState=WindowState;WindowState=FormWindowState.Minimized; }
            }
            await CaptureImageAsync(startRepeat && restoreAfterRepeat);
        }

        private async Task CaptureImageAsync(bool waitForMinimize=false)
        {
            if (operation != null || !shot.Enabled) return;
            BeginOperation("Mengambil gambar…");
            bool hide = mode.SelectedIndex!=3 && WindowState != FormWindowState.Minimized;
            try
            {
                var selectedWindow = mode.SelectedIndex == 3 ? window.SelectedItem as WindowSource : null;
                string path = NewPath("Gambar", imageChoice==0 ? ".bmp" : imageChoice==1 ? ".png" : ".jpg");
                bool withCursor = imageCursor.Checked;
                var settings = new ImageOutputOptions
                {
                    JpegQuality=imageChoice==2 ? 75 : imageChoice==3 ? 95 : (int)jpegQuality.Value,
                    LogoPath=logo.Checked ? preferences.LogoPath : null,
                    LogoWidthPercent=preferences.LogoWidthPercent
                };
                if (hide) { Hide(); await Task.Delay(220); }
                else if (waitForMinimize) await Task.Delay(220);
                var box = selectedWindow == null ? BoundsToCapture() : Rectangle.Empty;
                await Task.Run(() =>
                {
                    if (selectedWindow != null) CaptureSources.SaveWindowScreenshot(path, selectedWindow, windowCrop, withCursor, settings);
                    else CaptureSources.SaveScreenshot(path, box, withCursor, settings);
                });
                if (shutter.Checked) PlayShutter();
                info.Text = repeatTimer.Enabled ? "Repeat capture  ·  Tekan tombol gambar lagi untuk berhenti." : "Gambar tersimpan  ·  " + path;
                if (pageIndex == 0 && tabIndex > 0) RefreshLibrary();
            }
            catch (Exception ex) { StopRepeating(); if (hide) Show(); Report(ex); }
            finally { if (hide) { Show(); Activate(); } EndOperation(); }
        }

        private void BeginOperation(string text) { operation = text; UpdateControls(); }

        private void EndOperation()
        {
            operation = null;
            UpdateControls();
            if (closing) BeginInvoke(new Action(Close));
        }

        private void Report(Exception ex)
        {
            info.Text = ex.Message.Split('\n')[0].Trim();
            MessageBox.Show(this, ex.Message, "Studio Rekam", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void RefreshLibrary()
        {
            library.BeginUpdate();
            try
            {
                library.Items.Clear();
                var directory = new DirectoryInfo(preferences.Folder);
                if (directory.Exists)
                {
                    var extensions = tabIndex == 1 ? new[] { ".mp4" } : tabIndex == 2 ? new[] { ".png", ".jpg", ".bmp" } : new[] { ".m4a" };
                    var files = directory.EnumerateFiles().Where(f => extensions.Contains(f.Extension, StringComparer.OrdinalIgnoreCase)).OrderByDescending(f => f.LastWriteTimeUtc);
                    foreach (var file in files)
                    {
                        var row = new ListViewItem(file.Name) { Tag = file.FullName };
                        row.SubItems.Add(file.Extension.Substring(1).ToUpperInvariant());
                        row.SubItems.Add(file.Length < 1048576 ? (file.Length / 1024.0).ToString("0.#") + " KB" :
                            (file.Length / 1048576.0).ToString("0.#") + " MB");
                        row.SubItems.Add(file.LastWriteTime.ToString("dd MMM yyyy  HH:mm"));
                        library.Items.Add(row);
                    }
                }
                info.Text = library.Items.Count + " file  ·  " + directory.FullName;
            }
            catch (Exception ex) { info.Text = "Pustaka gagal dibaca. " + ex.Message; }
            finally { library.EndUpdate(); play.Enabled = false; }
        }

        private void OpenFile()
        {
            if (library.SelectedItems.Count == 0) return;
            try { OpenPath((string)library.SelectedItems[0].Tag); }
            catch (Exception ex) { Report(ex); RefreshLibrary(); }
        }

        private void OpenFolder()
        {
            try { Directory.CreateDirectory(preferences.Folder); OpenPath(preferences.Folder); }
            catch (Exception ex) { Report(ex); }
        }

        private static void OpenPath(string path)
        {
            using (Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })) { }
        }

        private void ChooseFolder()
        {
            using (var dialog = new FolderBrowserDialog { Description = "Simpan rekaman dan gambar ke folder", SelectedPath = preferences.Folder })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                preferences.Folder = folderBox.Text = dialog.SelectedPath;
                SavePreferences(); info.Text = "Folder hasil  ·  " + preferences.Folder;
            }
        }

        private void SavePreferences()
        {
            try
            {
                StoreMediaSettings();
                preferences.Cursor = cursor.Checked; preferences.SystemAudio = speaker.Checked;
                preferences.MinimizeOnRecord = minimize.Checked; preferences.GlobalKeys = hotkeys.Checked;
                preferences.StopMinutes = (int)stopMinutes.Value;
                preferences.Save();
            }
            catch (Exception ex) { Report(ex); }
        }

        private void SetHotkeys()
        {
            if (!IsHandleCreated || loadingMedia || closing) return;
            var unavailable = new List<string>();
            bool editing=shortcutBoxes.Any(box=>box.Focused);
            for(int i=0;i<shortcutKeys.Length;i++) UnregisterHotKey(Handle,800+i);
            for (int i = 0; i < shortcutKeys.Length; i++)
            {
                uint mods=0x4000;
                Keys keys=shortcutKeys[i];
                if ((keys & Keys.Alt)!=0) mods|=1;
                if ((keys & Keys.Control)!=0) mods|=2;
                if ((keys & Keys.Shift)!=0) mods|=4;
                localShortcuts[i] = !editing && hotkeys.Checked && shortcutOn[i].Checked &&
                    !RegisterHotKey(Handle,800+i,mods,(uint)(keys & Keys.KeyCode));
                if (localShortcuts[i])
                    unavailable.Add(KeyLabel(keys));
            }
            var names=new[]{"Rekam / stop","Jeda / lanjut","Ambil gambar"};
            for(int i=0;i<3;i++) tips.SetToolTip(new Control[]{record,pause,shot}[i],names[i]+(shortcutOn[i].Checked?" ("+KeyLabel(shortcutKeys[i])+")":""));
            keyInfo.Text=unavailable.Count>0 ? "Hanya aktif di jendela Studio Rekam: "+string.Join(", ",unavailable) :
                string.Join("     ",Enumerable.Range(0,3).Where(i=>shortcutOn[i].Checked).Select(i=>KeyLabel(shortcutKeys[i])+"  "+names[i]));
        }

        private void RunShortcut(int index)
        {
            BeginInvoke(new Action(async () =>
            {
                if (!Enabled || closing || !shortcutOn[index].Checked || !hotkeys.Checked || shortcutBoxes.Any(box=>box.Focused)) return;
                if (index == 0) await ToggleRecordingAsync();
                else if (index == 1) await PauseAsync();
                else await ScreenshotAsync();
            }));
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            for (int i = 0; i < shortcutKeys.Length; i++)
            {
                if (localShortcuts[i] && keyData == shortcutKeys[i] && Enabled && !closing)
                {
                    // Ignore auto-repeat while the same physical key remains down.
                    if ((msg.LParam.ToInt64() & (1L << 30)) == 0) RunShortcut(i);
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312 && Enabled && !closing)
            {
                int id = m.WParam.ToInt32() - 800;
                if (id >= 0 && id < shortcutKeys.Length)
                {
                    RunShortcut(id);
                    return;
                }
            }
            base.WndProc(ref m);
        }

        private async void OnClosing(object sender, FormClosingEventArgs e)
        {
            closing = true;
            StopRepeating();
            if (operation != null || recorder != null)
            {
                e.Cancel = true;
                if (operation == null) await StopRecordingAsync();
                return;
            }
            scanVersion++;
            SavePreferences();
            for (int i = 0; i < shortcutKeys.Length; i++) UnregisterHotKey(Handle, 800 + i);
        }

        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr window, int id);
    }
}
