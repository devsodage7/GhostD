using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Ellipse = System.Windows.Shapes.Ellipse;
using Gdi = System.Drawing;
using GdiImage = System.Drawing.Imaging;

namespace GhostD
{
    internal sealed class WallpaperView : IDisposable
    {
        internal readonly Grid Root = new Grid { Background = Brushes.Black, ClipToBounds = true };
        internal readonly WallpaperItem Item;
        internal bool Ready { get; private set; }
        internal string Error { get; private set; }
        private readonly Image image = new Image();
        private readonly int decodeWidth;
        private MediaPlayer video;
        private GifLoop gif;
        private WallpaperWeb web;
        private WallpaperProgram program;
        private readonly string programApproval;
        private DispatcherTimer motion;
        private DispatcherTimer webFallback;
        private Ellipse light;
        private double phase;
        private bool paused = true, disposed, opened;
        private int volume;

        internal WallpaperView(WallpaperItem item, WallpaperFit fit, int width, string programApproval = null)
        {
            Item = item;
            this.programApproval = programApproval;
            decodeWidth = Math.Max(240, Math.Min(3840, width));
            SetFit(fit);
        }

        internal void Open()
        {
            if (opened) return;
            opened = true;
            try
            {
                if (Item.Kind == WallpaperKind.Scene) OpenScene();
                else if (Item.Kind == WallpaperKind.Program)
                {
                    if (programApproval == null) throw new InvalidOperationException("Choose Apply and approve this app to run it.");
                    program = new WallpaperProgram(Item.Source, programApproval, Failed);
                    Root.Children.Add(program);
                    Loaded();
                }
                else if (Item.Kind == WallpaperKind.Video && VideoChoice.PreferBrowser(Item.Source))
                    OpenWeb(true);
                else if (Item.Kind == WallpaperKind.Web || Item.Kind == WallpaperKind.Link || Item.Kind == WallpaperKind.Shader ||
                    (Item.Kind == WallpaperKind.Video && BrowserVideo(Item.Source)))
                    OpenWeb(false);
                else if (Item.Kind == WallpaperKind.Video) OpenVideo();
                else
                {
                    Root.Children.Add(image);
                    if (Item.Kind == WallpaperKind.Gif) gif = new GifLoop(Item.Source, decodeWidth, image);
                    else
                    {
                        var bitmap = new BitmapImage();
                        using (var stream = new FileStream(Item.Source, FileMode.Open, FileAccess.Read, FileShare.Read))
                        {
                            bitmap.BeginInit();
                            bitmap.StreamSource = stream;
                            bitmap.CacheOption = BitmapCacheOption.OnLoad;
                            bitmap.DecodePixelWidth = decodeWidth;
                            bitmap.EndInit();
                        }
                        bitmap.Freeze();
                        image.Source = bitmap;
                    }
                    Loaded();
                }
            }
            catch (Exception error) { Failed(error.GetBaseException().Message); }
        }

        private static bool BrowserVideo(string path)
        {
            string extension = Path.GetExtension(path);
            return String.Equals(extension, ".webm", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(extension, ".mkv", StringComparison.OrdinalIgnoreCase);
        }

        private void OpenScene()
        {
            var art = (DrawingBrush)Ridgeline.Draw();
            image.Source = new DrawingImage(art.Drawing);
            Root.Children.Add(image);
            light = new Ellipse
            {
                Fill = new RadialGradientBrush(Color.FromArgb(72, 255, 185, 117), Colors.Transparent),
                IsHitTestVisible = false
            };
            Root.Children.Add(light);
            motion = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(50) };
            motion.Tick += delegate
            {
                phase += .025;
                light.Opacity = .46 + Math.Sin(phase) * .24;
                light.RenderTransform = new TranslateTransform(-Root.ActualWidth * .08 + Math.Sin(phase * .41) * 24,
                    -Root.ActualHeight * .12);
            };
            Loaded();
        }

