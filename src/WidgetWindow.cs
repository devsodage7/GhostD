using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace GhostD
{
    internal sealed class WidgetWindow
    {
        private const int ExStyle = -20, Tool = 0x80, NoActivate = 0x08000000, Pass = 0x20;
        private const int HoverInterval = 85;
        private readonly Studio studio;
        private readonly Kind kind;
        private readonly string skinId;
        private SkinView skin;
        private bool removed;
        internal string Key { get { return skinId ?? kind.ToString(); } }
        private readonly Window window;
        private readonly Canvas map;
        private readonly Border miniature;
        private readonly Viewbox surface = new Viewbox();
        private readonly Viewbox sample = new Viewbox { IsHitTestVisible = false };
        private readonly DispatcherTimer hover = new DispatcherTimer(DispatcherPriority.Render);
        private string baseKey, surfaceKey;
        private Size collapsedSize, expandedSize;
        private bool dragging, pointerInside, hoverExpanded, wasVisible, wasFade;
        private double alpha = 1, fadeFrom = 1;
        private long fadeStarted, hoverStarted;
        private Point start, origin;

        internal WidgetWindow(Studio studio, Tile tile, Canvas map)
        {
            this.studio = studio;
            kind = tile.Id;
            skinId = tile.SkinId;
            this.map = map;
            hover.Interval = TimeSpan.FromMilliseconds(HoverInterval);
            hover.Tick += HoverTick;
            window = new Window
            {
                Title = "ghost|D · " + studio.Label(tile), WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false,
                AllowsTransparency = true, Background = Brushes.Transparent, Content = surface,
                WindowStartupLocation = WindowStartupLocation.Manual, DataContext = studio.Data
            };
            window.SourceInitialized += delegate { UpdateStyle(); };
            window.MouseRightButtonUp += delegate { studio.Edit(kind, skinId); };
            window.AddHandler(Button.ClickEvent, new RoutedEventHandler(delegate(object sender, RoutedEventArgs e)
            {
                var button = e.Source as Button;
                if (button != null) studio.Data.Act((string)button.Tag);
            }));
            window.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e)
            {
                if (studio.Exiting || removed) return;
                e.Cancel = true;
                studio.Window.Dispatcher.BeginInvoke(new Action(delegate { if (!removed) studio.Toggle(kind, false, skinId); }));
            };
            miniature = new Border { Child = sample, Background = Brushes.Transparent,
                BorderThickness = new Thickness(3), DataContext = studio.Data };
            map.Children.Add(miniature);
            WireDrag(window, false);
            WireDrag(miniature, true);
        }

        private Tile Tile { get { return studio.Current.Get(kind, skinId); } }
        internal void Remove()
        {
            removed = true;
            hover.Stop();
            surface.Child = sample.Child = null;
            map.Children.Remove(miniature);
            window.Close();
        }
        private View Mode { get { return studio.Current.Mode; } }
        private bool StatsBar { get { return kind == Kind.ScreenStats && (Mode == View.Bar || Mode == View.Compact || Mode == View.Music); } }
        private bool Hoverable { get { return StatsBar && Tile.Visible && !studio.Hidden; } }
        private bool FadeEnabled { get { return Hoverable && studio.Current.ClickThrough; } }

        private bool PassNow
        {
            get
            {
                var desk = studio.Current;
                if (kind != Kind.ScreenStats || !desk.ClickThrough) return false;
                if (desk.Mode == View.Bar || desk.Mode == View.Compact) return true;
                return desk.Mode == View.Music && !hoverExpanded;
            }
        }

        private void UpdateStyle()
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) return;
            int style = GetWindowLong(handle, ExStyle) | NoActivate | Tool;
            SetWindowLong(handle, ExStyle, PassNow ? style | Pass : style & ~Pass);
        }

        internal void Update()
        {
            var tile = Tile;
            if (!tile.Visible || studio.Hidden || (kind == Kind.Skin && studio.Skin(skinId).View == null))
            {
                if (window.IsVisible) window.Hide();
                miniature.Visibility = Visibility.Collapsed;
                hover.Stop();
                wasVisible = false;
                hoverExpanded = false;
                pointerInside = false;
                alpha = fadeFrom = 1;
                window.Opacity = 1;
                return;
            }

            if (kind == Kind.Skin)
            {
                var view = studio.Skin(skinId).View;
                if (skin != view)
                {
                    skin = view;
                    var face = view.Root;
                    collapsedSize = new Size(face.Width, face.Height);
                    surface.Child = face;
                    sample.Child = new Border { Width = face.Width, Height = face.Height, Background = new VisualBrush(face) };
                    miniature.CornerRadius = new CornerRadius(8);
                }
                Present(tile);
                return;
            }

            string key = kind == Kind.ScreenStats
                ? (Mode == View.Music ? "MusicBar" : Mode.ToString())
                : kind.ToString();
            if (baseKey != key)
            {
                var view = (DataTemplate)Application.Current.FindResource(key);
                var face = (FrameworkElement)view.LoadContent();
                collapsedSize = new Size(face.Width, face.Height);
                sample.Child = face;
                miniature.CornerRadius = new CornerRadius(key == "Compact" || key == "Bar" || key == "MusicBar" ? 26 : 24);
                baseKey = key;
                surfaceKey = null;
                hoverExpanded = false;
                pointerInside = false;
                alpha = fadeFrom = 1;
                window.Opacity = 1;
                hoverStarted = Stopwatch.GetTimestamp();
                wasFade = FadeEnabled;
            }

            bool open = Hoverable && hoverExpanded;
            string wanted = !open ? key : Mode == View.Music ? "MusicBarOpen" : "BarOpen";
            if (surfaceKey != wanted)
            {
                var view = (DataTemplate)Application.Current.FindResource(wanted);
                var face = (FrameworkElement)view.LoadContent();
                if (open) expandedSize = new Size(face.Width, face.Height);
                surface.Child = face;
                surfaceKey = wanted;
            }

            if (!FadeEnabled && alpha != 1)
            {
                alpha = fadeFrom = 1;
                window.Opacity = 1;
            }
            if (FadeEnabled != wasFade)
            {
                wasFade = FadeEnabled;
                fadeFrom = alpha;
                fadeStarted = Stopwatch.GetTimestamp();
            }

            Present(tile);
        }

        private void Present(Tile tile)
        {
            miniature.Cursor = tile.Locked ? Cursors.Hand : Cursors.SizeAll;
            miniature.Visibility = Visibility.Visible;
            Place();
            if (!wasVisible)
            {
                wasVisible = true;
                window.Opacity = alpha;
                window.Show();
                UpdateStyle();
            }
            window.Cursor = tile.Locked ? Cursors.Arrow : Cursors.SizeAll;
            UpdateAccessibility();
            Stack();
            Highlight();
            if (Hoverable)
            {
                if (!hover.IsEnabled) hover.Start();
            }
            else if (hover.IsEnabled) hover.Stop();
        }

        internal void RefreshAccessibility()
        {
            if (window.IsVisible) UpdateAccessibility();
        }

        private void UpdateAccessibility()
        {
            string summary = studio.Current.Mode == View.Music && kind == Kind.ScreenStats
                ? studio.Data.MusicSummary : studio.Data.StatsSummary;
            string title = studio.Label(Tile) + (kind == Kind.ScreenStats ? " · " + ModeLabel() : "");
            if (skin != null) summary = skin.Note;
            var face = surface.Child as DependencyObject;
            if (face != null)
            {
                AutomationProperties.SetName(face, title);
                AutomationProperties.SetHelpText(face, summary);
            }
            AutomationProperties.SetName(window, title);
            AutomationProperties.SetHelpText(window, summary);
        }

        private string ModeLabel()
        {
            switch (Mode)
            {
                case View.Bar: return "Top bar";
                case View.Compact: return "Compact";
                case View.Music: return "Music bar";
                default: return "Card";
            }
        }

        private void HoverTick(object sender, EventArgs e)
        {
            if (!Hoverable || !window.IsVisible)
            {
                hover.Stop();
                return;
            }
            IntPtr handle = new WindowInteropHelper(window).Handle;
            RECT rect;
            if (handle == IntPtr.Zero || !GetWindowRect(handle, out rect)) return;
            System.Drawing.Point cursor = Forms.Cursor.Position;
            double pad = pointerInside ? 2 * studio.Dpi : 0;
            bool inside = cursor.X >= rect.Left - pad && cursor.X <= rect.Right + pad &&
                cursor.Y >= rect.Top - pad && cursor.Y <= rect.Bottom + pad;
            // The editor sits in front of the desktop widgets, so the pointer is not on the bar while it is over the studio.
            if (inside && studio.Window.IsVisible && studio.Window.WindowState != WindowState.Minimized)
            {
                RECT editor;
                if (GetWindowRect(new WindowInteropHelper(studio.Window).Handle, out editor) &&
                    cursor.X >= editor.Left && cursor.X <= editor.Right && cursor.Y >= editor.Top && cursor.Y <= editor.Bottom)
                    inside = false;
            }
            if (dragging) inside = false;
            long now = Stopwatch.GetTimestamp();
            bool changed = false;
            if (inside != pointerInside)
            {
                pointerInside = inside;
                if (inside) hoverStarted = now;
                else if (hoverExpanded)
                {
                    hoverExpanded = false;
                    changed = true;
                }
                fadeFrom = alpha;
                fadeStarted = now;
            }
            if (inside && !hoverExpanded && now - hoverStarted >= Stopwatch.Frequency)
            {
                hoverExpanded = true;
                fadeFrom = alpha;
                fadeStarted = now;
                changed = true;
            }

            double target = FadeEnabled && pointerInside && !hoverExpanded ? 0 : 1;
            bool fading = FadeEnabled && Math.Abs(alpha - target) > 0.0001;
            if (fading)
            {
                double seconds = (now - fadeStarted) / (double)Stopwatch.Frequency;
                double duration = target < fadeFrom ? 0.09 : 0.16;
                double t = Math.Max(0, Math.Min(1, seconds / duration));
                double eased = t * t * (3 - 2 * t);
                alpha = fadeFrom + (target - fadeFrom) * eased;
                if (t >= 1) alpha = target;
                window.Opacity = alpha;
            }
            else if (!FadeEnabled)
            {
                alpha = 1;
                window.Opacity = 1;
            }

            if (changed) Update();
            double interval = (FadeEnabled && Math.Abs(alpha - target) > 0.0001) ? 16 : HoverInterval;
            if (Math.Abs(hover.Interval.TotalMilliseconds - interval) > 0.1)
                hover.Interval = TimeSpan.FromMilliseconds(interval);
        }

        internal void Stack()
        {
            if (!window.IsVisible) return;
            // Even a pinned bar must leave the studio's controls reachable while editing.
            bool editing = studio.Window.IsVisible && studio.Window.IsActive && studio.Window.WindowState != WindowState.Minimized;
            window.Topmost = Tile.Pinned && !editing;
            if (window.Topmost) return;
            const uint noMoveSizeOrActivate = 0x0001 | 0x0002 | 0x0010;
            IntPtr after = Tile.Pinned ? new WindowInteropHelper(studio.Window).Handle : new IntPtr(1);
            SetWindowPos(new WindowInteropHelper(window).Handle, after, 0, 0, 0, 0, noMoveSizeOrActivate);
        }

        internal void Highlight()
        {
            bool chosen = studio.IsSelected(Tile);
            miniature.BorderBrush = chosen ? (Brush)Application.Current.FindResource("Accent") : Brushes.Transparent;
            Panel.SetZIndex(miniature, chosen ? 2 : Tile.Pinned ? 1 : 0);
        }

        private void Place()
        {
            Rect area = studio.Area;
            Rect collapsed = Tile.Bounds(area, collapsedSize);
            Rect shown = collapsed;
            if (Hoverable && hoverExpanded && expandedSize.Width > 0)
            {
                double factor = collapsedSize.Width > 0 ? collapsed.Width / collapsedSize.Width : 1;
                double width = Math.Round(expandedSize.Width * factor);
                double height = Math.Round(expandedSize.Height * factor);
                double left = Mode == View.Compact ? collapsed.Left + (collapsed.Width - width) / 2 : collapsed.Left;
                double top = collapsed.Top;
                left = Math.Max(area.Left, Math.Min(left, area.Right - width));
                top = Math.Max(area.Top, Math.Min(top, area.Bottom - height));
                shown = new Rect(Math.Round(left), Math.Round(top), width, height);
            }
            window.Width = shown.Width;
            window.Height = shown.Height;
            window.Left = shown.Left;
            window.Top = shown.Top;
            miniature.Width = collapsed.Width + 6;
            miniature.Height = collapsed.Height + 6;
            Canvas.SetLeft(miniature, collapsed.Left - area.Left - 3);
            Canvas.SetTop(miniature, collapsed.Top - area.Top - 3);
            if (dragging) studio.Guides(collapsed);
            if (kind == Kind.ScreenStats)
            {
                studio.Data.Ignore(shown, studio.Dpi);
                UpdateStyle();
            }
        }

        internal void Nudge(int dx, int dy)
        {
            if (!window.IsVisible || Tile.Locked) return;
            Rect bounds = Tile.Bounds(studio.Area, collapsedSize);
            Tile.Move(studio.Area, bounds.Size, new Point(bounds.Left + dx, bounds.Top + dy), false);
            Place();
            studio.Changed();
        }

        private Point Pointer(MouseEventArgs mouse, bool preview)
        {
            if (preview) return mouse.GetPosition(map);
            Point pixels = window.PointToScreen(mouse.GetPosition(window));
            return new Point(pixels.X / studio.Dpi, pixels.Y / studio.Dpi);
        }

        private void WireDrag(FrameworkElement target, bool preview)
        {
            target.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
            {
                studio.Select(kind, skinId);
                if (Tile.Locked) return;
                start = Pointer(e, preview);
                origin = new Point(window.Left, window.Top);
                dragging = target.CaptureMouse();
                e.Handled = true;
            };
            target.MouseMove += delegate(object sender, MouseEventArgs e)
            {
                if (!dragging || !target.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
                Point point = origin + (Pointer(e, preview) - start);
                bool snap = studio.Snap && (Keyboard.Modifiers & ModifierKeys.Shift) == 0;
                Tile.Move(studio.Area, Tile.Bounds(studio.Area, collapsedSize).Size, point, snap);
                Place();
            };
            target.MouseLeftButtonUp += delegate { if (target.IsMouseCaptured) target.ReleaseMouseCapture(); };
            target.LostMouseCapture += delegate
            {
                if (!dragging) return;
                dragging = false;
                studio.Guides(null);
                studio.Changed();
            };
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr window, int index, int style);
        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr window, out RECT rect);
    }
}
