using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace GhostD
{
    internal sealed class DockEntry
    {
        internal string Key, Title;
        internal DockPin Pin;
        internal OpenApp App;
        internal bool Active;
    }

    internal static class DockArt
    {
        private static readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        internal static readonly FontFamily Symbols = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");

        internal static FrameworkElement ForPin(DockPin pin)
        {
            return pin.Folder ? Symbol("\uE8B7", "#D89531") : ForApp(pin.Target);
        }

        private static FrameworkElement ForApp(string file)
        {
            ImageSource source;
            if (!icons.TryGetValue(file, out source))
            {
                try
                {
                    if (DockPin.Local(file) && System.IO.File.Exists(file))
                    {
                        using (var icon = System.Drawing.Icon.ExtractAssociatedIcon(file))
                        {
                            if (icon != null)
                            {
                                source = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                                source.Freeze();
                            }
                        }
                    }
                }
                catch (Exception) { source = null; }
                if (icons.Count >= 64) icons.Clear();
                icons[file] = source;
            }
            if (source == null) return Symbol("\uECAA", "#506B86");
            var image = new Image { Width = 48, Height = 48, Source = source, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            return image;
        }

        internal static FrameworkElement Icon(DockEntry entry)
        {
            if (entry.Pin != null) return ForPin(entry.Pin);
            if (entry.Key == "running") return ForApp(entry.App.Exe);
            switch (entry.Key)
            {
                case "studio": return new Image { Source = Application.Current.MainWindow.Icon, Width = 48, Height = 48 };
                case "files": return Symbol("\uE8B7", "#357BC5");
                case "apps":
                    var library = (Border)Symbol("", "#7658A4");
                    var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Rows = 3, Margin = new Thickness(8) };
                    for (int i = 0; i < 9; i++)
                        grid.Children.Add(new Border { Margin = new Thickness(1.5), CornerRadius = new CornerRadius(2), Background = Brushes.White });
                    library.Child = grid;
                    return library;
                case "downloads": return Symbol("\uE896", "#18876E");
                case "bin": return Symbol("\uE74D", "#677889");
                default: return Symbol("\uE7F4", "#B66B32");
            }
        }

        private static FrameworkElement Symbol(string glyph, string hex)
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            var top = Color.FromRgb((byte)(color.R * .72 + 71), (byte)(color.G * .72 + 71), (byte)(color.B * .72 + 71));
            return new Border
            {
                Width = 48, Height = 48, CornerRadius = new CornerRadius(12),
                Background = new LinearGradientBrush(top, color, 90), BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(85, 255, 255, 255)),
                Child = new TextBlock { Text = glyph, FontFamily = Symbols, Foreground = Brushes.White,
                    FontSize = 26, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
        }
    }

    internal sealed class DockFace : Canvas
    {
        // The backing plate draws its measured length directly, so zooming never
        // invalidates layout: only transforms, a dot offset and this one drawing change.
        private sealed class DockPlate : FrameworkElement
        {
            internal Brush Surface, Border;
            internal Pen EdgePen;
            internal double Span, Thickness, Radius, Length;
            internal bool Horizontal;

            protected override void OnRender(DrawingContext drawing)
            {
                if (Surface == null || Length <= 0 || Span <= 0) return;
                double start = (Span - Length) / 2;
                Rect rect = Horizontal ? new Rect(start, 0, Length, Thickness) : new Rect(0, start, Thickness, Length);
                double radius = Math.Max(0, Math.Min(Radius, Math.Min(Length, Thickness) / 2));
                drawing.DrawRoundedRectangle(Surface, EdgePen, rect, radius, radius);
            }

            protected override HitTestResult HitTestCore(PointHitTestParameters hit)
            {
                return Contains(hit.HitPoint) ? new PointHitTestResult(this, hit.HitPoint) : null;
            }

            private bool Contains(Point point)
            {
                double start = (Span - Length) / 2;
                if (Horizontal)
                    return point.X >= start && point.X <= start + Length && point.Y >= 0 && point.Y <= Thickness;
                return point.Y >= start && point.Y <= start + Length && point.X >= 0 && point.X <= Thickness;
            }
        }

        private readonly BarOptions options;
        private readonly List<Button> buttons = new List<Button>();
        private readonly List<Ellipse> dots = new List<Ellipse>();
        private readonly List<DockEntry> entries = new List<DockEntry>();
        private readonly List<FrameworkElement> icons = new List<FrameworkElement>();
        private readonly List<ScaleTransform> iconScales = new List<ScaleTransform>();
        private readonly List<TranslateTransform> iconMoves = new List<TranslateTransform>();
        private readonly List<TranslateTransform> dotMoves = new List<TranslateTransform>();
        private readonly DockPlate plate;
        private readonly Brush accent, ink;
        private readonly double[] scales, wanted;
        private readonly double[] restCenters;
        private readonly double size, pitch, span, depth, zoom, restStart, restCenterP, dotCenterP;
        private readonly bool side;
        private readonly int edge;
        private bool animating, lowQuality;
        private long lastFrame;

        internal DockFace(BarOptions options, IList<DockEntry> items, double availableLength,
            Brush surface, Brush ink, Brush accent, Style keyStyle, Action<DockEntry, Button, bool> action)
        {
            this.options = options;
            this.ink = ink;
            this.accent = accent;
            edge = options.Edge;
            side = edge != 0;
            zoom = SystemParameters.ClientAreaAnimation ? options.Zoom / 100.0 - 1 : 0;
            size = Math.Min(options.IconSize, Math.Max(1, availableLength - 30) / (items.Count * 1.21 + zoom * 2.2));
            pitch = size * 1.21;
            span = Math.Ceiling(pitch * items.Count + 26 + size * zoom * 2.2);
            depth = Math.Ceiling(size * (1 + zoom) + 29);
            Width = side ? depth : span;
            Height = side ? span : depth;
            restStart = (span - items.Count * pitch) / 2;
            restCenterP = edge == 1 ? 12 + size / 2 : depth - 12 - size / 2;
            dotCenterP = edge == 1 ? 4 + 2.1 : depth - 4 - 2.1;
            scales = Enumerable.Repeat(1d, items.Count).ToArray();
            wanted = (double[])scales.Clone();
            restCenters = new double[items.Count];

            var edgeBrush = new SolidColorBrush(Color.FromArgb(65, 255, 255, 255));
            edgeBrush.Freeze();
            plate = new DockPlate
            {
                Surface = surface, Border = edgeBrush,
                EdgePen = new Pen(edgeBrush, 1), Span = span, Thickness = size + 20,
                Radius = Math.Min(21, size * .45), Length = items.Count * pitch + 16, Horizontal = !side
            };
            if (side)
            {
                plate.Width = size + 20;
                plate.Height = span;
                SetLeft(plate, edge == 1 ? 0 : depth - (size + 20));
                SetTop(plate, 0);
            }
            else
            {
                plate.Width = span;
                plate.Height = size + 20;
                SetLeft(plate, 0);
                SetTop(plate, depth - (size + 20));
            }
            Children.Add(plate);

            for (int index = 0; index < items.Count; index++)
            {
                var entry = items[index];
                entries.Add(entry);
                var icon = DockArt.Icon(entry);
                icons.Add(icon);
                var viewbox = new Viewbox { Child = icon };
                var scale = new ScaleTransform(1, 1);
                var move = new TranslateTransform();
                var bounce = new TranslateTransform();
                var button = new Button
                {
                    Style = keyStyle, Padding = new Thickness(0), ToolTip = entry.Title,
                    Width = size, Height = size,
                    RenderTransformOrigin = new Point(0.5, 0.5),
                    RenderTransform = new TransformGroup { Children = { scale, move, bounce } },
                    Content = viewbox
                };
                ToolTipService.SetInitialShowDelay(button, 280);
                AutomationProperties.SetName(button, entry.Title);
                AutomationProperties.SetAutomationId(button, "DockItem" + index);
                if (action != null)
                {
                    var captured = entry;
                    button.Click += delegate { action(captured, button, false); };
                    button.MouseRightButtonUp += delegate(object sender, MouseButtonEventArgs e)
                    {
                        e.Handled = true;
                        action(captured, button, true);
                    };
                }
                double along = restStart + pitch / 2 + index * pitch;
                restCenters[index] = along;
                if (side)
                {
                    SetLeft(button, restCenterP - size / 2);
                    SetTop(button, along - size / 2);
                }
                else
                {
                    SetLeft(button, along - size / 2);
                    SetTop(button, restCenterP - size / 2);
                }
                buttons.Add(button);
                iconScales.Add(scale);
                iconMoves.Add(move);
                Children.Add(button);

                bool hasDot = options.Dots && (entry.App != null || entry.Key == "studio");
                var dot = new Ellipse
                {
                    Width = 4.2, Height = 4.2, Fill = entry.Active ? accent : ink,
                    IsHitTestVisible = false, Visibility = hasDot ? Visibility.Visible : Visibility.Collapsed
                };
                var moveDot = new TranslateTransform();
                if (side)
                {
                    SetLeft(dot, dotCenterP - 2.1);
                    SetTop(dot, along - 2.1);
                }
                else
                {
                    SetLeft(dot, along - 2.1);
                    SetTop(dot, dotCenterP - 2.1);
                }
                dot.RenderTransform = moveDot;
                dots.Add(dot);
                dotMoves.Add(moveDot);
                Children.Add(dot);
            }
            MouseMove += Follow;
            MouseLeave += delegate { ResetWave(); };
            Unloaded += delegate { Stop(); };
            IsVisibleChanged += delegate { if (!IsVisible) ResetInstant(); };
        }

        private void Follow(object sender, MouseEventArgs e)
        {
            var p = e.GetPosition(this);
            ZoomAt(side ? p.Y : p.X);
        }

        internal void ZoomAt(double position)
        {
            if (zoom <= 0) return;
            // Hit positions stay on the resting grid even as the plate grows.
            double focus = (position - span / 2) / pitch + (buttons.Count - 1) / 2.0;
            bool different = false;
            for (int i = 0; i < wanted.Length; i++)
            {
                double d = Math.Abs(focus - i);
                double next = 1 + (d < 2 ? zoom * .5 * (1 + Math.Cos(Math.PI * d / 2)) : 0);
                if (Math.Abs(next - wanted[i]) > 0.0001) different = true;
                wanted[i] = next;
            }
            if (different || animating) StartAnimation();
        }

        private void ResetWave()
        {
            bool changed = false;
            for (int i = 0; i < wanted.Length; i++)
            {
                if (wanted[i] != 1) { wanted[i] = 1; changed = true; }
                if (Math.Abs(scales[i] - 1) > 0.0001) changed = true;
            }
            if (zoom > 0 && changed) StartAnimation();
        }

        private void ResetInstant()
        {
            for (int i = 0; i < wanted.Length; i++) { wanted[i] = 1; scales[i] = 1; }
            ApplyLayout();
            Stop();
        }

        private void StartAnimation()
        {
            if (animating) return;
            animating = true;
            lastFrame = Stopwatch.GetTimestamp();
            SetFastQuality(true);
            CompositionTarget.Rendering += OnRendering;
        }

        private void OnRendering(object sender, EventArgs e)
        {
            long now = Stopwatch.GetTimestamp();
            double seconds = (now - lastFrame) / (double)Stopwatch.Frequency;
            lastFrame = now;
            if (seconds < 0.004) seconds = 0.004;
            if (seconds > 0.05) seconds = 0.05;
            double blend = 1 - Math.Exp(-seconds / 0.036);
            bool moving = false;
            for (int i = 0; i < scales.Length; i++)
            {
                double delta = wanted[i] - scales[i];
                if (Math.Abs(delta) < .003) scales[i] = wanted[i];
                else { scales[i] += delta * blend; moving = true; }
            }
            ApplyLayout();
            if (!moving) Stop();
        }

        private void SetFastQuality(bool fast)
        {
            if (fast == lowQuality) return;
            lowQuality = fast;
            var mode = fast ? BitmapScalingMode.Linear : BitmapScalingMode.HighQuality;
            for (int i = 0; i < icons.Count; i++)
                RenderOptions.SetBitmapScalingMode(icons[i], mode);
        }

        private void ApplyLayout()
        {
            double growth = 0;
            for (int i = 0; i < scales.Length; i++) growth += scales[i] - 1;
            double length = buttons.Count * pitch + size * growth;
            plate.Length = length + 16;
            plate.InvalidateVisual();

            double cursor = (span - length) / 2;
            double perpendicular = edge == 1 ? 1 : -1;
            for (int i = 0; i < buttons.Count; i++)
            {
                double scale = scales[i];
                double icon = scale * size;
                double slot = pitch + icon - size;
                double center = cursor + slot / 2;
                double along = center - restCenters[i];
                double across = perpendicular * (scale - 1) * size / 2;
                iconScales[i].ScaleX = scale;
                iconScales[i].ScaleY = scale;
                if (side)
                {
                    iconMoves[i].X = across;
                    iconMoves[i].Y = along;
                    dotMoves[i].X = 0;
                    dotMoves[i].Y = along;
                }
                else
                {
                    iconMoves[i].X = along;
                    iconMoves[i].Y = across;
                    dotMoves[i].X = along;
                    dotMoves[i].Y = 0;
                }
                cursor += slot;
            }
        }

        internal void UpdateActive(IntPtr front)
        {
            for (int i = 0; i < entries.Count && i < dots.Count; i++)
            {
                bool active = entries[i].App != null && entries[i].App.Handle == front;
                if (entries[i].Active == active) continue;
                entries[i].Active = active;
                dots[i].Fill = active ? accent : ink;
            }
        }

        internal static void Bounce(Button button, int edge)
        {
            if (!SystemParameters.ClientAreaAnimation) return;
            TranslateTransform target = null;
            var group = button.RenderTransform as TransformGroup;
            if (group != null && group.Children.Count > 0)
                target = group.Children[group.Children.Count - 1] as TranslateTransform;
            if (target == null) target = button.RenderTransform as TranslateTransform;
            if (target == null) return;
            var wave = new DoubleAnimation(0, edge == 1 ? 8 : -8, TimeSpan.FromMilliseconds(105)) { AutoReverse = true, FillBehavior = FillBehavior.Stop };
            target.BeginAnimation(edge == 0 ? TranslateTransform.YProperty : TranslateTransform.XProperty, wave);
        }

        internal void Stop()
        {
            if (!animating) return;
            animating = false;
            CompositionTarget.Rendering -= OnRendering;
            SetFastQuality(false);
        }
    }
}
