using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Bandicam
{
    public partial class Form1
    {
        private static readonly string[] ImageFormats = { "BMP", "PNG", "JPG - Normal", "JPG - High quality", "JPG - Custom quality (20~100)" };
        private static readonly int[] Rates = { 15, 24, 30, 60 }, QualityLevels = { 50, 70, 90 }, AudioRates = { 96, 128, 160, 192 };
        private readonly RadioButton[] formatChoices = new RadioButton[ImageFormats.Length];
        private readonly CheckBox[] shortcutOn = { Check("Record/Stop Hotkey"), Check("Pause Hotkey"), Check("Hotkey") };
        private readonly ShortcutBox[] shortcutBoxes = new ShortcutBox[3];
        private readonly CheckBox clicks = Check("Add mouse click effects"), webcam = Check("Add webcam overlay");
        private readonly CheckBox repeat = Check("Repeat screen capture"), imageCursor = Check("Show mouse cursor"),
            logo = Check("Add logo overlay"), shutter = Check("Enable shutter sound");
        private readonly NumericUpDown interval = Number(0.1m, 3600, 1), jpegQuality = Number(20, 100, 0);
        private readonly Label videoDetails = SummaryLabel(), audioDetails = SummaryLabel();
        private bool loadingMedia = true;
        private int imageChoice;
        private Timer repeatTimer;
        private System.Media.SoundPlayer shutterPlayer;

        private void PlayShutter()
        {
            if (shutterPlayer == null)
            {
                var stream = typeof(Form1).Assembly.GetManifestResourceStream("Bandicam.Shutter.wav");
                shutterPlayer = new System.Media.SoundPlayer(stream);
                shutterPlayer.Disposed += (s, e) => stream.Dispose();
                components.Add(shutterPlayer);
            }
            shutterPlayer.Play();
        }

        private static NumericUpDown Number(decimal minimum, decimal maximum, int decimals)
        {
            return new NumericUpDown { Minimum = minimum, Maximum = maximum, DecimalPlaces = decimals,
                Increment = decimals == 0 ? 1 : 0.1m, Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle,
                BackColor = Surface, ForeColor = Color.White, Margin = new Padding(0,4,0,2) };
        }

        private static Label SummaryLabel()
        {
            var label = Caption("", 10);
            label.BackColor = Surface;
            label.Padding = new Padding(12,0,4,0);
            label.Margin = new Padding(0,1,0,1);
            return label;
        }

        private TableLayoutPanel MediaPage(int index, string top, string bottom)
        {
            var grid = Grid(2,9);
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,60));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,40));
            grid.Padding = new Padding(4,6,0,0);
            Rows(grid,45,34,34,34,34,34,28,44,0);
            grid.MinimumSize = new Size(0,470);
            pages[index].Controls.Add(grid);
            AddHeader(grid, top, 0);
            AddHeader(grid, bottom, 7);
            return grid;
        }

        private static void AddHeader(TableLayoutPanel grid, string title, int row)
        {
            var section = Grid(1,2);
            Rows(section,0,1);
            section.Margin = new Padding(0,0,0,5);
            var heading = Caption(title,10,true);
            heading.ForeColor = Color.White;
            section.Controls.Add(heading,0,0);
            section.Controls.Add(new Panel { Dock=DockStyle.Fill, Margin=Padding.Empty, BackColor=Color.FromArgb(82,94,110) },0,1);
            grid.Controls.Add(section,0,row);
            grid.SetColumnSpan(section,2);
        }

        private static Button SettingButton(string label, Action action)
        {
            var b = ActionButton(label);
            b.AutoSize=false; b.Dock=DockStyle.Fill; b.BackColor=Color.FromArgb(85,100,121);
            b.Margin=new Padding(1,2,0,2); b.Padding=Padding.Empty;
            b.Click+=(s,e)=>action();
            return b;
        }

        private static void StyleChoice(ButtonBase control)
        {
            control.AutoSize = false;
            control.Dock = DockStyle.Fill;
            control.Margin = Padding.Empty;
            control.FlatStyle = FlatStyle.Flat;
            control.Paint += (sender, e) =>
            {
                var g = e.Graphics;
                g.Clear(control.BackColor);
                float scale = g.DpiX / 96f;
                int side = (int)Math.Round(18 * scale);
                var mark = new Rectangle(1, (control.Height-side)/2, side, side);
                bool radio = control is RadioButton;
                bool selected = radio ? ((RadioButton)control).Checked : ((CheckBox)control).Checked;
                Color color = control.Enabled ? Color.FromArgb(171,184,199) : Color.FromArgb(108,119,133);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = new Pen(color, 1.5f * scale))
                {
                    if (radio) g.DrawEllipse(pen, mark); else g.DrawRectangle(pen, mark);
                    if (selected && radio)
                        using (var brush = new SolidBrush(color))
                            g.FillEllipse(brush, Rectangle.Inflate(mark, -side/5, -side/5));
                    if (selected && !radio)
                    {
                        pen.Width = 2.5f * scale;
                        g.DrawLines(pen, new[] { new Point(3,mark.Top+side/2), new Point(side*2/5,mark.Bottom-side/4),
                            new Point(side-1,mark.Top+side/4) });
                    }
                }
                int left = mark.Right + (int)(9 * scale);
                var label = new Rectangle(left,0,Math.Max(0,control.Width-left),control.Height);
                TextRenderer.DrawText(g,control.Text,control.Font,label,control.Enabled ? Color.White : color,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                if (control.Focused)
                    ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(control.ClientRectangle,-1,-1),color,control.BackColor);
            };
        }

        private void AddShortcut(TableLayoutPanel grid,int row,int index)
        {
            var box = new ShortcutBox { Dock=DockStyle.Fill, BackColor=Surface, ForeColor=Color.White,
                BorderStyle=BorderStyle.None, ReadOnly=true, AccessibleName=shortcutOn[index].Text, Margin=Padding.Empty };
            shortcutBoxes[index]=box;
            box.Enter+=(s,e)=>SetHotkeys();
            box.Leave+=(s,e)=> { if (IsHandleCreated && !closing) BeginInvoke(new Action(SetHotkeys)); };
            box.Assign=keys=>
            {
                if (shortcutKeys.Where((k,i)=>i!=index).Contains(keys))
                { info.Text="Pintasan sudah dipakai untuk aksi lain."; return; }
                shortcutKeys[index]=keys;
                box.Text=KeyLabel(keys);
            };
            shortcutOn[index].CheckedChanged+=(s,e)=>
            {
                box.Enabled=shortcutOn[index].Checked;
                if (!loadingMedia) SetHotkeys();
            };
            grid.Controls.Add(shortcutOn[index],0,row);
            var field = new Panel { Dock=DockStyle.Fill, BackColor=Surface, Padding=new Padding(10,5,5,1), Margin=new Padding(0,1,0,1) };
            field.Controls.Add(box);
            field.Click += (s,e) => box.Focus();
            grid.Controls.Add(field,1,row);
            StyleChoice(shortcutOn[index]);
        }

        private sealed class ShortcutBox : TextBox
        {
            internal Action<Keys> Assign;
            protected override bool ProcessCmdKey(ref Message msg,Keys keyData)
            {
                var key=keyData & Keys.KeyCode;
                if (key==Keys.Tab) return base.ProcessCmdKey(ref msg,keyData);
                if (key==Keys.ControlKey || key==Keys.ShiftKey || key==Keys.Menu) return true;
                if ((key>=Keys.F1 && key<=Keys.F24) || (keyData & (Keys.Alt|Keys.Control))!=0)
                    Assign(keyData);
                return true;
            }
        }

        private static string KeyLabel(Keys keys) { return new KeysConverter().ConvertToString(keys); }

        private void BuildVideo()
        {
            var grid=MediaPage(2,"Record","Format - MP4");
            AddShortcut(grid,1,0); AddShortcut(grid,2,1);
            grid.Controls.Add(cursor,0,3); grid.Controls.Add(clicks,0,4); grid.Controls.Add(webcam,0,5);
            foreach (var choice in new[] {cursor, clicks, webcam}) StyleChoice(choice);
            var settings=SettingButton("Settings",()=>EditVideoSettings(false));
            grid.Controls.Add(settings,1,5);
            webcam.CheckedChanged+=(s,e)=>
            {
                if (loadingMedia) return;
                if (!webcam.Checked) overlayDevice=null;
                else if (overlayDevice==null) overlayDevice=camera.Items.OfType<CaptureDevice>().FirstOrDefault()?.InputName;
                if (webcam.Checked && overlayDevice==null) { webcam.Checked=false; info.Text="Kamera belum terdeteksi."; }
                UpdateControls();
            };
            var format=Grid(2,4); Columns(format,125,0); Rows(format,68,68,36,0);
            grid.Controls.Add(format,0,8); grid.SetColumnSpan(format,2);
            var v=Caption("Video",10); v.TextAlign=ContentAlignment.TopLeft; v.Padding=new Padding(0,7,0,0);
            var a=Caption("Audio",10); a.TextAlign=v.TextAlign; a.Padding=v.Padding;
            format.Controls.Add(v,0,0); format.Controls.Add(videoDetails,1,0);
            format.Controls.Add(a,0,1); format.Controls.Add(audioDetails,1,1);
            var buttons=Grid(2,1); Columns(buttons,0,0);
            Button presets=null;
            presets=SettingButton("Presets   ▾",()=>ShowDeviceMenu(presets,menu=>
            {
                AddPreset(menu,"Small file · 24 fps",24,0,128);
                AddPreset(menu,"Standard · 30 fps",30,1,192);
                AddPreset(menu,"High quality · 60 fps",60,2,192);
            }));
            buttons.Controls.Add(presets,0,0);
            buttons.Controls.Add(SettingButton("Settings",()=>EditVideoSettings(false)),1,0);
            format.Controls.Add(buttons,1,2);
        }

        private void AddPreset(ContextMenuStrip menu,string name,int fps,int quality,int audio)
        {
            var item=(ToolStripMenuItem)menu.Items.Add(name,null,(s,e)=>
            {
                preferences.Fps=fps; preferences.Quality=quality; preferences.AudioKbps=audio; RefreshSummary();
            });
            item.Checked=preferences.Fps==fps && preferences.Quality==quality && preferences.AudioKbps==audio;
        }

        private void RefreshSummary()
        {
            videoDetails.Text=string.Format("H.264 - Media Foundation\r\nFull Size, {0} fps, quality {1}%",preferences.Fps,QualityLevels[preferences.Quality]);
            audioDetails.Text=string.Format("AAC - Advanced Audio Coding\r\n48.0 kHz, stereo, {0} kbps",preferences.AudioKbps);
        }

        private void BuildImage()
        {
            var grid=MediaPage(3,"Capture","Format");
            AddShortcut(grid,1,2);
            grid.Controls.Add(repeat,0,2);
            var timing=Grid(2,1); Columns(timing,85,0);
            timing.Controls.Add(interval,0,0); var seconds=Caption("seconds",10);seconds.Padding=new Padding(8,0,0,0);timing.Controls.Add(seconds,1,0);
            grid.Controls.Add(timing,1,2);
            grid.Controls.Add(imageCursor,0,3); grid.Controls.Add(logo,0,4); grid.Controls.Add(shutter,0,5);
            foreach (var choice in new[] {repeat, imageCursor, logo, shutter}) StyleChoice(choice);
            grid.Controls.Add(SettingButton("Settings",()=>EditLogo()),1,5);
            repeat.CheckedChanged+=(s,e)=> { interval.Enabled=repeat.Checked; if (!repeat.Checked) StopRepeating(); };
            interval.ValueChanged+=(s,e)=>
            {
                if (repeatTimer != null && repeatTimer.Enabled) repeatTimer.Interval = (int)(interval.Value * 1000);
            };
            logo.CheckedChanged+=(s,e)=>
            {
                if (!loadingMedia && logo.Checked && !File.Exists(preferences.LogoPath) && !EditLogo()) logo.Checked=false;
            };
            var formats=Grid(2,6); formats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,60)); formats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,40));
            Rows(formats,35,35,35,35,35,0);
            grid.Controls.Add(formats,0,8); grid.SetColumnSpan(formats,2);
            for (int i=0;i<ImageFormats.Length;i++)
            {
                int index=i;
                var radio=new RadioButton {Text=ImageFormats[i],AutoSize=true,Anchor=AnchorStyles.Left,ForeColor=Color.White};
                StyleChoice(radio);
                radio.CheckedChanged+=(s,e)=> { if(radio.Checked){imageChoice=index; jpegQuality.Enabled=index==4;} };
                formatChoices[i]=radio; formats.Controls.Add(radio,0,i);
            }
            formats.Controls.Add(jpegQuality,1,4);
        }

        private void LoadMediaSettings()
        {
            if (!Rates.Contains(preferences.Fps)) preferences.Fps=30;
            preferences.Quality=Math.Max(0,Math.Min(2,preferences.Quality));
            if (!AudioRates.Contains(preferences.AudioKbps)) preferences.AudioKbps=192;
            shortcutKeys[0]=(Keys)preferences.RecordShortcut; shortcutKeys[1]=(Keys)preferences.PauseShortcut; shortcutKeys[2]=(Keys)preferences.ImageShortcut;
            var enabled=new[]{preferences.RecordKeyEnabled,preferences.PauseKeyEnabled,preferences.ImageKeyEnabled};
            for(int i=0;i<3;i++)
            {
                shortcutOn[i].Checked=enabled[i]; shortcutBoxes[i].Enabled=enabled[i];
                shortcutBoxes[i].Text=KeyLabel(shortcutKeys[i]);
            }
            var format=Array.IndexOf(ImageFormats,preferences.ImageFormat);
            formatChoices[format<0?3:format].Checked=true;
            repeat.Checked=preferences.RepeatImages; interval.Enabled=repeat.Checked;
            interval.Value=Math.Min(interval.Maximum,Math.Max(interval.Minimum,preferences.ImageInterval));
            jpegQuality.Value=Math.Min(100,Math.Max(20,preferences.JpegQuality));
            imageCursor.Checked=preferences.ImageCursor; clicks.Checked=preferences.ClickEffects;
            shutter.Checked=preferences.ShutterSound; logo.Checked=preferences.LogoEnabled && File.Exists(preferences.LogoPath);
            overlayDevice=string.IsNullOrEmpty(preferences.CameraOverlay)?null:preferences.CameraOverlay;
            webcam.Checked=overlayDevice!=null;
            loadingMedia=false;
            RefreshSummary();
        }

        private void StoreMediaSettings()
        {
            preferences.RecordShortcut=(int)shortcutKeys[0]; preferences.PauseShortcut=(int)shortcutKeys[1]; preferences.ImageShortcut=(int)shortcutKeys[2];
            preferences.RecordKeyEnabled=shortcutOn[0].Checked; preferences.PauseKeyEnabled=shortcutOn[1].Checked; preferences.ImageKeyEnabled=shortcutOn[2].Checked;
            preferences.RepeatImages=repeat.Checked; preferences.ImageInterval=interval.Value;
            preferences.ImageCursor=imageCursor.Checked; preferences.ClickEffects=clicks.Checked;
            preferences.ShutterSound=shutter.Checked; preferences.LogoEnabled=logo.Checked;
            preferences.ImageFormat=ImageFormats[imageChoice]; preferences.JpegQuality=(int)jpegQuality.Value;
            preferences.CameraOverlay=overlayDevice??"";
        }

        private Form OptionsDialog(string title,int rows,out TableLayoutPanel grid)
        {
            var dialog=new Form {Text=title,Font=Font,BackColor=Canvas,ForeColor=Color.White,
                ClientSize=new Size(470,54+rows*39),FormBorderStyle=FormBorderStyle.FixedDialog,
                MaximizeBox=false,MinimizeBox=false,StartPosition=FormStartPosition.CenterParent,AutoScaleMode=AutoScaleMode.Dpi};
            grid=Grid(2,rows+1); grid.Padding=new Padding(12); Columns(grid,140,0);
            for(int i=0;i<rows;i++) Rows(grid,39);
            Rows(grid,0);
            var ok=ActionButton("OK"); ok.DialogResult=DialogResult.OK;
            var cancel=ActionButton("Cancel"); cancel.DialogResult=DialogResult.Cancel;
            grid.Controls.Add(Buttons(ok,cancel),1,rows); dialog.AcceptButton=ok; dialog.CancelButton=cancel;
            dialog.Controls.Add(grid); return dialog;
        }

        private static ComboBox OptionList(TableLayoutPanel grid,int row,string title,object[] items,object selected)
        {
            var list=Drop(); list.Items.AddRange(items); list.SelectedItem=selected;
            if(list.SelectedIndex<0 && items.Length>0)list.SelectedIndex=0;
            grid.Controls.Add(Caption(title,10),0,row); grid.Controls.Add(list,1,row);return list;
        }

        private void EditVideoSettings(bool focusText)
        {
            TableLayoutPanel grid;
            using(var dialog=OptionsDialog("Video settings",7,out grid))
            {
                var rate=OptionList(grid,0,"Frame rate",Rates.Cast<object>().ToArray(),preferences.Fps);
                var levels=QualityLevels.Select(q=>(object)(q+"%")).ToArray();
                var quality=OptionList(grid,1,"H.264 quality",levels,levels[preferences.Quality]);
                var audio=OptionList(grid,2,"AAC bitrate (kbps)",AudioRates.Cast<object>().ToArray(),preferences.AudioKbps);
                var mic=OptionList(grid,3,"Microphone",microphone.Items.Cast<object>().ToArray(),microphone.SelectedItem);
                var cams=new object[]{"Off"}.Concat(camera.Items.OfType<CaptureDevice>()).ToArray();
                var cam=OptionList(grid,4,"Webcam overlay",cams,cams.OfType<CaptureDevice>().FirstOrDefault(c=>c.InputName==overlayDevice));
                var system=Check("Record system audio");system.Checked=speaker.Checked;grid.Controls.Add(system,1,5);
                var caption=new TextBox {Dock=DockStyle.Fill,Text=captionText.Text,MaxLength=captionText.MaxLength};
                grid.Controls.Add(Caption("Text overlay",10),0,6);grid.Controls.Add(caption,1,6);
                if(focusText) dialog.Shown+=(s,e)=>caption.Focus();
                if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                preferences.Fps=(int)rate.SelectedItem; preferences.Quality=quality.SelectedIndex; preferences.AudioKbps=(int)audio.SelectedItem;
                if(mic.SelectedItem!=null)microphone.SelectedItem=mic.SelectedItem;
                overlayDevice=(cam.SelectedItem as CaptureDevice)?.InputName;
                webcam.Checked=overlayDevice!=null; speaker.Checked=system.Checked; captionText.Text=caption.Text;
                RefreshSummary();UpdateControls();
            }
        }

        private bool EditLogo()
        {
            TableLayoutPanel grid;
            using(var dialog=OptionsDialog("Image overlay settings",2,out grid))
            {
                var path=PathBox();path.Text=preferences.LogoPath;
                var browse=SettingButton("Browse…",()=>
                {
                    using(var file=new OpenFileDialog {Filter="Images|*.png;*.jpg;*.jpeg;*.bmp",Title="Select a logo"})
                        if(file.ShowDialog(dialog)==DialogResult.OK)path.Text=file.FileName;
                });
                grid.Controls.Add(Caption("Logo image",10),0,0);grid.Controls.Add(Pair(path,browse,85),1,0);
                var size=Number(1,100,0);size.Value=Math.Max(1,Math.Min(100,preferences.LogoWidthPercent));
                grid.Controls.Add(Caption("Width (% of image)",10),0,1);grid.Controls.Add(size,1,1);
                if(dialog.ShowDialog(this)!=DialogResult.OK)return false;
                try { using(var check=Image.FromFile(path.Text)) { } }
                catch(Exception ex){Report(ex);return false;}
                preferences.LogoPath=path.Text;preferences.LogoWidthPercent=(int)size.Value;return true;
            }
        }
    }
}
