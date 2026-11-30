using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Bandicam
{
    public partial class Form1
    {
        private const int MouseMode = 6;
        private static readonly Size[] RectanglePresets = {
            new Size(320,240), new Size(640,360), new Size(640,480), new Size(848,480),
            new Size(1024,768), new Size(1280,720), new Size(1920,1080)
        };
        private static readonly Size[] MousePresets = {
            new Size(320,240), new Size(480,268), new Size(480,360), new Size(640,360),
            new Size(640,480), new Size(848,480), new Size(1024,768), new Size(1280,720), new Size(1920,1080)
        };
        private Size mouseViewport = new Size(1280,720);
        private bool mouseFullscreen;
        private Rectangle? windowCrop;
        private FullscreenControlBar fullscreenBar;
        private ScreenModeMenu activeScreenMenu;
        private readonly Button mouseSizeButton = ActionButton("1280 × 720");
        private Size MouseSize { get { return mouseFullscreen ? Screen.FromPoint(Cursor.Position).Bounds.Size : mouseViewport; } }

        private static bool FitsDesktop(Size size)
        {
            var bounds = SystemInformation.VirtualScreen;
            return size.Width >= 2 && size.Height >= 2 && size.Width <= bounds.Width && size.Height <= bounds.Height;
        }

        private void ShowScreenMenu(int branch = -1)
        {
            if (operation != null || recorder != null) return;
            activeScreenMenu?.Close();
            var menu = new ScreenModeMenu(DeviceDpi, true) { Font = Font };
            activeScreenMenu=menu;
            menu.AddEntry("Select a recording area", () => QueueMenuAction(() => PickAreaAsync(selectMode:true)), IconKind.FindArea);
            var rectangle = AddBranch(menu, "Rectangle on a screen", IconKind.Area, BuildRectangleMenu);
            var displays = AddBranch(menu, "Fullscreen", IconKind.Screen, BuildDisplayMenu);
            var specific = AddBranch(menu, "Specific window", IconKind.Window, BuildWindowMenu);
            var mouse = AddBranch(menu, "Around mouse", IconKind.AroundMouse, BuildMouseMenu);
            menu.AddEntry("Audio only", () => SelectMode(5), IconKind.Audio);
            menu.Closed += (s,e) =>
            {
                if (activeScreenMenu==menu) activeScreenMenu=null;
                if (IsHandleCreated) BeginInvoke(new Action(menu.Dispose)); else menu.Dispose();
            };
            menu.Show(displayTool, new Point(0,displayTool.Height));
            var selected = branch == 1 ? rectangle : branch == 0 ? displays : branch == 3 ? specific : branch == MouseMode ? mouse : null;
            if (selected != null) { selected.Select(); selected.ShowDropDown(); }
            else rectangle.Select();
        }

        private ScreenMenuItem AddBranch(ScreenModeMenu parent, string name, IconKind icon, Action<ScreenModeMenu> populate)
        {
            var entry = parent.AddEntry(name, icon:icon);
            var child = new ScreenModeMenu(DeviceDpi, false) { Font = Font };
            entry.DropDown = child;
            populate(child);
            return entry;
        }

        private void QueueMenuAction(Func<Task> action)
        {
            BeginInvoke(new Action(async () =>
            {
                if (closing || recorder != null || operation != null) return;
                try { await action(); } catch(Exception ex) { Report(ex); }
            }));
        }

        private static string PresetLabel(Size size)
        {
            return string.Format("{0}x{1} ({2})",size.Width,size.Height,size.Width*3==size.Height*4 ? "4:3" : "16:9");
        }

        private void BuildRectangleMenu(ScreenModeMenu menu)
        {
            menu.AddEntry("Select a recording area", () => QueueMenuAction(() => PickAreaAsync(selectMode:true)));
            foreach(var size in RectanglePresets)
                menu.AddEntry(PresetLabel(size), () => QueueMenuAction(() => PickAreaAsync(size,true)),
                    tick:mode.SelectedIndex==1 && region?.Size==size, available:FitsDesktop(size));
            menu.AddEntry("Custom size", () => QueueMenuAction(async () =>
            {
                var size = AskSize(region?.Size ?? new Size(640,360));
                if (size.HasValue) await PickAreaAsync(size.Value,true);
            }));
            menu.AddEntry("Recently used size/area", heading:true);
            var recent = ReadAreas().ToArray();
            if (recent.Length == 0) menu.AddEntry("No recent areas", available:false);
            foreach(var box in recent)
                menu.AddEntry(string.Format("{0}x{1} - ({2}, {3})",box.Width,box.Height,box.X,box.Y),
                    () => { UseArea(box); SelectMode(1); }, available:SystemInformation.VirtualScreen.Contains(box));
        }

        private IEnumerable<Rectangle> ReadAreas()
        {
            foreach(string record in preferences.RecentAreas.Split(';'))
            {
                var parts = record.Split(',');
                var values = new int[4];
                if (parts.Length != 4 || !Enumerable.Range(0,4).All(i => int.TryParse(parts[i],NumberStyles.Integer,
                        CultureInfo.InvariantCulture,out values[i]))) continue;
                if (values[2]>=2 && values[3]>=2) yield return new Rectangle(values[0],values[1],values[2],values[3]);
            }
        }

        private void UseArea(Rectangle box)
        {
            region = box;
            areaInfo.Text = string.Format("{0} × {1} px",box.Width,box.Height);
            preferences.RecentAreas = string.Join(";", new[]{box}.Concat(ReadAreas()).Distinct().Take(3)
                .Select(r=>string.Format(CultureInfo.InvariantCulture,"{0},{1},{2},{3}",r.X,r.Y,r.Width,r.Height)));
            SavePreferences();
            UpdateControls();
        }

        private void BuildDisplayMenu(ScreenModeMenu menu)
        {
            var previous = monitor.SelectedItem as MonitorSource;
            var monitors = CaptureSources.GetMonitors();
            var all = new MonitorSource(SystemInformation.VirtualScreen);
            foreach(var item in new[]{all}.Concat(monitors))
            {
                string title = item.AllDisplays ? "All display" : "Display " + new string(item.DeviceName.Where(char.IsDigit).ToArray());
                menu.AddEntry(title, () =>
                {
                    monitor.Items.Clear();
                    monitor.Items.AddRange(monitors);
                    monitor.Items.Add(all);
                    monitor.SelectedItem=item;
                    SelectMode(0);
                },tick:item.DeviceName==previous?.DeviceName);
            }
            menu.AddEntry("Always show control bar",()=>SetBar(true),tick:preferences.FullscreenBar);
            menu.AddEntry("Always hide control bar",()=>SetBar(false),tick:!preferences.FullscreenBar);
        }

        private void SetBar(bool visible)
        {
            preferences.FullscreenBar=visible;
            SavePreferences();
            SelectMode(0);
        }

        private void SyncFullscreenBar()
        {
            bool show = mode.SelectedIndex==0 && preferences.FullscreenBar && !closing &&
                operation!="Mengambil gambar…" && operation!="Memilih area…" && operation!="Memilih jendela…";
            if (!show) { fullscreenBar?.Hide(); return; }
            var selected = monitor.SelectedItem as MonitorSource;
            if (selected==null) return;
            if (fullscreenBar==null)
            {
                fullscreenBar = new FullscreenControlBar(() => ToggleRecordingAsync(), () => PauseAsync(), () => ScreenshotAsync());
            }
            var screen = selected.AllDisplays ? Screen.PrimaryScreen : Screen.FromRectangle(selected.Bounds);
            fullscreenBar.Place(screen.WorkingArea);
            fullscreenBar.UpdateTransport(record,pause,elapsed.Text);
            if (!fullscreenBar.Visible) fullscreenBar.Show();
        }

        private void BuildWindowMenu(ScreenModeMenu menu)
        {
            menu.AddEntry("Select a recording area on specific window",()=>QueueMenuAction(PickWindowAsync),width:465);
            var targets=CaptureSources.GetWindows(Handle);
            if (targets.Length==0) menu.AddEntry("No available windows",available:false,width:465);
            foreach(var item in targets)
            {
                var entry=menu.AddEntry(item.Title,()=>ChooseWindow(item,null), IconKind.Window,width:465);
                var icon=CaptureSources.WindowIcon(item);
                entry.Image=icon;
                if(icon!=null) entry.Disposed+=(s,e)=>icon.Dispose();
            }
        }

        private async Task PickWindowAsync()
        {
            BeginOperation("Memilih jendela…");
            WindowSource target=null;
            Rectangle? crop=null;
            try
            {
                Hide();
                await Task.Delay(200);
                target=RegionPicker.PickWindow(Handle,out crop);
            }
            finally { Show(); Activate(); EndOperation(); }
            if(target!=null) ChooseWindow(target,crop);
        }

        private void ChooseWindow(WindowSource selected, Rectangle? crop)
        {
            SelectMode(3);
            RefreshWindows();
            var current=window.Items.OfType<WindowSource>().FirstOrDefault(w=>w.Handle==selected.Handle && w.ProcessId==selected.ProcessId);
            window.SelectedItem=current;
            if(current==null) { info.Text="Jendela sudah ditutup. Pilih jendela lain."; return; }
            windowCrop=crop;
            UpdateControls();
        }

        private void BuildMouseMenu(ScreenModeMenu menu)
        {
            foreach(var size in MousePresets)
                menu.AddEntry(PresetLabel(size),()=>UseMouse(size,false),tick:!mouseFullscreen && mouseViewport==size,available:FitsDesktop(size));
            menu.AddEntry("Fullscreen",()=>UseMouse(Screen.FromPoint(Cursor.Position).Bounds.Size,true),tick:mouseFullscreen);
            menu.AddEntry("Custom size",()=>QueueMenuAction(()=>
            {
                var size=AskSize(MouseSize);
                if(size.HasValue) UseMouse(size.Value,false);
                return Task.CompletedTask;
            }));
        }

        private void UseMouse(Size size,bool full)
        {
            mouseFullscreen=full;
            mouseViewport=size;
            mouseSizeButton.Text=full ? "Fullscreen" : string.Format("{0} × {1}",size.Width,size.Height);
            SelectMode(MouseMode);
        }

        private Size? AskSize(Size current)
        {
            var desktop=SystemInformation.VirtualScreen.Size;
            using(var dialog=new Form {Text="Custom size",BackColor=Canvas,ForeColor=Color.White,Font=Font,
                AutoScaleMode=AutoScaleMode.Dpi,ClientSize=new Size(300,140),FormBorderStyle=FormBorderStyle.FixedDialog,
                MaximizeBox=false,MinimizeBox=false,StartPosition=FormStartPosition.CenterParent})
            {
                var grid=Grid(2,3);grid.Padding=new Padding(14);Columns(grid,130,0);Rows(grid,32,36,0);
                var width=new NumericUpDown {Minimum=2,Maximum=desktop.Width,Value=Math.Max(2,Math.Min(current.Width,desktop.Width)),Dock=DockStyle.Fill};
                var height=new NumericUpDown {Minimum=2,Maximum=desktop.Height,Value=Math.Max(2,Math.Min(current.Height,desktop.Height)),Dock=DockStyle.Fill};
                grid.Controls.Add(Caption("Width (px)",10),0,0);grid.Controls.Add(Caption("Height (px)",10),1,0);
                grid.Controls.Add(width,0,1);grid.Controls.Add(height,1,1);
                var ok=ActionButton("OK");ok.DialogResult=DialogResult.OK;
                var cancel=ActionButton("Cancel");cancel.DialogResult=DialogResult.Cancel;
                grid.Controls.Add(cancel,0,2);grid.Controls.Add(ok,1,2);
                dialog.Controls.Add(grid);dialog.AcceptButton=ok;dialog.CancelButton=cancel;
                return dialog.ShowDialog(this)==DialogResult.OK ? new Size((int)width.Value,(int)height.Value) : (Size?)null;
            }
        }
    }
}
