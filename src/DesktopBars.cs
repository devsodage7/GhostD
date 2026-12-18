using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Box = System.Drawing.Rectangle;

namespace GhostD
{
    internal sealed partial class Studio
    {
        private static readonly string ExplorerPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        private readonly DispatcherTimer edgeClock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(110) };
        private Window statusWindow, dockWindow;
        private TopStrip strip;
        private StatusFace statusFace, sampleBar;
        private DockFace dockFace, sampleDock;
        private Rect barBox, dockBox, available;
        private DateTime showBarUntil, showDockUntil, nextAppScan;
        private bool covered, menuOnDock, scanningApps, dockAppsDirty;
        private OpenApp frontApp;
        private IntPtr frontHandle;
        private readonly List<OpenApp> dockApps = new List<OpenApp>();
        private ContextMenu surfaceMenu;
        private bool MenuOpen { get { return surfaceMenu != null && surfaceMenu.IsOpen; } }

        private static bool SameApp(string a, string b) { return String.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

        private Brush SurfaceBrush()
        {
            if (SystemParameters.HighContrast) return SystemColors.WindowBrush;
            var color = ((SolidColorBrush)BrushOf(barOptions.Look == 1 ? "#F2F3F4" :
                barOptions.Look == 2 ? Desk.Colors[Current.Ink] : "#191B20")).Color;
            color.A = (byte)Math.Round(barOptions.Opacity * 2.55);
            return Freeze(color);
        }

        private Brush SurfaceInk { get { return SystemParameters.HighContrast ? SystemColors.WindowTextBrush :
            barOptions.Look == 0 ? Brushes.White : BrushOf("#17191C"); } }

        private List<DockEntry> DockEntries(bool sample)
        {
            var entries = new List<DockEntry>
            {
                new DockEntry { Key = "studio", Title = "ghost|D" },
                new DockEntry { Key = "files", Title = "File Explorer" },
                new DockEntry { Key = "apps", Title = "Apps" }
            };
            foreach (var pin in barOptions.Pins)
                entries.Add(new DockEntry { Key = "pin", Pin = pin, Title = pin.Name });
            if (!sample)
            {
                foreach (var app in dockApps)
                {
                    var pinned = entries.Find(x => x.Key == "files" ? SameApp(app.Exe, ExplorerPath) :
                        x.Pin != null && !x.Pin.Folder && SameApp(x.Pin.Target, app.Exe));
                    if (pinned != null)
                    {
                        pinned.App = app;
                        pinned.Active = app.Handle == frontHandle;
                    }
                    else if (barOptions.Running && entries.Count(e => e.Key == "running") < 6)
                        entries.Add(new DockEntry { Key = "running", Title = app.Name, App = app, Active = app.Handle == frontHandle });
                }
            }
            if (barOptions.Downloads) entries.Add(new DockEntry { Key = "downloads", Title = "Downloads" });
            if (barOptions.Bin) entries.Add(new DockEntry { Key = "bin", Title = "Recycle Bin" });
            return entries;
        }

        private DockFace NewDock(bool sample, double length)
        {
            return new DockFace(barOptions, DockEntries(sample), length, SurfaceBrush(), SurfaceInk,
                barOptions.Look == 0 ? BrushOf(Desk.Colors[Current.Ink]) : Brushes.Black,
                StyleOf("SurfaceKey"), sample ? null : (Action<DockEntry, Button, bool>)DockAction);
        }

        private void PaintBarPreview()
        {
            if (barOptions == null || Get<Grid>("BarDockPage").Visibility != Visibility.Visible) return;
            BarLabels();
            var scene = Get<Grid>("BarScene");
            if (sampleDock != null) sampleDock.Stop();
            scene.Children.Clear();
            sampleBar = new StatusFace(barOptions, scene.Width, SurfaceBrush(), SurfaceInk, StyleOf("SurfaceKey"), null)
                { VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
            sampleBar.Tick(Data, "ghost|D");
            scene.Children.Add(sampleBar);
            bool bottom = barOptions.Edge == 0;
            sampleDock = NewDock(true, bottom ? scene.Width : scene.Height - sampleBar.Height);
            sampleDock.HorizontalAlignment = bottom ? HorizontalAlignment.Center :
                barOptions.Edge == 1 ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            sampleDock.VerticalAlignment = bottom ? VerticalAlignment.Bottom : VerticalAlignment.Center;
            double gap = barOptions.Gap;
            sampleDock.Margin = bottom ? new Thickness(0, 0, 0, gap) : new Thickness(gap, sampleBar.Height, gap, 0);
            scene.Children.Add(sampleDock);
        }

        private Window BarWindow(string title)
        {
            var window = new Window
            {
                Title = "ghost|D · " + title, Width = 1, Height = 1,
                WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false,
                Topmost = true, AllowsTransparency = true, Background = Brushes.Transparent,
                ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.Manual,
                FontFamily = Window.FontFamily, UseLayoutRounding = true
            };
            window.SourceInitialized += delegate
            {
                var source = HwndSource.FromHwnd(new WindowInteropHelper(window).Handle);
                source.AddHook(DoNotActivate);
            };
            window.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e)
            {
                if (!Exiting && ((window == statusWindow && BarOn) || (window == dockWindow && DockOn))) e.Cancel = true;
            };
            return window;
        }

        private static IntPtr DoNotActivate(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg != 0x0021) return IntPtr.Zero; // WM_MOUSEACTIVATE
            handled = true;
            return new IntPtr(3);
        }

