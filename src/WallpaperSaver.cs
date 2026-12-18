using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace GhostD
{
    internal sealed class WallpaperSaver : IDisposable
    {
        private sealed class ScreenView
        {
            internal Window Window;
            internal WallpaperView Content;
            internal int Width;
        }

        private readonly List<WallpaperTarget> targets;
        private readonly List<ScreenView> views = new List<ScreenView>();
        private readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        private readonly WallpaperFit fit;
        private readonly Action closed;
        private uint input;
        private bool disposed;

        internal WallpaperSaver(IEnumerable<WallpaperTarget> targets, WallpaperFit fit, Action closed)
        {
            this.targets = targets.ToList();
            this.fit = fit;
            this.closed = closed;
            timer.Tick += Tick;
        }

        internal void Show()
        {
            try
            {
                foreach (var target in targets)
                {
                    var content = MakeView(target.Item, target.Bounds.Width);
                    var window = new Window
                    {
                        Title = "GhostD screen saver", Content = content.Root, Background = Brushes.Black,
                        WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
                        ShowInTaskbar = false, Topmost = true, ShowActivated = false,
                        WindowStartupLocation = WindowStartupLocation.Manual, Left = 0, Top = 0,
                        Width = 1, Height = 1, Cursor = System.Windows.Input.Cursors.None
                    };
                    window.PreviewKeyDown += delegate { Dispose(); };
                    window.PreviewMouseDown += delegate { Dispose(); };
                    window.Closed += delegate { if (!disposed) Dispose(); };
                    views.Add(new ScreenView { Window = window, Content = content, Width = target.Bounds.Width });
                    window.Show();
                    SetWindowPos(new WindowInteropHelper(window).Handle, new IntPtr(-1), target.Bounds.Left, target.Bounds.Top,
                        target.Bounds.Width, target.Bounds.Height, 0x0010);
                    content.Open();
                }
                input = WallpaperForeground.InputTick();
                if (views.Count == 0) Dispose();
                else timer.Start();
            }
            catch { Dispose(); }
        }

        private WallpaperView MakeView(WallpaperItem item, int width)
        {
            var view = new WallpaperView(item, fit, width);
            view.Playback(false, 0);
            return view;
        }

        private void Tick(object sender, EventArgs e)
        {
            if (input != WallpaperForeground.InputTick() || WallpaperForeground.Remote)
            {
                Dispose();
                return;
            }
            foreach (var view in views)
            {
                if (view.Content.Error == null || view.Content.Item.Kind == WallpaperKind.Scene) continue;
                view.Content.Dispose();
                view.Content = MakeView(WallpaperLibrary.Ridge, view.Width);
                view.Window.Content = view.Content.Root;
                view.Content.Open();
            }
        }

        internal static void Run(Application app)
        {
            WallpaperOptions options;
            try { options = WallpaperOptions.Load(WallpaperOptions.PathName); }
            catch (Exception) { options = new WallpaperOptions(); }
            using (var layout = new WallpaperDeck(options, null, app.Dispatcher))
            using (var saver = new WallpaperSaver(layout.Targets(true), options.Fit, () => app.Shutdown()))
            {
                saver.Show();
                if (!saver.disposed) app.Run();
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            timer.Stop();
            foreach (var view in views)
            {
                view.Content.Dispose();
                if (view.Window.IsLoaded) view.Window.Close();
            }
            views.Clear();
            closed();
        }

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    }
}
