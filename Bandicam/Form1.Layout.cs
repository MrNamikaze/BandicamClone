using System;
using System.Drawing;
using System.Windows.Forms;
using System.Linq;
using System.Runtime.InteropServices;

namespace Bandicam
{
    public partial class Form1
    {
        private static readonly Color Canvas = Color.FromArgb(47, 57, 71);
        private static readonly Color Surface = Color.FromArgb(62, 77, 96);
        private static readonly Color Rail = Color.FromArgb(42, 49, 59);
        private static readonly Color ToolsColor = Color.FromArgb(36, 42, 51);
        private static readonly Color Blue = Color.FromArgb(76, 123, 186);
        private static readonly Color ModeBlue = Color.FromArgb(69, 100, 144);
        private static readonly Color Soft = Color.FromArgb(190, 201, 215);
        private static readonly string[] Modes =
        {
            "Fullscreen",
            "Rectangle area",
            "Device recording",
            "Specific window",
            "Game recording",
            "Audio only",
            "Around mouse"
        };
        private static readonly IconKind[] ModeIcons =
        {
            IconKind.Screen,
            IconKind.Area,
            IconKind.Device,
            IconKind.Window,
            IconKind.Game,
            IconKind.Audio
        };
        private readonly Panel[] pages = new Panel[5];
        private readonly StudioButton[] navigation = new StudioButton[5], tabs = new StudioButton[4], modeButtons = new StudioButton[6];
        private readonly ComboBox mode = Drop(), monitor = Drop(), camera = Drop(), microphone = Drop(), window = Drop(), gameDisplay = Drop();
        private readonly CheckBox cursor = Check("Show mouse cursor"), speaker = Check("Rekam suara sistem");
        private readonly CheckBox minimize = Check("Minimalkan jendela saat mulai merekam"), hotkeys = Check("Aktifkan pintasan global");
        private readonly Label state = Caption("Please select a recording mode", 10), elapsed = Caption("", 11), info = Caption("", 10), keyInfo = Caption("", 9), areaInfo = Caption("Area belum dipilih", 10), sourceTitle = Caption("", 10);
        private readonly TextBox folderBox = PathBox(), encoderBox = PathBox(), captionText = new TextBox
        {
            Dock = DockStyle.Fill,
            MaxLength = 240
        };
        private readonly NumericUpDown stopMinutes = new NumericUpDown
        {
            Minimum = 0,
            Maximum = 1440,
            Width = 92
        };
        private readonly StudioButton record = Tool(IconKind.Record, "REC"), pause = Tool(IconKind.Pause, "Jeda / lanjut"), shot = Tool(IconKind.Shot, "Ambil gambar");
        private readonly Button pick = ActionButton("Pilih area…"), scan = ActionButton("Muat ulang perangkat"), play = ActionButton("Buka file");
        private readonly ListView library = new ListView();
        private readonly Panel homeHost = new Panel
        {
            Dock = DockStyle.Fill,
            Margin = Padding.Empty
        };
        private readonly TableLayoutPanel homeTiles = Grid(1, 3), setup = Grid(1, 7), libraryPanel = Grid(1, 2), sourceRow = Grid(1, 1);
        private StudioButton displayTool, deviceTool, gameTool, micTool, speakerTool, cursorTool, webcamTool, textTool, compactTool;
        private ToolTip tips;
        private int pageIndex, tabIndex;
        private bool showSetup, compact;
        private Size expandedSize, expandedMinimum;
        private string overlayDevice;
        private static Label Caption(string text, float size, bool bold = false)
        {
            return new Label
            {
                Text = text,
                Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
                ForeColor = Soft,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                Dock = DockStyle.Fill,
                Margin = Padding.Empty
            };
        }

        private static ComboBox Drop()
        {
            return new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Dock = DockStyle.Fill,
                FlatStyle = FlatStyle.Flat,
                BackColor = Surface,
                ForeColor = Color.White,
                Margin = new Padding(0, 4, 6, 0)
            };
        }

        private static CheckBox Check(string text)
        {
            return new CheckBox
            {
                Text = text,
                ForeColor = Color.White,
                Anchor = AnchorStyles.Left,
                AutoSize = true
            };
        }

        private static TextBox PathBox()
        {
            return new TextBox
            {
                ReadOnly = true,
                Dock = DockStyle.Fill,
                ForeColor = Color.White,
                BackColor = Rail,
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(0, 6, 8, 0)
            };
        }