        private Rect Logical(Box box)
        {
            return new Rect(box.X / Dpi, box.Y / Dpi, box.Width / Dpi, box.Height / Dpi);
        }

        private Rect WidgetArea(Rect work)
        {
            if (!BarOn || barBox.IsEmpty || barBox.Height <= 0 || barBox.Bottom >= work.Bottom) return work;
            double top = Math.Max(work.Top, barBox.Bottom);
            return new Rect(work.Left, top, work.Width, work.Bottom - top);
        }

        private static void PlaceSurface(Window window, Rect box)
        {
            window.Width = box.Width;
            window.Height = box.Height;
            window.Left = box.Left;
            window.Top = box.Top;
        }

        private void RefreshDesktopBars(bool rebuild)
        {
            if (barOptions == null || Exiting) return;
            if (rebuild)
            {
                if (MenuOpen) surfaceMenu.IsOpen = false;
                nextAppScan = DateTime.MinValue;
                PaintBarPreview();
                if (BarOn && statusWindow == null)
                {
                    statusWindow = BarWindow("Status bar");
                    strip = new TopStrip(statusWindow);
                }
                if (!BarOn && statusWindow != null)
                {
                    strip.Dispose(); strip = null;
                    statusWindow.Close(); statusWindow = null; statusFace = null;
                    barBox = Rect.Empty;
                }
                if (DockOn && dockWindow == null)
                {
                    dockWindow = BarWindow("Dock");
                    WirePinDrop(dockWindow);
                    nextAppScan = DateTime.MinValue;
                }
                if (!DockOn && dockWindow != null)
                {
                    if (dockFace != null) dockFace.Stop();
                    dockWindow.Close(); dockWindow = null; dockFace = null;
                    dockApps.Clear();
                    dockAppsDirty = false;
                }
                edgeClock.IsEnabled = !TestingBars && ((BarOn && barOptions.BarAuto) || (DockOn && barOptions.DockAuto));
                showBarUntil = showDockUntil = DateTime.UtcNow.AddSeconds(1.6);
            }
            if (!BarOn && !DockOn)
            {
                frontApp = null;
                frontHandle = IntPtr.Zero;
                return;
            }
            var display = Forms.Screen.PrimaryScreen;
            var foreground = new WallpaperForeground(null);
            covered = wallpaperSaver != null || (wallpaper != null && wallpaper.Locked) ||
                (foreground.Fullscreen && foreground.DisplayBounds == display.Bounds);
            if (covered && MenuOpen) surfaceMenu.IsOpen = false;
            bool different = false;
            if (!MenuOpen && foreground.Window != frontHandle)
            {
                frontHandle = foreground.Window;
                frontApp = foreground.OtherApp ? OpenApp.FromWindow(frontHandle) : null;
                different = true;
            }
            if (BarOn)
            {
                var position = Logical(strip.Position(display.Bounds, (int)Math.Ceiling(barOptions.Height * Dpi),
                    barOptions.StatusBar && !barOptions.BarAuto));
                if (position != barBox || rebuild)
                {
                    barBox = position;
                    PlaceSurface(statusWindow, barBox);
                    statusFace = new StatusFace(barOptions, barBox.Width, SurfaceBrush(), SurfaceInk, StyleOf("SurfaceKey"), StatusAction);
                    statusWindow.Content = statusFace;
                }
                if (!covered)
                    statusFace.Tick(Data, frontApp != null ? frontApp.Name : Window.IsActive ? "ghost|D" : "Desktop");
            }
            Rect work = WidgetArea(Logical(display.WorkingArea));
            bool resize = work != available;
            available = work;
            if (DockOn)
            {
                if (different && !MenuOpen && dockFace != null)
                    dockFace.UpdateActive(frontHandle);
                bool scan = !covered && !MenuOpen && !scanningApps && (rebuild || !dockWindow.IsMouseOver) &&
                    (rebuild || dockWindow.IsVisible) && (rebuild || different || DateTime.UtcNow >= nextAppScan);
                if (scan) RequestAppScan();
                bool applyApps = dockAppsDirty && !covered && !MenuOpen && !dockWindow.IsMouseOver;
                if (rebuild || resize || applyApps)
                {
                    dockAppsDirty = false;
                    if (dockFace != null) dockFace.Stop();
                    bool bottom = barOptions.Edge == 0;
                    dockFace = NewDock(false, bottom ? work.Width : work.Height);
                    dockWindow.Content = dockFace;
                    double x = bottom ? work.Left + (work.Width - dockFace.Width) / 2 :
                        barOptions.Edge == 1 ? work.Left + barOptions.Gap : work.Right - dockFace.Width - barOptions.Gap;
                    double y = bottom ? work.Bottom - barOptions.Gap - dockFace.Height : work.Top + (work.Height - dockFace.Height) / 2;
                    dockBox = new Rect(Math.Round(x), Math.Round(y), dockFace.Width, dockFace.Height);
                    PlaceSurface(dockWindow, dockBox);
                }
            }
            RevealBars();
            if (rebuild) BarLabels();
        }

