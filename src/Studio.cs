using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Ink = System.Drawing.Color;

namespace GhostD
{
    internal sealed partial class Studio : IDisposable
    {
        internal readonly Window Window;
        internal readonly Readout Data = new Readout();
        internal Desk Current { get { return profile.Current; } }
        internal Kind Selected { get; private set; }
        internal Rect Area { get; private set; }
        internal double Dpi { get; private set; }
        internal bool Hidden { get; private set; }
        internal bool Exiting { get; private set; }
        internal bool Snap { get { return profile.Snap; } }

        private readonly Profile profile;
        private readonly List<WidgetWindow> windows = new List<WidgetWindow>();
        private readonly DispatcherTimer clock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        private readonly DispatcherTimer write = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        private readonly Forms.NotifyIcon tray;
        private readonly Forms.ContextMenuStrip menu = new Forms.ContextMenuStrip { ShowImageMargin = false, ShowCheckMargin = true };
        private readonly System.Drawing.Icon icon;
        private readonly string settings = Files.Settings;
        private Desk lastLayout;
        private bool ready, dirty, appearanceReady, lightTheme, highContrast, startHidden;
        private int ticks;
        private View returnMode = View.Bar;
        private Forms.ToolStripMenuItem musicToggle, previousItem, playPauseItem, nextItem, taskbarToggle;
        private readonly Dictionary<View, Forms.ToolStripMenuItem> modeItems = new Dictionary<View, Forms.ToolStripMenuItem>();
        private readonly Dictionary<TaskbarMode, Forms.ToolStripMenuItem> taskbarItems = new Dictionary<TaskbarMode, Forms.ToolStripMenuItem>();

