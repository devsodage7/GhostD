using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path = System.IO.Path;

namespace GhostD
{
    internal sealed class SkinView : IDisposable
    {
        internal readonly Canvas Root = new Canvas { ClipToBounds = true };
        private readonly SkinConfig config;
        private readonly SkinReadings values;
        private readonly Readout data;
        private readonly List<Action> refresh = new List<Action>();
        private readonly List<Action<double>> bands = new List<Action<double>>();
        private readonly double[] history = new double[24];
        private readonly Dictionary<string, BitmapSource> pictures = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, FontFamily> fonts = new Dictionary<string, FontFamily>(StringComparer.OrdinalIgnoreCase);
        private string fontFolder;
        private Rect previous;
        private double width, height;
        private int objects;
        private long pixels;
        internal bool Audio { get { return bands.Count > 0; } }
        internal bool Music { get { return config.Music; } }
        internal bool Hardware { get { return config.Hardware; } }
        internal bool Limited { get { return config.Limited || Audio; } }
        internal string Note
        {
            get
            {
                if (Audio) return "Audio reacts to output volume. Original frequency plugins and Lua are off.";
                if (Limited) return "Partial support. Some meters or resources are unavailable.";
                return "Keep the original skin file in place. Scripts and plugin DLLs are off.";
            }
        }

        internal SkinView(SkinConfig config, Readout data)
        {
            this.config = config;
            this.data = data;
            values = new SkinReadings(config, data);
            try
            {
                LoadFonts();
                width = config.General.Number("SkinWidth");
                height = config.General.Number("SkinHeight");
                if (config.General.Number("BackgroundMode") == 2)
                    Root.Background = Paint(config.General.Get("SolidColor"), Brushes.Transparent);
                foreach (var meter in config.Meters) Add(meter);
                if (objects == 0 || width <= 0 || height <= 0)
                    throw new InvalidDataException("This skin has no displayable content.");
                if (width > 8192 || height > 8192 || width * height > 16000000)
                    throw new InvalidDataException("This skin is too large for the desktop.");
                Root.Width = Math.Ceiling(width);
                Root.Height = Math.Ceiling(height);
                config.Assets.Clear();
            }
            catch { Dispose(); throw; }
        }

        internal void Tick()
        {
            values.Begin();
            foreach (var update in refresh) update();
        }

        // Use recent endpoint peaks for visualizers, without loading a third-party audio DLL.
        internal void Pulse(float peak)
        {
            for (int i = history.Length - 1; i > 0; i--) history[i] = history[i - 1];
            history[0] = Math.Max(history[0] * .8, Math.Min(1, Math.Sqrt(Math.Max(0, peak))));
            if (history[0] < .001) history[0] = 0;
            for (int i = 0; i < bands.Count; i++)
                bands[i](history[Math.Min(i, bands.Count - 1 - i) * history.Length / Math.Max(1, bands.Count / 2 + 1)]);
        }