        private async void RequestAppScan()
        {
            if (scanningApps || barOptions == null) return;
            if (!barOptions.Dots && !barOptions.Running)
            {
                dockApps.Clear();
                return;
            }
            scanningApps = true;
            nextAppScan = DateTime.UtcNow.AddSeconds(2);
            try
            {
                var apps = await Task.Run(() => OpenApp.List().GroupBy(a => a.Exe, StringComparer.OrdinalIgnoreCase)
                    .Select(g => g.First()).OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList());
                if (Exiting || barOptions == null || (!barOptions.Dots && !barOptions.Running)) return;
                bool same = dockApps.Select(a => a.Handle).SequenceEqual(apps.Select(a => a.Handle)) &&
                    dockApps.Select(a => a.Exe).SequenceEqual(apps.Select(a => a.Exe), StringComparer.OrdinalIgnoreCase);
                if (same) return;
                dockApps.Clear();
                dockApps.AddRange(apps);
                dockAppsDirty = true;
                if (DockOn && !covered && !MenuOpen && dockWindow != null && !dockWindow.IsMouseOver)
                    RefreshDesktopBars(false);
            }
            catch (Exception) { }
            finally
            {
                scanningApps = false;
            }
        }

        private static void Reveal(Window window, bool show)
        {
            if (window == null || show == window.IsVisible) return;
            if (show) window.Show();
            else window.Hide();
        }

        private void RevealBars()
        {
            if (Exiting) return;
            var p = Forms.Cursor.Position;
            RevealAt(new Point(p.X / Dpi, p.Y / Dpi), DateTime.UtcNow);
        }

        private void RevealAt(Point point, DateTime now)
        {
            if (edgeClock.IsEnabled && !covered)
            {
                if (BarOn && ((MenuOpen && !menuOnDock) || (barBox.Contains(point) && (statusWindow.IsVisible || point.Y < barBox.Top + 3))))
                    showBarUntil = now.AddMilliseconds(650);
                if (DockOn)
                {
                    var hit = dockBox;
                    hit.Inflate(barOptions.Gap + 5, barOptions.Gap + 5);
                    bool onEdge = barOptions.Edge == 0 ? point.Y >= available.Bottom - 5 :
                        barOptions.Edge == 1 ? point.X <= available.Left + 5 : point.X >= available.Right - 5;
                    if ((MenuOpen && menuOnDock) || (hit.Contains(point) && (dockWindow.IsVisible || onEdge)))
                        showDockUntil = now.AddMilliseconds(650);
                }
            }
            Reveal(statusWindow, !covered && (TestingBars || !barOptions.BarAuto || now < showBarUntil));
            Reveal(dockWindow, !covered && (TestingBars || !barOptions.DockAuto || now < showDockUntil));
        }

        private void BarTick()
        {
            if (sampleBar != null && sampleBar.IsVisible) sampleBar.Tick(Data, "ghost|D");
            if (!BarOn && !DockOn) return;
            if (TestingBars && DateTime.UtcNow >= previewBarsUntil)
            {
                previewBarsUntil = DateTime.MinValue;
                ApplyBars();
                return;
            }
            if (TestingBars) BarLabels();
            RefreshDesktopBars(false);
            if (available != Area)
            {
                Rect old = Area;
                UpdateArea();
                if (Area != old) Render();
            }
        }

        private void CloseBars()
        {
            edgeClock.Stop();
            if (MenuOpen) surfaceMenu.IsOpen = false;
            if (strip != null) { strip.Dispose(); strip = null; }
            if (dockFace != null) dockFace.Stop();
            if (sampleDock != null) sampleDock.Stop();
            if (statusWindow != null && statusWindow.IsVisible) statusWindow.Close();
            if (dockWindow != null && dockWindow.IsVisible) dockWindow.Close();
            dockFace = sampleDock = null;
            statusFace = sampleBar = null;
            statusWindow = dockWindow = null;
            dockApps.Clear();
            dockAppsDirty = false;
            scanningApps = false;
            barBox = dockBox = Rect.Empty;
            covered = false;
        }
    }
}