        internal Studio()
        {
            try { profile = Files.Open(); }
            catch (Exception)
            {
                profile = new Profile();
                settings = Path.Combine(Files.Folder, "recovered-" + Guid.NewGuid().ToString("N") + ".xml");
            }
            Window = App.Read<Window>("Studio.xaml");
            Application.Current.MainWindow = Window;
            Window.Icon = App.Read<DrawingImage>("Mark.xaml");
            Get<Image>("Mark").Source = Window.Icon;
            Window.DataContext = Data;
            Get<Grid>("Map").Background = Ridgeline.Draw();
            Window.Loaded += delegate
            {
                if (ready) return;
                ready = true;
                BuildControls();
                BuildTaskbar();
                BuildWallpaper();
                BuildWorkspaceControls();
                RefreshAppearance(true);
                UpdateArea();
                BuildBars();
                UpdateArea();
                SelectFirst();
                foreach (var tile in Current.Tiles)
                    windows.Add(new WidgetWindow(this, tile, Get<Canvas>("Miniatures")));
                Render();
                LayoutList();
                Status(settings == Files.Settings ? "Right-click a desktop widget to edit it." : "Could not read desk.xml. Changes will be saved in a recovery file.");
                clock.Start();
                if (startHidden)
                {
                    startHidden = false;
                    Window.Hide();
                    Window.Opacity = 1;
                    Window.WindowState = WindowState.Normal;
                }
            };
            Window.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e)
            {
                if (Exiting) return;
                e.Cancel = true;
                Window.Hide();
                Save();
            };
            Window.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(Click));
            Window.AddHandler(RadioButton.CheckedEvent, new RoutedEventHandler(TabChecked));
            Window.PreviewKeyDown += Keys;
            Window.Activated += Restack;
            Window.Deactivated += Restack;
            Window.StateChanged += Restack;
            Window.StateChanged += delegate { if (Window.WindowState == WindowState.Minimized) CloseWallpaperPreview(); };
            Window.IsVisibleChanged += delegate { Restack(Window, EventArgs.Empty); };
            Window.IsVisibleChanged += delegate { if (!Window.IsVisible) CloseWallpaperPreview(); };
            clock.Tick += delegate
            {
                // Only the frame sampler produces a new reading every half second.
                if ((++ticks & 1) != 0) { Data.RefreshFps(); return; }
                Data.Tick();
                TickSkins();
                foreach (var window in windows) window.RefreshAccessibility();
                UpdateTray();
                if ((ticks & 7) == 0) RefreshAppearance(false);
                TaskbarTick();
                WallpaperTick();
                BarTick();
            };
            write.Tick += delegate { write.Stop(); Save(); };
            SystemEvents.DisplaySettingsChanged += DisplayChanged;
            SystemEvents.UserPreferenceChanged += PreferenceChanged;
            icon = System.Drawing.Icon.ExtractAssociatedIcon(Forms.Application.ExecutablePath);
            tray = new Forms.NotifyIcon { Icon = icon, Text = "ghost|D", ContextMenuStrip = menu, Visible = true };
            tray.MouseClick += delegate(object sender, Forms.MouseEventArgs e) { if (e.Button == Forms.MouseButtons.Left) Open(); };
            menu.Items.Add("Open ghost|D", null, delegate { Open(); });
            var visibility = menu.Items.Add("Hide widgets", null, delegate { HideWidgets(); });
            menu.Items.Add(new Forms.ToolStripSeparator());
            foreach (View view in Enum.GetValues(typeof(View)))
            {
                View choice = view;
                var item = new Forms.ToolStripMenuItem("ScreenStats · " + ModeName(choice), null, delegate
                {
                    Current.Get(Kind.ScreenStats).Visible = true;
                    Hidden = false;
                    Selected = Kind.ScreenStats;
                    SetMode(choice);
                });
                modeItems.Add(choice, item);
                menu.Items.Add(item);
            }
            menu.Items.Add(new Forms.ToolStripSeparator());
            musicToggle = new Forms.ToolStripMenuItem("Music mode", null, delegate { ToggleTrayMusic(); });
            previousItem = new Forms.ToolStripMenuItem("Previous track", null, delegate { Data.Act("previous"); UpdateTray(); });
            playPauseItem = new Forms.ToolStripMenuItem("Play / pause", null, delegate { Data.Act("toggle"); UpdateTray(); });
            nextItem = new Forms.ToolStripMenuItem("Next track", null, delegate { Data.Act("next"); UpdateTray(); });
            menu.Items.Add(musicToggle);
            menu.Items.Add(previousItem);
            menu.Items.Add(playPauseItem);
            menu.Items.Add(nextItem);
            menu.Items.Add(new Forms.ToolStripSeparator());
            var taskbarMenu = new Forms.ToolStripMenuItem("Taskbar");
            taskbarToggle = new Forms.ToolStripMenuItem("Style the taskbar", null, delegate { SetTaskbarEnabled(!Taskbar.Enabled); });
            taskbarMenu.DropDownItems.Add(taskbarToggle);
            taskbarMenu.DropDownItems.Add(new Forms.ToolStripSeparator());
            taskbarMenu.DropDownItems.Add(new Forms.ToolStripMenuItem("Appearance") { Enabled = false });
            foreach (TaskbarMode mode in Enum.GetValues(typeof(TaskbarMode)))
            {
                TaskbarMode choice = mode;
                var item = new Forms.ToolStripMenuItem(TaskbarStyle.Name(choice), null, delegate
                {
                    Taskbar.Mode = choice;
                    SetTaskbarEnabled(true);
                });
                taskbarItems.Add(choice, item);
                taskbarMenu.DropDownItems.Add(item);
            }
            taskbarMenu.DropDownItems.Add(new Forms.ToolStripSeparator());
            taskbarMenu.DropDownItems.Add(new Forms.ToolStripMenuItem("Preview for 10 seconds", null, delegate { StartPreview(); }));
            menu.Items.Add(taskbarMenu);
            menu.Items.Add(WallpaperTray());
            menu.Items.Add(BarTray());
            menu.Items.Add(WorkspaceTray());
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Quit ghost|D", null, delegate { Quit(); });
            menu.Opening += delegate
            {
                Data.Tick();
                UpdateTray();
                visibility.Text = Hidden ? "Show widgets" : "Hide widgets";
                bool statsOn = !Hidden && Current.Get(Kind.ScreenStats).Visible;
                bool music = statsOn && Current.Mode == View.Music;
                var accent = ((SolidColorBrush)Application.Current.FindResource("Accent")).Color;
                foreach (var pair in modeItems)
                {
                    bool active = statsOn && Current.Mode == pair.Key;
                    pair.Value.Checked = active;
                    pair.Value.ForeColor = active && !highContrast ? Ink.FromArgb(accent.R, accent.G, accent.B) : menu.ForeColor;
                }
                musicToggle.Visible = Current.Get(Kind.ScreenStats).Visible;
                musicToggle.Checked = music;
                musicToggle.Text = music ? "Turn off music mode" : "Music mode";
                previousItem.Visible = playPauseItem.Visible = nextItem.Visible = music;
                previousItem.Enabled = music && Data.CanPrevious;
                playPauseItem.Enabled = music && Data.CanPlay;
                nextItem.Enabled = music && Data.CanNext;
                playPauseItem.Text = Data.IsPlaying ? "Pause" : "Play";
                taskbarToggle.Checked = Taskbar.Enabled;
                foreach (var pair in taskbarItems) pair.Value.Checked = Taskbar.Mode == pair.Key;
            };
            Data.SessionDone += delegate
            {
                tray.ShowBalloonTip(4000, "Focus timer", "25 minutes complete. Time for a break.", Forms.ToolTipIcon.Info);
            };
        }

        private sealed class TrayColors : Forms.ProfessionalColorTable
        {
            private readonly bool light;
            public TrayColors(bool light)
            {
                this.light = light;
                UseSystemColors = false;
            }
            public override Ink ToolStripDropDownBackground { get { return light ? Ink.FromArgb(242, 242, 244) : Ink.FromArgb(27, 28, 31); } }
            public override Ink MenuItemSelected { get { return light ? Ink.FromArgb(212, 214, 218) : Ink.FromArgb(53, 55, 59); } }
            public override Ink MenuItemBorder { get { return light ? Ink.FromArgb(176, 178, 184) : Ink.FromArgb(62, 64, 68); } }
            public override Ink MenuBorder { get { return light ? Ink.FromArgb(184, 186, 190) : Ink.FromArgb(62, 64, 68); } }
            public override Ink SeparatorDark { get { return MenuBorder; } }
            public override Ink SeparatorLight { get { return ToolStripDropDownBackground; } }
        }

        private T Get<T>(string name) where T : FrameworkElement { return (T)Window.FindName(name); }
        private void Status(string value)
        {
            var output = Get<TextBlock>("Status");
            output.Text = value;
            output.ToolTip = value;
        }

        internal void StartHidden()
        {
            if (Exiting) return;
            startHidden = true;
            Window.ShowInTaskbar = false;
            Window.ShowActivated = false;
            Window.Opacity = 0;
            Window.WindowState = WindowState.Minimized;
            Window.Show();
        }

        internal void Open()
        {
            if (Exiting) return;
            startHidden = false;
            Window.ShowInTaskbar = true;
            Window.ShowActivated = true;
            Window.Opacity = 1;
            if (!Window.IsVisible) Window.Show();
            if (Window.WindowState == WindowState.Minimized) Window.WindowState = WindowState.Normal;
            Window.Activate();
        }

        private void Restack(object sender, EventArgs e)
        {
            if (Exiting) return;
            Window.Dispatcher.BeginInvoke(new Action(delegate
            {
                if (Exiting) return;
                foreach (var widget in windows) widget.Stack();
            }));
        }

        private void UpdateArea()
        {
            Dpi = VisualTreeHelper.GetDpi(Window).DpiScaleX;
            Area = WidgetArea(SystemParameters.WorkArea);
            var map = Get<Grid>("Map");
            map.Width = Area.Width;
            map.Height = Area.Height;
            map.Clip = new RectangleGeometry(new Rect(Area.Size), 30, 30);
            Get<TextBlock>("DisplayText").Text = String.Format("Work area  ·  {0:0} × {1:0}", Area.Width * Dpi, Area.Height * Dpi);
        }

        private void DisplayChanged(object sender, EventArgs e)
        {
            Window.Dispatcher.BeginInvoke(new Action(delegate
            {
                if (!ready || Exiting) return;
                UpdateArea();
                RefreshDesktopBars(true);
                UpdateArea();
                Render();
                RefreshAppearance(true);
                WallpaperDisplays();
            }));
        }

        private void PreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            Window.Dispatcher.BeginInvoke(new Action(delegate
            {
                if (!ready || Exiting) return;
                if (e.Category == UserPreferenceCategory.Desktop)
                {
                    UpdateArea();
                    Render();
                }
                RefreshAppearance(true);
            }));
        }

        private static bool ReadLightTheme()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object value = key == null ? null : key.GetValue("AppsUseLightTheme");
                    return !(value is int) || (int)value != 0;
                }
            }
            catch (UnauthorizedAccessException) { return true; }
            catch (System.Security.SecurityException) { return true; }
            catch (IOException) { return true; }
        }

        private void RefreshAppearance(bool force)
        {
            bool light = ReadLightTheme();
            bool contrast = SystemParameters.HighContrast;
            if (!force && appearanceReady && light == lightTheme && contrast == highContrast) return;
            ApplyAppearance(light, contrast);
        }

        private static SolidColorBrush Freeze(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        private void ApplyAppearance(bool light, bool contrast)
        {
            lightTheme = light;
            highContrast = contrast;
            appearanceReady = true;
            var res = Application.Current.Resources;
            Color body, edge, divider, ink, sub, label, glyph, cool, warm, hot, pillInk, shadow;
            bool shadowOn = !contrast;
            if (contrast)
            {
                Color window = SystemColors.WindowColor, text = SystemColors.WindowTextColor;
                body = window;
                edge = divider = text;
                ink = sub = label = glyph = cool = warm = hot = text;
                pillInk = SystemColors.HighlightTextColor;
                shadow = Colors.Transparent;
                res["BarPillBrush"] = Freeze(SystemColors.HighlightColor);
                shadowOn = false;
            }
            else if (light)
            {
                body = Color.FromArgb(89, 242, 242, 244);
                edge = divider = Color.FromArgb(65, 0, 0, 0);
                ink = Color.FromArgb(255, 24, 26, 30);
                sub = Color.FromArgb(255, 36, 39, 43);
                label = Color.FromArgb(255, 53, 56, 62);
                glyph = Color.FromArgb(255, 49, 57, 61);
                cool = Color.FromArgb(255, 20, 112, 84);
                warm = Color.FromArgb(255, 143, 77, 0);
                hot = Color.FromArgb(255, 170, 29, 29);
                pillInk = Color.FromArgb(255, 22, 23, 25);
                shadow = Colors.White;
                res["BarPillBrush"] = res["Accent"];
            }
            else
            {
                body = Color.FromArgb(89, 23, 25, 28);
                edge = divider = Color.FromArgb(40, 255, 255, 255);
                ink = Color.FromArgb(255, 245, 245, 247);
                sub = Color.FromArgb(255, 236, 236, 239);
                label = Color.FromArgb(255, 225, 225, 230);
                glyph = Color.FromArgb(255, 222, 228, 233);
                cool = Color.FromArgb(255, 157, 239, 209);
                warm = Color.FromArgb(255, 255, 196, 110);
                hot = Color.FromArgb(255, 255, 130, 125);
                pillInk = Color.FromArgb(255, 22, 23, 25);
                shadow = Colors.Black;
                res["BarPillBrush"] = res["Accent"];
            }
            res["BarBodyBrush"] = Freeze(body);
            res["BarEdgeBrush"] = Freeze(edge);
            res["BarDividerBrush"] = Freeze(divider);
            res["BarInkBrush"] = Freeze(ink);
            res["BarSubBrush"] = Freeze(sub);
            res["BarLabelBrush"] = Freeze(label);
            res["BarGlyphBrush"] = Freeze(glyph);
            res["BarCoolBrush"] = Freeze(cool);
            res["BarWarmBrush"] = Freeze(warm);
            res["BarHotBrush"] = Freeze(hot);
            res["BarPillInkBrush"] = Freeze(pillInk);
            var effect = new DropShadowEffect
            {
                Color = shadow, BlurRadius = shadowOn ? 2.5 : 0, ShadowDepth = shadowOn ? 1 : 0,
                Direction = 270, Opacity = shadowOn ? (light ? 0.9 : 0.78) : 0, RenderingBias = RenderingBias.Performance
            };
            effect.Freeze();
            res["BarShadowEffect"] = effect;
            StyleTray(light, contrast);
        }

        private void StyleTray(bool light, bool contrast)
        {
            if (contrast)
            {
                menu.RenderMode = Forms.ToolStripRenderMode.System;
                menu.BackColor = System.Drawing.SystemColors.Menu;
                menu.ForeColor = System.Drawing.SystemColors.MenuText;
            }
            else
            {
                menu.Renderer = new Forms.ToolStripProfessionalRenderer(new TrayColors(light));
                menu.BackColor = light ? Ink.FromArgb(242, 242, 244) : Ink.FromArgb(27, 28, 31);
                menu.ForeColor = light ? Ink.FromArgb(24, 26, 30) : Ink.WhiteSmoke;
            }
        }

        private void UpdateTray()
        {
            if (Exiting) return;
            bool stats = !Hidden && Current.Get(Kind.ScreenStats).Visible;
            string tip;
            if (Hidden) tip = "ghost|D\nWidgets hidden";
            else if (!stats) tip = "ghost|D";
            else if (Current.Mode == View.Music) tip = "ghost|D\nMusic mode";
            else
            {
                tip = Data.MemoryTip;
                if (tip.Length > 63) tip = "ghost|D\nRAM: " + Data.Ram;
            }
            if (tip.Length > 63) tip = tip.Substring(0, 63);
            if (tray.Text != tip) tray.Text = tip;
        }

        private void ToggleTrayMusic()
        {
            var tile = Current.Get(Kind.ScreenStats);
            if (!Hidden && tile.Visible && Current.Mode == View.Music)
            {
                SetMode(returnMode == View.Music ? View.Bar : returnMode);
                return;
            }
            if (Current.Mode != View.Music) returnMode = Current.Mode;
            tile.Visible = true;
            Hidden = false;
            Selected = Kind.ScreenStats;
            SetMode(View.Music);
        }

        private void Render()
        {
            if (appliedInk != Current.Ink)
            {
                var accent = BrushOf(Desk.Colors[Current.Ink]);
                Application.Current.Resources["Accent"] = accent;
                if (!highContrast) Application.Current.Resources["BarPillBrush"] = accent;
                appliedInk = Current.Ink;
                if (barOptions != null && barOptions.Look == 2) RefreshDesktopBars(true);
            }
            foreach (var window in windows) window.Update();
            ConfigureSkins();
            UpdateTray();
            Get<TextBlock>("CountText").Text = Hidden ? "Hidden" : Current.Count + " visible";
            Get<Button>("HideAll").Content = Hidden ? "Show widgets" : "Hide widgets";
            Get<Border>("Empty").Visibility = Hidden || Current.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ((TextBlock)Get<Border>("Empty").Child).Text = Hidden ? "Widgets hidden" : "Switch on a widget to place it here.";
            Get<CheckBox>("Snap").IsChecked = Snap;
            Get<TextBlock>("ColorName").Text = colorNames[Current.Ink];
            for (int i = 0; i < dots.Count; i++)
                dots[i].BorderBrush = i == Current.Ink ? Brushes.White : Brushes.Transparent;
            foreach (var tile in Current.Tiles) UpdateRow(tile);
            if (Taskbar.MatchAccent)
            {
                string hex = AccentHex();
                if (!String.Equals(hex, Taskbar.Tint, StringComparison.OrdinalIgnoreCase))
                {
                    Taskbar.SetAccent(hex);
                    TaskbarHost.Sync(Taskbar, Previewing, PreviewState);
                    Changed();
                }
            }
            UpdateTaskbar();
            Inspector();
        }

        internal void Select(Kind kind, string skinId = null)
        {
            Selected = kind;
            selectedSkin = skinId;
            foreach (var widget in windows) widget.Highlight();
            foreach (var tile in Current.Tiles) UpdateRow(tile);
            Inspector();
        }

        internal void Guides(Rect? bounds)
        {
            bool moving = bounds.HasValue;
            Rect box = bounds.GetValueOrDefault();
            Show("CentreX", moving && Math.Abs(box.Left + box.Width / 2 - Area.Left - Area.Width / 2) < 1);
            Show("CentreY", moving && Math.Abs(box.Top + box.Height / 2 - Area.Top - Area.Height / 2) < 1);
            Get<TextBlock>("MoveHint").Text = moving
                ? String.Format("X  {0:0}     Y  {1:0} px", (box.Left - Area.Left) * Dpi, (box.Top - Area.Top) * Dpi)
                : "Drag here or on your desktop";
        }

        internal void Edit(Kind kind, string skinId = null)
        {
            Open();
            ShowLayouts(false);
            Select(kind, skinId);
        }

        internal void Toggle(Kind kind, bool enabled, string skinId = null)
        {
            if (enabled && kind == Kind.Skin && !LoadSkin(Skin(skinId))) enabled = false;
            Current.Get(kind, skinId).Visible = enabled;
            if (enabled) Hidden = false;
            Selected = kind;
            selectedSkin = skinId;
            Commit();
        }

        private void HideWidgets()
        {
            Hidden = !Hidden;
            Render();
            Status(Hidden ? "Widgets hidden until you show them again." : "Desktop restored.");
        }

        private void SetMode(View mode)
        {
            if (Current.Mode != View.Music && mode == View.Music) returnMode = Current.Mode;
            var tile = Current.Get(Kind.ScreenStats);
            if (!tile.Locked && mode == View.Card && Current.Mode != View.Card)
            {
                tile.X = .96; tile.Y = .49; tile.Pinned = false;
            }
            if (!tile.Locked && mode != View.Card && Current.Mode == View.Card)
            {
                tile.X = .5; tile.Y = .014; tile.Pinned = true;
            }
            Current.Mode = mode;
            Commit();
        }

        private void TabChecked(object sender, RoutedEventArgs e)
        {
            var tab = e.Source as RadioButton;
            if (tab == null || tab.Tag == null) return;
            switch (tab.Tag.ToString())
            {
                case "widgets": ShowLayouts(false); break;
                case "layouts": ShowLayouts(true); break;
                case "taskbar": ShowTaskbar(true); break;
                case "wallpapers": ShowWallpaper(); break;
                case "bar-dock": ShowBarDock(); break;
                case "workspaces": ShowWorkspaces(); break;
            }
        }

        private void Click(object sender, RoutedEventArgs e)
        {
            var button = e.Source as ButtonBase;
            if (button == null || button.Tag == null) return;
            var tile = SelectedTile;
            switch (button.Tag.ToString())
            {
                case "min": SystemCommands.MinimizeWindow(Window); return;
                case "max":
                    if (Window.WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(Window);
                    else SystemCommands.MaximizeWindow(Window);
                    return;
                case "close": Window.Close(); return;
                case "quit": Quit(); return;
                case "hide": HideWidgets(); return;
                case "widgets": ShowLayouts(false); return;
                case "layouts": ShowLayouts(true); return;
                case "tb-swatch":
                    SetTaskbarTint(button.CommandParameter.ToString());
                    return;
                case "tb-rule-mode":
                    CycleRule(button.CommandParameter.ToString());
                    ApplyTaskbar(true);
                    return;
                case "tb-preview": StartPreview(); return;
                case "save": NameLayout(); return;
                case "confirm": SaveLayout(); return;
                case "cancel": Get<Border>("NamePanel").Visibility = Visibility.Collapsed; return;
                case "export": Export(); return;
                case "import": Import(); return;
                case "reload-skin": ReloadSkin(); return;
                case "remove-skin": RemoveSkin(); return;
                case "undo": UndoLayout(); return;
                case "mode": SetMode((View)Enum.Parse(typeof(View), button.Name)); return;
                case "smaller": tile.Scale = Math.Max(75, tile.Scale - 5); break;
                case "larger": tile.Scale = Math.Min(150, tile.Scale + 5); break;
                case "pin": tile.Pinned = ((CheckBox)button).IsChecked == true; break;
                case "lock": tile.Locked = ((CheckBox)button).IsChecked == true; break;
                case "snap": profile.Snap = ((CheckBox)button).IsChecked == true; break;
                case "twelve": Current.TwelveHour = ((CheckBox)button).IsChecked == true; break;
                case "pass": Current.ClickThrough = ((CheckBox)button).IsChecked == true; break;
                case "reset":
                    var original = Selected == Kind.Skin ? Skin(tile.SkinId).Placement(0) : Desk.Preset(0).Get(Selected);
                    bool card = Selected == Kind.ScreenStats && Current.Mode == View.Card;
                    tile.X = card ? .96 : original.X;
                    tile.Y = card ? .49 : original.Y;
                    tile.Scale = 100;
                    break;
                default: Data.Act(button.Tag.ToString()); return;
            }
            Commit();
        }

        private void Keys(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control) NameLayout();
            else if (e.Key == Key.Enter && Get<TextBox>("LayoutName").IsKeyboardFocused) SaveLayout();
            else if (e.Key == Key.Escape && Get<Border>("NamePanel").IsVisible) Get<Border>("NamePanel").Visibility = Visibility.Collapsed;
            else if ((Keyboard.Modifiers & ModifierKeys.Control) != 0 && !(e.OriginalSource is TextBox))
            {
                int step = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 10 : 1;
                var selected = windows.First(w => w.Key == SelectedTile.Key);
                switch (e.Key)
                {
                    case Key.Left: selected.Nudge(-step, 0); break;
                    case Key.Right: selected.Nudge(step, 0); break;
                    case Key.Up: selected.Nudge(0, -step); break;
                    case Key.Down: selected.Nudge(0, step); break;
                    default: return;
                }
            }
            else return;
            e.Handled = true;
        }

        private void Commit()
        {
            Render();
            Changed();
        }

        internal void Changed()
        {
            dirty = true;
            write.Stop();
            write.Start();
        }

        private void Save()
        {
            SaveBars();
            if (!dirty) return;
            try
            {
                Files.Write(settings, profile);
                dirty = false;
                Status(settings == Files.Settings ? "Desktop saved locally." : "Saved to " + settings);
            }
            catch (Exception error) { Status("Could not save: " + error.GetBaseException().Message); }
        }

        internal void Quit()
        {
            if (Exiting) return;
            Exiting = true;
            Application.Current.Shutdown();
        }

        public void Dispose()
        {
            Exiting = true;
            clock.Stop();
            write.Stop();
            CloseWorkspaceControls();
            CloseBars();
            CloseSkins();
            CloseWallpaper();
            TaskbarHost.Shutdown();
            SystemEvents.DisplaySettingsChanged -= DisplayChanged;
            SystemEvents.UserPreferenceChanged -= PreferenceChanged;
            Save();
            tray.Visible = false;
            tray.Dispose();
            menu.Dispose();
            icon.Dispose();
            Data.Dispose();
        }
    }
}
