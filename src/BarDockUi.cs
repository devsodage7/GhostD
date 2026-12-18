using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace GhostD
{
    internal sealed partial class Studio
    {
        private BarOptions barOptions;
        private string barsFile = BarOptions.FileName;
        private bool barMusicActive, barsDirty;
        private DateTime previewBarsUntil;
        private bool TestingBars { get { return previewBarsUntil != DateTime.MinValue; } }
        private bool BarOn { get { return barOptions != null && (barOptions.StatusBar || TestingBars); } }
        private bool DockOn { get { return barOptions != null && (barOptions.Dock || TestingBars); } }
        private bool BarUsesMusic { get { return BarOn && barOptions.Track; } }

        private void BuildBars()
        {
            try { barOptions = BarOptions.Load(barsFile); }
            catch (Exception)
            {
                barOptions = new BarOptions();
                barsFile = Path.Combine(Files.Folder, "bar-dock-recovered-" + Guid.NewGuid().ToString("N") + ".xml");
            }
            var o = barOptions;
            var scene = Get<Grid>("BarScene");
            scene.Background = Get<Grid>("Map").Background;
            scene.Clip = new RectangleGeometry(new Rect(0, 0, scene.Width, scene.Height), 21, 21);
            BindBarSwitch("EnableStatusBar", o.StatusBar, value => o.StatusBar = value);
            BindBarSwitch("EnableDock", o.Dock, value => o.Dock = value);
            BindBarSwitch("BarAuto", o.BarAuto, value => o.BarAuto = value);
            BindBarSwitch("BarTwelve", o.TwelveHour, value => o.TwelveHour = value);
            BindBarSwitch("BarSeconds", o.Seconds, value => o.Seconds = value);
            BindBarSwitch("BarTrack", o.Track, value => o.Track = value);
            BindBarSwitch("DockAuto", o.DockAuto, value => o.DockAuto = value);
            BindBarSwitch("DockRunning", o.Running, value => o.Running = value);
            BindBarSwitch("DockDots", o.Dots, value => o.Dots = value);
            BindBarSwitch("DockDownloads", o.Downloads, value => o.Downloads = value);
            BindBarSwitch("DockBin", o.Bin, value => o.Bin = value);
            BindBarChoices(o.Edge, value => o.Edge = value, "DockBottom", "DockLeft", "DockRight");
            BindBarChoices(o.BarSize, value => o.BarSize = value, "BarSmall", "BarMedium", "BarLarge");
            BindBarChoices(o.Look, value => o.Look = value, "BarDark", "BarLight", "BarAccent");
            BindBarSlider("DockSize", o.IconSize, value => o.IconSize = value);
            BindBarSlider("DockZoom", o.Zoom, value => o.Zoom = value);
            BindBarSlider("DockGap", o.Gap, value => o.Gap = value);
            BindBarSlider("BarOpacity", o.Opacity, value => o.Opacity = value);
            Get<Button>("BarPreview").Click += delegate { PreviewBars(); };
            Get<Button>("PinApp").Click += delegate
            {
                var picker = new OpenFileDialog { Title = "Pin local apps", CheckFileExists = true,
                    Filter = "Applications and shortcuts|*.exe;*.lnk", Multiselect = true, DereferenceLinks = false };
                if (picker.ShowDialog(Window) == true) AddPins(picker.FileNames);
            };
            Get<Button>("PinFolder").Click += delegate
            {
                using (var picker = new Forms.FolderBrowserDialog { Description = "Choose a folder to pin", ShowNewFolderButton = false })
                {
                    if (picker.ShowDialog(new FolderOwner(Window)) == Forms.DialogResult.OK) AddPins(new[] { picker.SelectedPath });
                }
            };
            WirePinDrop(Get<Grid>("BarDockPage"));
            edgeClock.Tick += delegate { RevealBars(); };
            RefreshDesktopBars(true);
        }

        private sealed class FolderOwner : Forms.IWin32Window
        {
            public IntPtr Handle { get; private set; }
            internal FolderOwner(Window window) { Handle = new System.Windows.Interop.WindowInteropHelper(window).Handle; }
        }

        private void BindBarSwitch(string name, bool value, Action<bool> assign)
        {
            var toggle = Get<ToggleButton>(name);
            toggle.IsChecked = value;
            RoutedEventHandler change = delegate
            {
                assign(toggle.IsChecked == true);
                if (name == "EnableStatusBar" || name == "EnableDock") previewBarsUntil = DateTime.MinValue;
                ChangeBars();
            };
            toggle.Checked += change;
            toggle.Unchecked += change;
        }

        private void BindBarSlider(string name, int value, Action<int> assign)
        {
            var slider = Get<Slider>(name);
            slider.Value = value;
            slider.ValueChanged += delegate
            {
                assign((int)slider.Value);
                ChangeBars();
            };
        }

        private void BindBarChoices(int value, Action<int> assign, params string[] names)
        {
            for (int i = 0; i < names.Length; i++)
            {
                int choice = i;
                var button = Get<RadioButton>(names[i]);
                button.IsChecked = i == value;
                button.Checked += delegate { assign(choice); ChangeBars(); };
            }
        }

        private void ChangeBars()
        {
            barsDirty = true;
            write.Stop();
            write.Start();
            ApplyBars();
        }

        private void ApplyBars()
        {
            if (barOptions == null || Exiting) return;
            Rect before = Area;
            RefreshDesktopBars(true);
            UpdateArea();
            if (before != Area || barMusicActive != BarUsesMusic) Render();
        }

        private void SaveBars()
        {
            if (!barsDirty) return;
            try { Files.Write(barsFile, barOptions, BarOptions.Xml); barsDirty = false; }
            catch (Exception e) { Status("Could not save Bar & Dock: " + e.GetBaseException().Message); }
        }

        private void ShowBarDock()
        {
            Show("WorkspacesPage", false);
            if (Get<RadioButton>("BarDockTab").IsChecked != true)
            {
                Get<RadioButton>("BarDockTab").IsChecked = true;
                return;
            }
            Show("DeskPage", false);
            Show("TaskbarPage", false);
            Show("WallpaperPage", false);
            Show("BarDockPage", true);
            CloseWallpaperPreview();
            RefreshPinList();
            PaintBarPreview();
            Status(barsFile == BarOptions.FileName ? "Preview shows both positions. Use the switches to keep either one on." :
                "Could not read bar-dock.xml. Changes will go into a recovery file.");
        }

        private void PreviewBars()
        {
            previewBarsUntil = TestingBars ? DateTime.MinValue : DateTime.UtcNow.AddSeconds(10);
            ApplyBars();
        }

        private void BarLabels()
        {
            var o = barOptions;
            Get<TextBlock>("DockSizeValue").Text = o.IconSize + " px";
            Get<TextBlock>("DockGapValue").Text = o.Gap + " px";
            Get<TextBlock>("DockZoomValue").Text = o.Zoom == 100 ? "Off" : (o.Zoom / 100.0).ToString("0.##") + "×";
            Get<TextBlock>("BarOpacityValue").Text = o.Opacity + "%";
            Get<Button>("BarPreview").Content = TestingBars ?
                "Stop preview · " + Math.Max(1, (int)Math.Ceiling((previewBarsUntil - DateTime.UtcNow).TotalSeconds)) + " s" : "Preview for 10 s";
            string text = TestingBars ? "Previewing both. Your switches will be restored automatically." :
                !BarOn && !DockOn ? "Both are off. Preview the layout on your desktop before switching on." :
                (BarOn ? o.BarAuto ? "Move to the top edge to show the status bar." :
                    strip != null && strip.Reserved ? "The status bar has its own space above apps." : "The status bar floats above apps." : "") +
                (DockOn ? (o.DockAuto ? " Move to the " + new[] { "bottom", "left", "right" }[o.Edge] + " work area edge to reveal the dock." :
                    " Right-click a dock icon for more options.") : "");
            Get<TextBlock>("BarInfo").Text = text.Trim();
        }

        private void WirePinDrop(UIElement element)
        {
            element.AllowDrop = true;
            element.PreviewDragOver += delegate(object sender, DragEventArgs e)
            {
                e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            element.PreviewDrop += delegate(object sender, DragEventArgs e)
            {
                var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (paths != null) AddPins(paths);
                e.Handled = true;
            };
        }

        private void AddPins(string[] paths)
        {
            string error = null;
            int added = 0;
            foreach (string path in paths.Take(BarOptions.PinLimit + 1))
            {
                if (barOptions.Pins.Count >= BarOptions.PinLimit) { error = "The dock holds 16 pins."; break; }
                try
                {
                    var pin = DockPin.FromPath(path);
                    if (barOptions.Pins.Any(p => SameApp(p.Target, pin.Target)) || SameApp(pin.Target, ExplorerPath))
                    { error = "Already on the dock."; continue; }
                    barOptions.Pins.Add(pin);
                    added++;
                }
                catch (Exception e) { error = e.GetBaseException().Message; }
            }
            if (added != 0) { RefreshPinList(); ChangeBars(); }
            if (error != null) BarNotice(error);
            else if (added != 0) Status("Pinned " + added + (added == 1 ? " item." : " items.") + (DockOn ? "" : " Switch on Dock to use it."));
        }

        private void BarNotice(string message)
        {
            Status(message);
            if (!Window.IsVisible || Window.WindowState == WindowState.Minimized)
                tray.ShowBalloonTip(3500, "Bar & Dock", message, Forms.ToolTipIcon.Info);
        }

        private void MovePin(DockPin pin, int offset)
        {
            int index = barOptions.Pins.IndexOf(pin);
            if (index < 0) return;
            if (offset != 0 && (index + offset < 0 || index + offset >= barOptions.Pins.Count)) return;
            barOptions.Pins.RemoveAt(index);
            if (offset != 0) barOptions.Pins.Insert(index + offset, pin);
            RefreshPinList();
            ChangeBars();
            if (offset == 0) Status("Unpinned " + pin.Name + ". The original stays on disk.");
        }

        private void RefreshPinList()
        {
            var list = Get<StackPanel>("DockPins");
            list.Children.Clear();
            Show("NoPins", barOptions.Pins.Count == 0);
            foreach (var entry in barOptions.Pins)
            {
                var pin = entry;
                var row = new DockPanel { Margin = new Thickness(0, 0, 5, 6) };
                int index = barOptions.Pins.IndexOf(pin);
                foreach (int step in new[] { 0, 1, -1 })
                {
                    int offset = step;
                    var b = new Button { Content = step == 0 ? "Unpin" : step == 1 ? "↓" : "↑",
                        ToolTip = step == 0 ? "Unpin " + pin.Name : "Move " + pin.Name + (step > 0 ? " later" : " earlier"),
                        Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(4, 0, 0, 0),
                        IsEnabled = step == 0 || (index + step >= 0 && index + step < barOptions.Pins.Count) };
                    AutomationProperties.SetName(b, (string)b.ToolTip);
                    b.Click += delegate { MovePin(pin, offset); };
                    DockPanel.SetDock(b, Dock.Right);
                    row.Children.Add(b);
                }
                row.Children.Add(new Viewbox { Width = 28, Height = 28, Margin = new Thickness(0, 0, 9, 0), Child = DockArt.ForPin(pin) });
                row.Children.Add(new TextBlock { Text = pin.Name, ToolTip = pin.Target, VerticalAlignment = VerticalAlignment.Center,
                    FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                list.Children.Add(row);
            }
        }

        private Forms.ToolStripMenuItem BarTray()
        {
            var group = new Forms.ToolStripMenuItem("Bar && Dock");
            group.DropDownItems.Add("Open Bar && Dock", null, delegate { Open(); ShowBarDock(); });
            var bar = new Forms.ToolStripMenuItem("Status bar", null, delegate { Get<ToggleButton>("EnableStatusBar").IsChecked = !barOptions.StatusBar; });
            var dock = new Forms.ToolStripMenuItem("Dock", null, delegate { Get<ToggleButton>("EnableDock").IsChecked = !barOptions.Dock; });
            var preview = new Forms.ToolStripMenuItem("Preview for 10 seconds", null, delegate { PreviewBars(); });
            group.DropDownItems.Add(bar);
            group.DropDownItems.Add(dock);
            group.DropDownItems.Add(preview);
            group.DropDownOpening += delegate
            {
                bar.Checked = barOptions.StatusBar;
                dock.Checked = barOptions.Dock;
                preview.Text = TestingBars ? "Stop preview" : "Preview for 10 seconds";
            };
            return group;
        }
    }
}