        private void OpenVideo()
        {
            video = new MediaPlayer { Volume = 0, ScrubbingEnabled = true };
            Root.Children.Add(image);
            video.MediaFailed += delegate(object sender, ExceptionEventArgs e)
            {
                Failed(e.ErrorException == null ? "Windows could not decode this video." : e.ErrorException.Message);
            };
            video.MediaOpened += delegate
            {
                if (disposed) return;
                if (video.NaturalVideoWidth == 0 || video.NaturalVideoHeight == 0)
                {
                    Failed("This file does not contain a supported video track.");
                    return;
                }
                image.Source = new DrawingImage(new VideoDrawing
                {
                    Player = video, Rect = new Rect(0, 0, video.NaturalVideoWidth, video.NaturalVideoHeight)
                });
                Loaded();
            };
            video.MediaEnded += delegate
            {
                if (disposed || paused) return;
                video.Position = TimeSpan.Zero;
                video.Play();
            };
            video.Open(new Uri(Item.Source));
        }

        private void OpenWeb(bool allowNativeFallback)
        {
            WallpaperWeb viewer = null;
            Action<string> onFailed = Failed;
            Action onReady = Loaded;
            if (allowNativeFallback)
            {
                onReady = delegate
                {
                    StopWebFallback();
                    Loaded();
                };
                onFailed = QueueFallback;
            }
            viewer = new WallpaperWeb(Item, onReady, onFailed);
            web = viewer;
            Root.Children.Add(viewer.Control);
            if (allowNativeFallback)
            {
                webFallback = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
                webFallback.Tick += delegate
                {
                    StopWebFallback();
                    FallbackVideo(viewer);
                };
                webFallback.Start();
            }
            viewer.Open();
            viewer.Fit(image.Stretch);
        }

        // The failed callback can fire inside a WebView2 event. Queue the swap
        // so the browser control is disposed after that callback has returned.
        private void QueueFallback(string problem)
        {
            WallpaperWeb viewer = web;
            if (disposed || viewer == null) return;
            try
            {
                Root.Dispatcher.BeginInvoke(new Action(delegate { FallbackVideo(viewer); }));
            }
            catch (InvalidOperationException) { }
        }

        private void StopWebFallback()
        {
            if (webFallback == null) return;
            webFallback.Stop();
            webFallback = null;
        }

        private void FallbackVideo(WallpaperWeb failedPlayer)
        {
            StopWebFallback();
            if (disposed || web != failedPlayer) return;
            if (Ready)
            {
                Failed("The web video renderer stopped.");
                return;
            }
            web = null;
            Root.Children.Remove(failedPlayer.Control);
            failedPlayer.Dispose();
            try { OpenVideo(); }
            catch (Exception error) { Failed(error.GetBaseException().Message); }
        }

        private void Loaded()
        {
            if (disposed) return;
            Ready = true;
            ApplyPlayback();
        }

        private void Failed(string problem)
        {
            if (!disposed && Error == null) Error = problem;
        }

        internal void Playback(bool pause, int level)
        {
            if (paused == pause && volume == level) return;
            paused = pause;
            volume = level;
            if (Ready) ApplyPlayback();
        }

        private void ApplyPlayback()
        {
            if (video != null)
            {
                video.Volume = paused ? 0 : volume / 100.0;
                if (paused) video.Pause(); else video.Play();
            }
            if (gif != null) gif.Pause(paused);
            if (web != null) web.Playback(paused, volume);
            if (program != null) program.Play(!paused);
            if (motion != null) motion.IsEnabled = !paused;
        }

        internal void SetFit(WallpaperFit fit)
        {
            var stretch = fit == WallpaperFit.Fit ? Stretch.Uniform : fit == WallpaperFit.Stretch ? Stretch.Fill : Stretch.UniformToFill;
            if (image.Stretch == stretch) return;
            image.Stretch = stretch;
            if (web != null) web.Fit(stretch);
        }

        internal bool Seek(int percent)
        {
            if (!Ready) return false;
            if (web != null && Item.Kind == WallpaperKind.Video)
            {
                web.Seek(percent);
                return true;
            }
            if (video == null || !video.NaturalDuration.HasTimeSpan) return false;
            video.Position = TimeSpan.FromTicks((long)(video.NaturalDuration.TimeSpan.Ticks * (percent / 100d)));
            return true;
        }

        internal void Readings(Readout readings, float audio)
        {
            if (!paused && Ready && web != null) web.Readings(readings, audio);
        }

        internal void Pointer(double x, double y, bool down)
        {
            if (!paused && Ready && web != null) web.Pointer(x, y, down);
        }