        private void LoadFonts()
        {
            foreach (var pair in config.Assets.Where(p => p.Value != null && p.Key.StartsWith("@Resources/Fonts/")).Take(8))
            {
                string ext = Path.GetExtension(pair.Key).ToLowerInvariant();
                if (ext != ".otf" && ext != ".ttf") continue;
                if (fontFolder == null)
                {
                    fontFolder = Path.Combine(Path.GetTempPath(), "GhostDFonts-" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(fontFolder);
                }
                string file = Path.Combine(fontFolder, Guid.NewGuid().ToString("N") + ext);
                File.WriteAllBytes(file, pair.Value);
                try
                {
                    var family = Fonts.GetFontFamilies(new Uri(file)).FirstOrDefault();
                    if (family != null) fonts[Path.GetFileNameWithoutExtension(pair.Key)] = family;
                }
                catch (FileFormatException) { config.Limited = true; }
            }
        }

        private static double Coordinate(string raw, double start, double end)
        {
            bool relative = raw.EndsWith("r", StringComparison.Ordinal) || raw.EndsWith("R", StringComparison.Ordinal);
            if (!relative) return SkinMath.Read(raw);
            return (raw[raw.Length - 1] == 'r' ? start : end) + SkinMath.Read(raw.Substring(0, raw.Length - 1));
        }

        private static double Size(double n) { return Math.Max(0, Math.Min(8192, n)); }

        private void Add(SkinOptions m)
        {
            double x = Coordinate(m.Get("X"), previous.Left, previous.Right);
            double y = Coordinate(m.Get("Y"), previous.Top, previous.Bottom);
            double w = Size(m.Number("W")), h = Size(m.Number("H"));
            var box = new Canvas();
            string kind = m.Get("Meter");
            if (m.ContainsKey("SolidColor")) box.Background = Paint(m.Get("SolidColor"), Brushes.Transparent);
            if (kind == "string")
            {
                var text = Text(m);
                box.Children.Add(text);
                string align = m.Get("StringAlign").ToLowerInvariant();
                bool center = align.StartsWith("center"), right = align.StartsWith("right");
                if (w == 0 && x > 0 && (center || right)) w = Size(x * (center ? 2 : 1));
                if (w > 0)
                {
                    text.Width = w;
                    text.TextTrimming = TextTrimming.CharacterEllipsis;
                    text.TextAlignment = center ? TextAlignment.Center : right ? TextAlignment.Right : TextAlignment.Left;
                }
                text.Measure(new Size(w > 0 ? w : 8192, 8192));
                if (w == 0) w = Math.Ceiling(text.DesiredSize.Width + text.FontSize);
                if (h == 0) h = Math.Ceiling(text.DesiredSize.Height + 1);
                x -= center ? w / 2 : right ? w : 0;
                if (align.EndsWith("bottom")) y -= h;
                else if (align.EndsWith("center") && align.Length > 6) y -= h / 2;
            }
            else if (kind == "image" && m.ContainsKey("ImageName"))
            {
                var picture = Picture(m);
                if (picture != null)
                {
                    double aspect = picture.Source.Width / Math.Max(1, picture.Source.Height);
                    if (config.Audio && m.ContainsKey("MaskImageName") && config.Variables.Number("Radius") > 0)
                    {
                        w = h = Size(2 * config.Variables.Number("Radius"));
                        x = (width - w) / 2;
                        y = (height - h) / 2;
                        picture.Clip = new EllipseGeometry(new Rect(0, 0, w, h));
                    }
                    if (w <= 0) w = Size(h > 0 ? h * aspect : picture.Source.Width);
                    if (h <= 0) h = Size(w / aspect);
                    picture.Width = w;
                    picture.Height = h;
                    box.Children.Add(picture);
                    string action = m.Get("MediaButton");
                    if (Music && (action == "previous" || action == "playpause" || action == "next"))
                    {
                        picture.Cursor = Cursors.Hand;
                        picture.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) { e.Handled = true; };
                        picture.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e)
                        {
                            e.Handled = true;
                            data.Act(action == "playpause" ? "toggle" : action);
                        };
                    }
                }
                else config.Limited = true;
            }
            else if (kind == "bar")
            {
                if (w == 0) w = 100;
                if (h == 0) h = 8;
                AddBar(box, m, w, h);
            }
            else if (kind == "shape")
            {
                for (int i = 1; i <= 64; i++)
                {
                    string spec = m.Get(i == 1 ? "Shape" : "Shape" + i);
                    if (spec == "") break;
                    AddShape(box, spec, ref w, ref h);
                }
            }
            if (w <= 0 || h <= 0) return;
            if (Math.Abs(x) > 16384 || Math.Abs(y) > 16384) throw new InvalidDataException("Invalid meter position.");
            previous = new Rect(x, y, w, h);
            width = Math.Max(width, previous.Right);
            height = Math.Max(height, previous.Bottom);
            if (box.Children.Count == 0 && box.Background == null) return;
            box.Width = w;
            box.Height = h;
            Canvas.SetLeft(box, x);
            Canvas.SetTop(box, y);
            if (m.ContainsKey("TransformationMatrix"))
            {
                var a = m.Get("TransformationMatrix").Split(';').Take(6).Select(v => SkinMath.Read(v)).ToArray();
                if (a.Length == 6 && a.Take(4).All(v => Math.Abs(v) <= 8) && a.Skip(4).All(v => Math.Abs(v) <= 8192))
                    box.RenderTransform = new MatrixTransform(a[0], a[1], a[2], a[3],
                        a[4] + x * (a[0] - 1) + y * a[2], a[5] + x * a[1] + y * (a[3] - 1));
            }
            Root.Children.Add(box);
            objects += box.Children.Count + 1;
            if (objects > 1100) throw new InvalidDataException("Too many drawing elements.");
        }