        private static Button ActionButton(string text)
        {
            var b = new Button
            {
                Text = text,
                AutoSize = true,
                FlatStyle = FlatStyle.Flat,
                BackColor = Surface,
                ForeColor = Color.White,
                Cursor = Cursors.Hand,
                Padding = new Padding(6, 2, 6, 2),
                Margin = new Padding(0, 2, 6, 2)
            };
            b.FlatAppearance.BorderSize = 0;
            return b;
        }

        private static StudioButton Tool(IconKind icon, string name)
        {
            return new StudioButton(icon, name)
            {
                BackColor = ToolsColor,
                ForeColor = Soft,
                AccessibleName = name
            };
        }

        private static TableLayoutPanel Grid(int cols, int rows)
        {
            return new TableLayoutPanel
            {
                ColumnCount = cols,
                RowCount = rows,
                Dock = DockStyle.Fill,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                GrowStyle = TableLayoutPanelGrowStyle.FixedSize
            };
        }

        private static void Rows(TableLayoutPanel grid, params int[] sizes)
        {
            foreach (int h in sizes)
                grid.RowStyles.Add(h == 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, h));
        }

        private static void Columns(TableLayoutPanel grid, params int[] sizes)
        {
            foreach (int w in sizes)
                grid.ColumnStyles.Add(w == 0 ? new ColumnStyle(SizeType.Percent, 100) : new ColumnStyle(SizeType.Absolute, w));
        }

        private static FlowLayoutPanel Buttons(params Control[] controls)
        {
            var flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                WrapContents = false,
                Margin = Padding.Empty
            };
            flow.Controls.AddRange(controls);
            return flow;
        }

        private static TableLayoutPanel Pair(Control left, Control right, int rightWidth)
        {
            var row = Grid(2, 1);
            Columns(row, 0, rightWidth);
            Rows(row, 0);
            row.Controls.Add(left, 0, 0);
            row.Controls.Add(right, 1, 0);
            return row;
        }

        private void BuildLayout()
        {
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 10f);
            BackColor = Canvas;
            ForeColor = Color.White;
            Text = "Studio Rekam";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(785, 723);
            MinimumSize = new Size(760, 560);
            tips = new ToolTip(components);
            var root = Grid(1, 5);
            Rows(root, 42, 76, 43, 0, 44);
            Controls.Add(root);
            root.Controls.Add(BuildTitle(), 0, 0);
            root.Controls.Add(BuildToolbar(), 0, 1);
            root.Controls.Add(BuildStatus(), 0, 2);
            var body = Grid(2, 1);
            Columns(body, 198, 0);
            Rows(body, 0);
            root.Controls.Add(body, 0, 3);
            body.Controls.Add(BuildRail(), 0, 0);
            var host = new Panel
            {
                Dock = DockStyle.Fill,
                Margin = Padding.Empty,
                Padding = new Padding(24, 18, 24, 12)
            };
            body.Controls.Add(host, 1, 0);
            for (int i = 0; i < pages.Length; i++)
            {
                pages[i] = new Panel
                {
                    Dock = DockStyle.Fill,
                    Margin = Padding.Empty,
                    AutoScroll = true
                };
                host.Controls.Add(pages[i]);
            }

            BuildHome();
            BuildGeneral();
            BuildVideo();
            BuildImage();
            BuildAbout();
            info.BackColor = Surface;
            info.TextAlign = ContentAlignment.MiddleCenter;
            root.Controls.Add(info, 0, 4);
            ShowPage(0);
            ShowTab(0);
            ResumeLayout(true);
        }

        private StudioButton AddTool(TableLayoutPanel row, int column, IconKind icon, string name, Action action, Color background, int size)
        {
            var b = Tool(icon, name);
            b.BackColor = background;
            b.SymbolSize = size;
            b.Click += (s, e) => action();
            tips.SetToolTip(b, name);
            row.Controls.Add(b, column, 0);
            return b;
        }

        private Control BuildTitle()
        {
            var row = Grid(8, 1);
            Columns(row, 0, 40, 40, 40, 40, 40, 40, 40);
            Rows(row, 0);
            row.BackColor = Surface;
            var brand = new Panel
            {
                Dock = DockStyle.Fill,
                Margin = Padding.Empty,
                AccessibleName = "Studio Rekam"
            };
            brand.Paint += (s, e) =>
            {
                int pad = (int)(10 * e.Graphics.DpiX / 96);
                using (var f = new Font("Segoe UI", 14, FontStyle.Bold))
                {
                    var flags = TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
                    var bounds = new Rectangle(pad, 0, brand.Width - pad, brand.Height);
                    TextRenderer.DrawText(e.Graphics, "STUDIO", f, bounds, Color.White, flags);
                    bounds.X += TextRenderer.MeasureText(e.Graphics, "STUDIO", f, Size.Empty, TextFormatFlags.NoPadding).Width;
                    TextRenderer.DrawText(e.Graphics, "REKAM", f, bounds, Color.FromArgb(249, 74, 78), flags);
                }
            };
            brand.MouseDown += (s, e) =>
            {
                if (e.Button == MouseButtons.Left)
                {
                    ReleaseCapture();
                    SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
                }
            };
            brand.DoubleClick += (s, e) => ToggleMaximize();
            row.Controls.Add(brand, 0, 0);
            var pin = AddTool(row, 1, IconKind.Pin, "Selalu di atas", () =>
            {
            }, Surface, 19);
            pin.Click += (s, e) =>
            {
                TopMost = !TopMost;
                pin.BackColor = TopMost ? Blue : Surface;
            };
            AddTool(row, 2, IconKind.Folder, "Buka folder hasil", OpenFolder, Surface, 20);
            AddTool(row, 3, IconKind.Clock, "Batas durasi rekaman", () =>
            {
                ShowPage(1);
                stopMinutes.Focus();
            }, Surface, 18);
            AddTool(row, 4, IconKind.About, "Tentang Studio Rekam", () => ShowPage(4), Surface, 19);
            AddTool(row, 5, IconKind.Minimize, "Minimalkan", () => WindowState = FormWindowState.Minimized, Surface, 15);
            AddTool(row, 6, IconKind.Maximize, "Maksimalkan / pulihkan", ToggleMaximize, Surface, 15);
            AddTool(row, 7, IconKind.Close, "Tutup", Close, Surface, 17);
            return row;
        }

        private void ToggleMaximize()
        {
            if (compact)
                ToggleCompact();
            MaximizedBounds = Screen.FromControl(this).WorkingArea;
            WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
        }

        private Control BuildToolbar()
        {
            var row = Grid(14, 1);
            Columns(row, 88, 20, 90, 90, 96, 52, 55, 50, 55, 0, 46, 80, 44, 2);
            Rows(row, 0);
            row.BackColor = ToolsColor;
            displayTool = AddTool(row, 0, IconKind.Area, "Screen recording", () => ShowScreenMenu(), Blue, 38);
            var down = AddTool(row, 1, IconKind.Down, "Pilih mode layar", () =>
            {
            }, Blue, 12);
            down.Click += (s, e) => ShowScreenMenu();
            deviceTool = AddTool(row, 2, IconKind.Device, "Device recording", () => SelectMode(2), Surface, 33);
            gameTool = AddTool(row, 3, IconKind.Game, "Game recording", () => SelectMode(4), Surface, 34);
            webcamTool = AddTool(row, 4, IconKind.Camera, "Overlay webcam", () => ShowWebcams(), ToolsColor, 27);
            webcamTool.Margin = new Padding(8);
            speakerTool = AddTool(row, 5, IconKind.Speaker, "Aktifkan / matikan suara sistem", () => speaker.Checked = !speaker.Checked, ToolsColor, 25);
            micTool = AddTool(row, 6, IconKind.Audio, "Pilih mikrofon", () => ShowMicrophones(), ToolsColor, 25);
            cursorTool = AddTool(row, 7, IconKind.Cursor, "Sertakan penunjuk mouse", () => cursor.Checked = !cursor.Checked, ToolsColor, 23);
            textTool = AddTool(row, 8, IconKind.Text, "Teks di dalam video", () =>
            {
                ShowPage(2);
                EditVideoSettings(true);
            }, ToolsColor, 23);
            pause.SymbolSize = 24;
            shot.SymbolSize = 25;
            record.Font = new Font("Segoe UI", 15, FontStyle.Bold);
            row.Controls.Add(pause, 10, 0);
            row.Controls.Add(record, 11, 0);
            row.Controls.Add(shot, 12, 0);
            modeMenuButton = down;
            return row;
        }

        private StudioButton modeMenuButton;
        private Control BuildStatus()
        {
            var row = Grid(8, 1);
            Columns(row, 40, 0, 84, 36, 36, 36, 8, 38);
            Rows(row, 0);
            row.BackColor = Surface;
            AddTool(row, 0, IconKind.Grid, "Get Started", () => ShowTab(0), Surface, 17);
            row.Controls.Add(state, 1, 0);
            row.Controls.Add(elapsed, 2, 0);
            AddTool(row, 3, IconKind.Video, "Videos", () => ShowTab(1), Surface, 18);
            AddTool(row, 4, IconKind.Image, "Images", () => ShowTab(2), Surface, 18);
            AddTool(row, 5, IconKind.Audio, "Audios", () => ShowTab(3), Surface, 17);
            compactTool = AddTool(row, 7, IconKind.Up, "Perkecil / perluas panel", ToggleCompact, Surface, 17);
            return row;
        }

        private void ToggleCompact()
        {
            if (!compact)
            {
                if (WindowState == FormWindowState.Maximized)
                    WindowState = FormWindowState.Normal;
                expandedSize = Size;
                expandedMinimum = MinimumSize;
                compact = true;
                int height = compactTool.PointToScreen(new Point(0, compactTool.Height)).Y - Top;
                MinimumSize = new Size(MinimumSize.Width, height);
                Height = height;
            }
            else
            {
                compact = false;
                MinimumSize = expandedMinimum;
                Size = expandedSize;
            }

            compactTool.Icon = compact ? IconKind.Down : IconKind.Up;
            compactTool.Invalidate();
        }

        private Control BuildRail()
        {
            var rail = Grid(1, 8);
            Rows(rail, 13, 62, 62, 62, 62, 62, 0, 68);
            rail.BackColor = Rail;
            string[] titles =
            {
                "Home",
                "General",
                "Video",
                "Image",
                "About"
            };
            IconKind[] icons =
            {
                IconKind.Home,
                IconKind.General,
                IconKind.Video,
                IconKind.Image,
                IconKind.About
            };
            for (int i = 0; i < titles.Length; i++)
            {
                int id = i;
                var nav = new StudioButton(icons[i], titles[i], ButtonLayout.Navigation)
                {
                    SymbolSize = 22,
                    BackColor = Rail,
                    ForeColor = Soft
                };
                nav.Click += (s, e) =>
                {
                    if (id == 0)
                        ShowTab(0);
                    else
                        ShowPage(id);
                };
                navigation[i] = nav;
                rail.Controls.Add(nav, 0, i + 1);
            }

            var folder = ActionButton("Open output folder");
            folder.Anchor = AnchorStyles.None;
            folder.Click += (s, e) => OpenFolder();
            rail.Controls.Add(folder, 0, 7);
            return rail;
        }

        private void BuildHome()
        {
            var main = Grid(1, 3);
            Rows(main, 48, 1, 0);
            pages[0].Controls.Add(main);
            var strip = Grid(5, 1);
            Columns(strip, 117, 89, 91, 90, 0);
            Rows(strip, 0);
            string[] names =
            {
                "Get Started",
                "Videos",
                "Images",
                "Audios"
            };
            for (int i = 0; i < names.Length; i++)
            {
                int id = i;
                var b = new StudioButton(IconKind.None, names[i], ButtonLayout.Tab)
                {
                    BackColor = Canvas,
                    ForeColor = Soft
                };
                b.Click += (s, e) => ShowTab(id);
                tabs[i] = b;
                strip.Controls.Add(b, i, 0);
            }

            main.Controls.Add(strip, 0, 0);
            main.Controls.Add(new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Color.FromArgb(82, 94, 110) }, 0, 1);
            main.Controls.Add(homeHost, 0, 2);
            homeHost.Controls.Add(homeTiles);
            homeHost.Controls.Add(setup);
            homeHost.Controls.Add(libraryPanel);
            homeTiles.Padding = new Padding(0, 20, 0, 0);
            Rows(homeTiles, 264, 84, 0);
            homeTiles.SizeChanged += (s, e) =>
            {
                float scale = DeviceDpi / 96f;
                int available = Math.Max(0, homeTiles.ClientSize.Height - homeTiles.Padding.Vertical);
                float hintHeight = Math.Min(84 * scale, available / 4f);
                homeTiles.RowStyles[0].Height = Math.Min(264 * scale, available - hintHeight);
                homeTiles.RowStyles[1].Height = hintHeight;
            };
            var tiles = Grid(3, 2);
            for (int i = 0; i < 3; i++)
                tiles.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
            Rows(tiles, 0, 0);
            int[] order =
            {
                1,
                0,
                3,
                2,
                4,
                5
            };
            for (int i = 0; i < order.Length; i++)
            {
                int id = order[i];
                var b = new StudioButton(ModeIcons[id], Modes[id], ButtonLayout.Tile)
                {
                    SymbolSize = 47,
                    BackColor = Surface,
                    ForeColor = Color.White,
                    Margin = new Padding(1)
                };
                b.Click += (s, e) =>
                {
                    if (id == 0 || id == 1 || id == 3) ShowScreenMenu(id);
                    else SelectMode(id);
                };
                modeButtons[id] = b;
                tiles.Controls.Add(b, i % 3, i / 3);
            }

            homeTiles.Controls.Add(tiles, 0, 0);
            var hint = Caption("Select the recording mode you want to use.", 13);
            hint.TextAlign = ContentAlignment.MiddleCenter;
            hint.ForeColor = Color.White;
            homeTiles.Controls.Add(hint, 0, 1);
            setup.Padding = new Padding(2, 18, 2, 0);
            Rows(setup, 38, 38, 32, 45, 45, 48, 0);
            mode.Items.AddRange(Modes);
            setup.Controls.Add(Caption("Recording mode", 13, true), 0, 0);
            setup.Controls.Add(mode, 0, 1);
            setup.Controls.Add(sourceTitle, 0, 2);
            setup.Controls.Add(sourceRow, 0, 3);
            setup.Controls.Add(scan, 0, 4);
            scan.Anchor = AnchorStyles.Left;
            var back = ActionButton("‹  Get Started");
            back.Click += (s, e) => ShowTab(0);
            back.Anchor = AnchorStyles.Left;
            setup.Controls.Add(back, 0, 5);
            BuildLibrary();
        }

        private void BuildLibrary()
        {
            libraryPanel.Padding = new Padding(0, 18, 0, 0);
            Rows(libraryPanel, 0, 44);
            library.Dock = DockStyle.Fill;
            library.View = View.Details;
            library.FullRowSelect = true;
            library.MultiSelect = false;
            library.HideSelection = false;
            library.BackColor = Rail;
            library.ForeColor = Color.White;
            library.BorderStyle = BorderStyle.None;
            library.Columns.Add("File", 220);
            library.Columns.Add("Jenis", 55);
            library.Columns.Add("Ukuran", 82);
            library.Columns.Add("Waktu", 145);
            libraryPanel.Controls.Add(library, 0, 0);
            var open = ActionButton("Buka folder");
            open.Click += (s, e) => OpenFolder();
            var refresh = ActionButton("Muat ulang");
            refresh.Click += (s, e) => RefreshLibrary();
            library.DoubleClick += (s, e) => OpenFile();
            play.Click += (s, e) => OpenFile();
            library.SelectedIndexChanged += (s, e) => play.Enabled = library.SelectedItems.Count == 1;
            play.Enabled = false;
            libraryPanel.Controls.Add(Buttons(play, open, refresh), 0, 1);
        }

        private TableLayoutPanel SettingsPage(int index, string title, params int[] heights)
        {
            var grid = Grid(1, heights.Length + 1);
            Rows(grid, new[] { 50 }.Concat(heights).ToArray());
            grid.MinimumSize = new Size(0, heights.Sum() + 50);
            pages[index].Controls.Add(grid);
            grid.Controls.Add(Caption(title, 15, true), 0, 0);
            return grid;
        }

        private void BuildGeneral()
        {
            var grid = SettingsPage(1, "General", 26, 42, 26, 42, 38, 38, 46, 30, 36, 0);
            grid.Controls.Add(Caption("Folder hasil", 10), 0, 1);
            var folder = ActionButton("Pilih folder…");
            folder.Click += (s, e) => ChooseFolder();
            grid.Controls.Add(Pair(folderBox, folder, 110), 0, 2);
            grid.Controls.Add(Caption("Mesin rekam", 10), 0, 3);
            grid.Controls.Add(encoderBox, 0, 4);
            grid.Controls.Add(minimize, 0, 5);
            grid.Controls.Add(hotkeys, 0, 6);
            grid.Controls.Add(keyInfo, 0, 7);
            grid.Controls.Add(Caption("Hentikan otomatis setelah (menit, 0 untuk manual)", 10), 0, 8);
            grid.Controls.Add(stopMinutes, 0, 9);
        }

        private void BuildAbout()
        {
            var grid = SettingsPage(4, "About", 48, 32, 32, 0);
            grid.Controls.Add(Caption("Studio Rekam", 18, true), 0, 1);
            grid.Controls.Add(Caption("Perekam layar, perangkat video, dan audio untuk Windows.", 11), 0, 2);
            grid.Controls.Add(Caption(".NET Framework 4.8   ·   Windows Media Foundation", 10), 0, 3);
        }

        private void ShowPage(int index)
        {
            pageIndex = index;
            for (int i = 0; i < pages.Length; i++)
            {
                pages[i].Visible = i == index;
                navigation[i].ForeColor = i == index ? Color.White : Soft;
                navigation[i].Font = i == index ? activeTabFont : Font;
                navigation[i].BackColor = i == index ? Color.FromArgb(47, 55, 66) : Rail;
            }
        }

        private void ShowTab(int index)
        {
            ShowPage(0);
            tabIndex = index;
            showSetup = false;
            RenderHome();
            if (index > 0)
                RefreshLibrary();
        }

        private void RenderHome()
        {
            for (int i = 0; i < tabs.Length; i++)
            {
                tabs[i].ForeColor = i == tabIndex ? Color.White : Soft;
                tabs[i].Font = i == tabIndex ? activeTabFont : Font;
            }

            homeTiles.Visible = tabIndex == 0 && !showSetup;
            setup.Visible = tabIndex == 0 && showSetup;
            libraryPanel.Visible = tabIndex > 0;
        }

        private readonly Font activeTabFont = new Font("Segoe UI", 10, FontStyle.Bold);
        private async void SelectMode(int index)
        {
            if (recorder != null || operation != null)
                return;
            mode.SelectedIndex = index;
            ShowPage(0);
            tabIndex = 0;
            showSetup = true;
            RenderHome();
            if (index == 5 && !speaker.Checked && !(microphone.SelectedItem is CaptureDevice))
                speaker.Checked = true;
            if (index == 1 && !region.HasValue)
                await PickAreaAsync();
            UpdateControls();
        }

        private readonly ContextMenuStrip deviceMenu;

        private void ShowDeviceMenu(Control anchor, Action<ContextMenuStrip> populate)
        {
            if (deviceMenu.Visible) deviceMenu.Close();
            // WinForms still uses the dropdown handle after Closed. The form owns the
            // dropdown; only replace its device entries when it is about to reopen.
            while (deviceMenu.Items.Count > 0)
                deviceMenu.Items[deviceMenu.Items.Count - 1].Dispose();
            populate(deviceMenu);
            deviceMenu.Show(anchor, 0, anchor.Height);
        }

        private void ShowWebcams()
        {
            ShowDeviceMenu(webcamTool, menu =>
            {
                var off = (ToolStripMenuItem)menu.Items.Add("Tanpa overlay", null, (s, e) =>
                {
                    overlayDevice = null;
                    UpdateControls();
                });
                off.Checked = overlayDevice == null;
                foreach (var d in camera.Items.OfType<CaptureDevice>())
                {
                    var item = (ToolStripMenuItem)menu.Items.Add(d.Name, null, (s, e) =>
                    {
                        overlayDevice = d.InputName;
                        UpdateControls();
                    });
                    item.Checked = overlayDevice == d.InputName;
                }

                if (!camera.Items.OfType<CaptureDevice>().Any())
                    menu.Items.Add("Kamera tidak ditemukan").Enabled = false;
            });
        }

        private void ShowMicrophones()
        {
            ShowDeviceMenu(micTool, menu =>
            {
                foreach (var device in microphone.Items)
                {
                    var item = (ToolStripMenuItem)menu.Items.Add(device.ToString(), null, (s, e) => microphone.SelectedItem = device);
                    item.Checked = Equals(microphone.SelectedItem, device);
                }
            });
        }

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr window, int msg, IntPtr wParam, IntPtr lParam);
    }
}
