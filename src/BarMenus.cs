using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace GhostD
{
    internal sealed partial class Studio
    {
        private ContextMenu NewSurfaceMenu(Button anchor, bool dock)
        {
            if (MenuOpen) surfaceMenu.IsOpen = false;
            menuOnDock = dock;
            var menu = new ContextMenu
            {
                Template = (ControlTemplate)Window.FindResource("SurfaceMenuTemplate"),
                Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, BorderThickness = new Thickness(0),
                Foreground = Brushes.White, Padding = new Thickness(0), HasDropShadow = false,
                MinWidth = 244, MaxWidth = 356, MaxHeight = Math.Max(168, Area.Height - 65), PlacementTarget = anchor,
                Placement = !dock ? PlacementMode.Bottom : barOptions.Edge == 0 ? PlacementMode.Top :
                    barOptions.Edge == 1 ? PlacementMode.Right : PlacementMode.Left,
                VerticalOffset = dock ? -2 : 2, StaysOpen = false
            };
            surfaceMenu = menu;
            menu.Closed += delegate
            {
                if (surfaceMenu == menu) surfaceMenu = null;
            };
            return menu;
        }

        private MenuItem MenuRow(ContextMenu menu, string title, Action action = null)
        {
            var label = new TextBlock { Text = title, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 288 };
            var item = new MenuItem { Header = label, Style = StyleOf("SurfaceMenuRow"), IsEnabled = action != null };
            AutomationProperties.SetName(item, title);
            if (action == null) { label.FontSize = 11.5; label.FontWeight = FontWeights.SemiBold; }
            else item.Click += delegate { action(); };
            menu.Items.Add(item);
            return item;
        }

        private static void Run(string file, string arguments, bool shell)
        {
            var start = new ProcessStartInfo(file, arguments) { UseShellExecute = shell };
            if (!shell) start.WorkingDirectory = Path.GetDirectoryName(file);
            using (Process.Start(start)) { }
        }

        private void Launch(string file, string args = "", bool shell = false)
        {
            try { Run(file, args, shell); }
            catch (Win32Exception) { BarNotice("Windows could not open that item."); }
            catch (InvalidOperationException) { BarNotice("That app is unavailable."); }
        }

        private void LaunchPin(DockPin pin)
        {
            try
            {
                if (!pin.Available()) { BarNotice("This pin is unavailable. Check the file or unpin it."); return; }
                Launch(pin.Target, "", pin.Folder);
            }
            catch (IOException) { BarNotice("The pinned location is unavailable."); }
            catch (UnauthorizedAccessException) { BarNotice("Access to the pinned location was denied."); }
        }

        private void SettingsPage(string page) { Launch("ms-settings:" + page, "", true); }
        private void FilesPage(string folder) { Launch(ExplorerPath, "shell:" + folder); }
        private void TaskManager() { Launch(Path.Combine(Environment.SystemDirectory, "Taskmgr.exe")); }
        private void BarSettings() { Open(); ShowBarDock(); }

        private void ActivateApp(OpenApp app)
        {
            if (!app.Focus()) BarNotice("Windows couldn't switch to that window. Use the taskbar to bring it forward.");
        }

        private void AddAppPin(ContextMenu menu, OpenApp app)
        {
            if (SameApp(app.Exe, ExplorerPath)) return;
            var pin = barOptions.Pins.Find(p => SameApp(p.Target, app.Exe));
            if (pin == null) MenuRow(menu, "Pin to dock", () => AddPins(new[] { app.Exe }));
            else MenuRow(menu, "Unpin from dock", () => MovePin(pin, 0));
        }

        private void DockAction(DockEntry entry, Button button, bool right)
        {
            if (right)
            {
                var menu = NewSurfaceMenu(button, true);
                MenuRow(menu, entry.Title);
                MenuRow(menu, entry.App == null ? "Open" : "Switch to app", () => DockAction(entry, button, false));
                if (entry.Pin != null)
                {
                    DockPin pin = entry.Pin;
                    if (entry.App != null) MenuRow(menu, "Launch again", () => LaunchPin(pin));
                    int index = barOptions.Pins.IndexOf(pin);
                    if (index > 0) MenuRow(menu, "Move earlier", () => MovePin(pin, -1));
                    if (index < barOptions.Pins.Count - 1) MenuRow(menu, "Move later", () => MovePin(pin, 1));
                    MenuRow(menu, "Unpin from dock", () => MovePin(pin, 0));
                }
                else if (entry.Key == "running") AddAppPin(menu, entry.App);
                if (entry.App != null) MenuRow(menu, "Minimize", () => ArrangeApp(entry.App, "min"));
                if (entry.Key == "files") MenuRow(menu, "New Explorer window", () => Launch(ExplorerPath));
                if (entry.Key == "apps") MenuRow(menu, "Switch windows", () => ShowSwitcher(button, true));
                if (entry.Key == "downloads") MenuRow(menu, "Open Downloads", () => FilesPage("Downloads"));
                MenuRow(menu, "Bar & Dock settings", BarSettings);
                menu.IsOpen = true;
                return;
            }
            if (entry.Key == "running") { ActivateApp(entry.App); return; }
            if (entry.Key == "downloads") { ShowDownloads(button); return; }
            if (entry.Key == "files" || (entry.Pin != null && !entry.Pin.Folder))
            {
                string file = entry.Key == "files" ? ExplorerPath : entry.Pin.Target;
                var open = OpenApp.List().FirstOrDefault(a => SameApp(a.Exe, file));
                if (open != null) { ActivateApp(open); return; }
            }
            DockFace.Bounce(button, barOptions.Edge);
            switch (entry.Key)
            {
                case "studio": Open(); break;
                case "files": Launch(ExplorerPath); break;
                case "apps": FilesPage("AppsFolder"); break;
                case "bin": FilesPage("RecycleBinFolder"); break;
                case "pin": LaunchPin(entry.Pin); break;
            }
        }

        private void ShowSwitcher(Button anchor, bool dock)
        {
            var menu = NewSurfaceMenu(anchor, dock);
            MenuRow(menu, "Task View & desktops", () => Launch(ExplorerPath, "shell:::{3080F90E-D7AD-11D9-BD98-0000947B0257}"));
            MenuRow(menu, "Open windows");
            MenuRow(menu, "ghost|D", Open);
            foreach (var group in OpenApp.List().GroupBy(app => app.Name))
            {
                int index = 0;
                foreach (var item in group)
                {
                    var app = item;
                    string name = app.Name + (group.Count() > 1 ? "  ·  " + (++index) : "");
                    MenuRow(menu, name, () => ActivateApp(app));
                }
            }
            MenuRow(menu, "Task Manager", TaskManager);
            menu.IsOpen = true;
        }

        private async void ShowDownloads(Button anchor)
        {
            var menu = NewSurfaceMenu(anchor, true);
            MenuRow(menu, "Open Downloads", () => FilesPage("Downloads"));
            var caption = MenuRow(menu, "Looking for recent files…");
            menu.IsOpen = true;
            try
            {
                var files = await Task.Run(() =>
                {
                    Guid id = new Guid("374DE290-123F-4565-9164-39C4925E467B");
                    string folder;
                    if (SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out folder) != 0 || !DockPin.Local(folder))
                        return new FileInfo[0];
                    return new DirectoryInfo(folder).EnumerateFiles().Where(f =>
                        (f.Attributes & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint)) == 0 &&
                        SkinSource.Safe(f.Name)).OrderByDescending(f => f.LastWriteTimeUtc).Take(8).ToArray();
                });
                if (Exiting || !menu.IsOpen) return;
                ((TextBlock)caption.Header).Text = files.Length == 0 ? "No local downloads" : "Recent · show in File Explorer";
                foreach (var item in files)
                {
                    var file = item;
                    MenuRow(menu, file.Name, () => Launch(ExplorerPath, "/select,\"" + file.FullName + "\""));
                }
            }
            catch (Exception) { ((TextBlock)caption.Header).Text = "Recent files unavailable"; }
        }

        private void ArrangeApp(OpenApp app, string action)
        {
            if (!app.Arrange(action)) BarNotice("Windows couldn't change that window.");
        }

        private void WindowMenu(ContextMenu menu, bool layouts)
        {
            var app = frontApp;
            if (app == null)
            {
                MenuRow(menu, "Select an app window first");
                MenuRow(menu, "Open apps", () => FilesPage("AppsFolder"));
            }
            else
            {
                MenuRow(menu, app.Name);
                if (!layouts) AddAppPin(menu, app);
                if (layouts)
                {
                    string[] names = { "Left half", "Right half", "Top left", "Top right", "Bottom left", "Bottom right", "Centre" };
                    string[] actions = { "left", "right", "upper-left", "upper-right", "lower-left", "lower-right", "center" };
                    for (int i = 0; i < names.Length; i++)
                    {
                        string choice = actions[i];
                        MenuRow(menu, names[i], () => ArrangeApp(app, choice));
                    }
                }
                MenuRow(menu, "Maximize", () => ArrangeApp(app, "max"));
                MenuRow(menu, "Restore", () => ArrangeApp(app, "restore"));
                MenuRow(menu, "Minimize", () => ArrangeApp(app, "min"));
            }
            MenuRow(menu, "Task Manager", TaskManager);
        }

        private void AddMusic(ContextMenu menu)
        {
            if (!barOptions.Track) return;
            MenuRow(menu, Data.SongLine);
            if (!Data.Track.HasSession) return;
            MenuRow(menu, "Previous track", () => Data.Act("previous")).IsEnabled = Data.CanPrevious;
            MenuRow(menu, Data.Playback, () => Data.Act("toggle")).IsEnabled = Data.CanPlay;
            MenuRow(menu, "Next track", () => Data.Act("next")).IsEnabled = Data.CanNext;
        }

        private void AddVolume(ContextMenu menu)
        {
            AudioLevel.IVolume volume = null;
            try
            {
                volume = AudioLevel.OpenVolume();
                float value;
                bool muted;
                volume.GetScalar(out value);
                volume.GetMute(out muted);
                var title = (TextBlock)MenuRow(menu, "Volume  " + Math.Round(value * 100) + "%").Header;
                var slider = new Slider { Minimum = 0, Maximum = 100, Width = 212, Value = Math.Round(value * 100), Style = StyleOf("BarSlider") };
                AutomationProperties.SetName(slider, "System volume");
                slider.ValueChanged += delegate
                {
                    if (volume == null) return;
                    try
                    {
                        volume.SetScalar((float)(slider.Value / 100), IntPtr.Zero);
                        title.Text = "Volume  " + Math.Round(slider.Value) + "%";
                    }
                    catch (COMException) { menu.IsOpen = false; }
                };
                menu.Items.Add(new MenuItem { Style = StyleOf("SurfaceMenuRow"), Header = slider, StaysOpenOnClick = true });
                MenuRow(menu, muted ? "Unmute" : "Mute", delegate
                {
                    // MenuItem.Click can run after Closed; use the current output device.
                    AudioLevel.IVolume device = null;
                    try { device = AudioLevel.OpenVolume(); device.SetMute(!muted, IntPtr.Zero); }
                    catch (COMException) { BarNotice("No audio output available."); }
                    finally { if (device != null) Marshal.ReleaseComObject(device); }
                });
                menu.Closed += delegate
                {
                    if (volume != null) Marshal.ReleaseComObject(volume);
                    volume = null;
                };
            }
            catch (COMException)
            {
                if (volume != null) Marshal.ReleaseComObject(volume);
                MenuRow(menu, "No audio output available");
            }
            MenuRow(menu, "Sound settings", () => SettingsPage("sound"));
            MenuRow(menu, "Volume mixer", () => SettingsPage("apps-volume"));
        }

        private void StatusAction(string key, Button button)
        {
            if (key == "Network") { SettingsPage("network-status"); return; }
            if (key == "Power") { SettingsPage("powersleep"); return; }
            if (key == "Switcher") { ShowSwitcher(button, false); return; }
            var menu = NewSurfaceMenu(button, false);
            switch (key)
            {
                case "Studio":
                    MenuRow(menu, "Open ghost|D", Open);
                    MenuRow(menu, "Bar & Dock settings", BarSettings);
                    MenuRow(menu, "Widgets", delegate { Open(); ShowLayouts(false); });
                    MenuRow(menu, "Wallpapers", delegate { Open(); ShowWallpaper(); });
                    MenuRow(menu, Hidden ? "Show widgets" : "Hide widgets", HideWidgets);
                    MenuRow(menu, "Windows settings", () => SettingsPage(""));
                    MenuRow(menu, "About this PC", () => SettingsPage("about"));
                    break;
                case "Go":
                    MenuRow(menu, "File Explorer", () => Launch(ExplorerPath));
                    MenuRow(menu, "Apps", () => FilesPage("AppsFolder"));
                    MenuRow(menu, "Desktop", () => FilesPage("Desktop"));
                    MenuRow(menu, "Documents", () => FilesPage("Personal"));
                    MenuRow(menu, "Downloads", () => FilesPage("Downloads"));
                    MenuRow(menu, "Recycle Bin", () => FilesPage("RecycleBinFolder"));
                    MenuRow(menu, "Calculator", () => Launch(Path.Combine(Environment.SystemDirectory, "calc.exe")));
                    MenuRow(menu, "Task Manager", TaskManager);
                    break;
                case "Front": case "Window":
                    var current = new WallpaperForeground(null);
                    if (current.OtherApp) frontApp = OpenApp.FromWindow(current.Window);
                    else if (current.Desktop || Window.IsActive) frontApp = null;
                    WindowMenu(menu, key == "Window");
                    break;
                case "Music": AddMusic(menu); break;
                case "Sound": AddVolume(menu); break;
                case "Controls":
                    MenuRow(menu, "Control centre");
                    MenuRow(menu, "Network & internet", () => SettingsPage("network-status"));
                    MenuRow(menu, "Bluetooth & devices", () => SettingsPage("bluetooth"));
                    MenuRow(menu, "Display", () => SettingsPage("display"));
                    MenuRow(menu, "Power & battery", () => SettingsPage("powersleep"));
                    AddVolume(menu);
                    AddMusic(menu);
                    break;
                case "Focus": case "Clock":
                    MenuRow(menu, DateTime.Now.ToString("D"));
                    MenuRow(menu, Data.FocusAction + " focus  ·  " + Data.Remaining, () => Data.Act("timer"));
                    MenuRow(menu, "Reset focus", () => Data.Act("reset-timer"));
                    MenuRow(menu, "Date & time settings", () => SettingsPage("dateandtime"));
                    break;
            }
            menu.IsOpen = true;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int SHGetKnownFolderPath(ref Guid id, int flags, IntPtr token, [MarshalAs(UnmanagedType.LPWStr)] out string path);
    }
}