        private TextBlock Text(SkinOptions m)
        {
            string face = m.Get("FontFace", "Segoe UI");
            FontFamily font;
            if (!fonts.TryGetValue(face, out font))
                font = face.Length > 0 && face.Length <= 80 && face.All(c => Char.IsLetterOrDigit(c) || c == ' ' || c == '-')
                    ? new FontFamily(face) : SystemFonts.MessageFontFamily;
            string style = m.Get("StringStyle").ToLowerInvariant();
            var text = new TextBlock
            {
                FontFamily = font, FontSize = Math.Max(4, Math.Min(300, m.Number("FontSize", 10) * 4 / 3)),
                FontWeight = style.Contains("bold") ? FontWeights.Bold : FontWeights.Normal,
                FontStyle = style.Contains("italic") ? FontStyles.Italic : FontStyles.Normal,
                Foreground = Paint(m.Get("FontColor"), Brushes.White)
            };
            Action update = delegate
            {
                string value = values.Text(m);
                if (text.Text != value) text.Text = value;
            };
            update();
            if (m.ContainsKey("MeasureName") || m.Get("Text").Contains("[")) refresh.Add(update);
            return text;
        }

        private BitmapSource Bitmap(string name)
        {
            BitmapSource picture;
            if (pictures.TryGetValue(name, out picture)) return picture;
            byte[] bytes;
            if (!config.Assets.TryGetValue(name, out bytes) || bytes == null) return null;
            using (var input = new MemoryStream(bytes))
            {
                var decoder = BitmapDecoder.Create(input, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnDemand);
                var frame = decoder.Frames[0];
                pixels += (long)frame.PixelWidth * frame.PixelHeight;
                if (frame.PixelWidth > 4096 || frame.PixelHeight > 4096 || pixels > 8000000)
                    throw new InvalidDataException("The skin's images are too large.");
                picture = new CachedBitmap(frame, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                picture.Freeze();
                pictures.Add(name, picture);
                return picture;
            }
        }

        private Image Picture(SkinOptions m)
        {
            string name = m.Get("ImageName");
            var image = new Image { Stretch = m.Number("PreserveAspectRatio") == 1 ? Stretch.Uniform : Stretch.Fill };
            if (Music && name.StartsWith("["))
            {
                var play = Bitmap("@Resources/Play.png");
                var pause = Bitmap("@Resources/Pause.png");
                if (play == null || pause == null) return null;
                Action show = delegate { image.Source = data.IsPlaying ? pause : play; };
                show();
                refresh.Add(show);
            }
            else image.Source = Bitmap(name);
            return image.Source == null ? null : image;
        }

        private void AddBar(Canvas box, SkinOptions m, double w, double h)
        {
            bool horizontal = m.Get("BarOrientation").Equals("Horizontal", StringComparison.OrdinalIgnoreCase);
            bool flip = m.Number("Flip") == 1;
            var bar = new Rectangle { Fill = Paint(m.Get("BarColor"), Brushes.White), Width = w, Height = h };
            box.Children.Add(bar);
            Action<double> set = delegate(double n)
            {
                if (horizontal)
                {
                    bar.Width = w * n;
                    if (flip) Canvas.SetLeft(bar, w - bar.Width);
                }
                else
                {
                    bar.Height = h * n;
                    if (!flip) Canvas.SetTop(bar, h - bar.Height);
                }
            };
            SkinOptions measure;
            string name = m.Get("MeasureName");
            if (config.Audio && config.Measures.TryGetValue(name, out measure) &&
                (measure.Get("Measure").StartsWith("audiolevel") || measure.Get("Measure") == "calc"))
            {
                bands.Add(set);
                set(0);
            }
            else
            {
                Action update = delegate { set(values.Fraction(name)); };
                update();
                refresh.Add(update);
            }
        }

        private void AddShape(Canvas box, string spec, ref double w, ref double h)
        {
            var parts = spec.Split('|');
            int split = parts[0].IndexOf(' ');
            if (split <= 0) return;
            var kind = parts[0].Substring(0, split).ToLowerInvariant();
            var args = parts[0].Substring(split + 1).Split(',');
            if (args.Length < (kind == "ellipse" ? 3 : 4)) { config.Limited = true; return; }
            Shape shape;
            if (kind == "rectangle") shape = new Rectangle();
            else if (kind == "ellipse") shape = new Ellipse();
            else if (kind == "line") shape = new Line();
            else { config.Limited = true; return; }
            shape.Fill = Brushes.White;
            shape.Stroke = Brushes.Black;
            foreach (string part in parts.Skip(1))
            {
                string term = part.Trim();
                if (term.StartsWith("Fill Color ", StringComparison.OrdinalIgnoreCase)) shape.Fill = Paint(term.Substring(11), Brushes.White);
                if (term.StartsWith("Stroke Color ", StringComparison.OrdinalIgnoreCase)) shape.Stroke = Paint(term.Substring(13), Brushes.Black);
                if (term.StartsWith("StrokeWidth ", StringComparison.OrdinalIgnoreCase))
                    shape.StrokeThickness = Math.Min(64, Size(SkinMath.Read(term.Substring(12))));
            }
            double right = 0, bottom = 0;
            Action update = delegate
            {
                double x = values.Evaluate(args[0]), y = values.Evaluate(args[1]);
                double a = values.Evaluate(args[2]), b = args.Length > 3 ? values.Evaluate(args[3]) : a;
                if (kind == "line")
                {
                    var line = (Line)shape;
                    line.X1 = x; line.Y1 = y; line.X2 = a; line.Y2 = b;
                    right = Math.Max(x, a) + 1; bottom = Math.Max(y, b) + 1;
                    return;
                }
                if (kind == "ellipse") { x -= a; y -= b; a *= 2; b *= 2; }
                else if (args.Length > 4)
                {
                    var rect = (Rectangle)shape;
                    rect.RadiusX = rect.RadiusY = Size(values.Evaluate(args[4]));
                }
                Canvas.SetLeft(shape, x);
                Canvas.SetTop(shape, y);
                shape.Width = Size(a); shape.Height = Size(b);
                right = x + shape.Width; bottom = y + shape.Height;
            };
            update();
            if (spec.Contains("[")) refresh.Add(update);
            w = Math.Max(w, right);
            h = Math.Max(h, bottom);
            box.Children.Add(shape);
        }

        private static Brush Paint(string raw, Brush fallback)
        {
            string text = raw.Split(';')[0].Trim().TrimStart('#');
            Color color;
            if (text.Contains(","))
            {
                var rgba = text.Split(',').Take(4).Select(n => (byte)Math.Min(255, Size(Math.Round(SkinMath.Read(n))))).ToArray();
                if (rgba.Length < 3) return fallback;
                color = Color.FromArgb(rgba.Length == 4 ? rgba[3] : (byte)255, rgba[0], rgba[1], rgba[2]);
            }
            else
            {
                if ((text.Length != 6 && text.Length != 8) || !text.All(Uri.IsHexDigit)) return fallback;
                color = (Color)ColorConverter.ConvertFromString("#" + (text.Length == 8 ? text.Substring(6) : "") + text.Substring(0, 6));
            }
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        public void Dispose()
        {
            if (fontFolder == null) return;
            try { Directory.Delete(fontFolder, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            fontFolder = null;
        }
    }
}