        internal async Task Capture(string path)
        {
            if (!Ready || disposed) throw new InvalidOperationException("Wait for the wallpaper to finish loading.");
            if (program != null) throw new InvalidOperationException("Frame capture is unavailable for application wallpapers.");
            using (var bytes = new MemoryStream())
            {
                if (web != null) await web.Capture(bytes);
                else
                {
                    if (Root.ActualWidth <= 0 || Root.ActualHeight <= 0)
                        throw new InvalidOperationException("The wallpaper surface has no size.");
                    var bitmap = new RenderTargetBitmap((int)Math.Ceiling(Root.ActualWidth),
                        (int)Math.Ceiling(Root.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(Root);
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(bitmap));
                    png.Save(bytes);
                }
                var target = WallpaperLibrary.LocalPath(path);
                using (var file = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    bytes.WriteTo(file);
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            StopWebFallback();
            if (motion != null) motion.Stop();
            if (video != null) video.Close();
            if (gif != null) gif.Dispose();
            if (web != null) web.Dispose();
            if (program != null) program.Dispose();
            image.Source = null;
            Root.Children.Clear();
        }
    }

    internal sealed class GifLoop : IDisposable
    {
        private readonly Stream stream;
        private readonly Gdi.Image frames;
        private readonly Gdi.Bitmap paint;
        private readonly Gdi.Graphics graphics;
        private readonly WriteableBitmap pixels;
        private readonly DispatcherTimer clock;
        private readonly int[] delays;
        private int frame;

        internal GifLoop(string path, int width, Image image)
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            try
            {
                frames = Gdi.Image.FromStream(stream, false, true);
                int count = frames.GetFrameCount(GdiImage.FrameDimension.Time);
                if (count < 1 || count > 20000 || (long)frames.Width * frames.Height > 16000000)
                    throw new InvalidDataException("This GIF exceeds the wallpaper decoder limits.");
                delays = new int[count];
                byte[] metadata;
                try { metadata = frames.GetPropertyItem(0x5100).Value; }
                catch (ArgumentException) { metadata = new byte[0]; }
                for (int i = 0; i < count; ++i)
                {
                    int delay = i * 4 + 4 <= metadata.Length ? BitConverter.ToInt32(metadata, i * 4) : 10;
                    delays[i] = delay <= 1 ? 100 : Math.Min(6000, delay) * 10;
                }
                double scale = Math.Min(1, Math.Min(Math.Min(width, 1920) / (double)frames.Width, 1080d / frames.Height));
                int w = Math.Max(1, (int)Math.Round(frames.Width * scale));
                int h = Math.Max(1, (int)Math.Round(frames.Height * scale));
                paint = new Gdi.Bitmap(w, h, GdiImage.PixelFormat.Format32bppPArgb);
                graphics = Gdi.Graphics.FromImage(paint);
                graphics.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                pixels = new WriteableBitmap(w, h, 96, 96, PixelFormats.Pbgra32, null);
                PaintFrame();
                image.Source = pixels;
                clock = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(delays[0]) };
                clock.Tick += delegate
                {
                    frame = (frame + 1) % delays.Length;
                    try { PaintFrame(); }
                    catch (ExternalException) { clock.Stop(); return; }
                    clock.Interval = TimeSpan.FromMilliseconds(delays[frame]);
                };
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private void PaintFrame()
        {
            frames.SelectActiveFrame(GdiImage.FrameDimension.Time, frame);
            graphics.DrawImage(frames, 0, 0, paint.Width, paint.Height);
            var rect = new Gdi.Rectangle(0, 0, paint.Width, paint.Height);
            var bits = paint.LockBits(rect, GdiImage.ImageLockMode.ReadOnly, paint.PixelFormat);
            try
            {
                pixels.WritePixels(new Int32Rect(0, 0, rect.Width, rect.Height), bits.Scan0, bits.Stride * rect.Height, bits.Stride);
            }
            finally { paint.UnlockBits(bits); }
        }

        internal void Pause(bool paused)
        {
            if (delays.Length > 1) clock.IsEnabled = !paused;
        }

        public void Dispose()
        {
            if (clock != null) clock.Stop();
            if (graphics != null) graphics.Dispose();
            if (paint != null) paint.Dispose();
            if (frames != null) frames.Dispose();
            stream.Dispose();
        }
    }
}
