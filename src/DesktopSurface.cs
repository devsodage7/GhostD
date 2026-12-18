using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace GhostD
{
    internal sealed class DesktopLayer
    {
        internal readonly IntPtr Parent, Icons, Shell;
        private readonly uint shellProcess;
        private readonly IntPtr backdrop;

        private DesktopLayer(IntPtr parent, IntPtr icons, IntPtr shell, uint process, IntPtr backdrop)
        {
            Parent = parent;
            Icons = icons;
            Shell = shell;
            shellProcess = process;
            this.backdrop = backdrop;
        }

        internal bool Alive
        {
            get
            {
                return Shell == GetShellWindow() && ProcessId(Parent) == shellProcess &&
                    (Icons == IntPtr.Zero || (GetParent(Icons) == Parent && FindWindowEx(Parent, Icons, "WorkerW", null) == backdrop));
            }
        }

        internal static DesktopLayer Find()
        {
            IntPtr shell = GetShellWindow();
            uint process = ProcessId(shell);
            if (process == 0) return null;

            DesktopLayer found = FindLayer(shell, process);
            if (found != null) return found;

            // On the raised desktop, DefView can still own the stock background until
            // Explorer splits it into WorkerW. Inserting a child early can leave it covered.
            IntPtr ignored;
            SendMessageTimeout(shell, 0x052C, new IntPtr(13), new IntPtr(1), 2, 400, out ignored);
            return FindLayer(shell, process);
        }

        private static DesktopLayer FindLayer(IntPtr shell, uint process)
        {
            if ((GetWindowLong(shell, -20) & 0x00200000) != 0)
            {
                IntPtr icons = FindWindowEx(shell, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (icons != IntPtr.Zero)
                {
                    IntPtr worker = FindWindowEx(shell, icons, "WorkerW", null);
                    return worker == IntPtr.Zero || ProcessId(worker) != process
                        ? null : new DesktopLayer(shell, icons, shell, process, worker);
                }
            }

            // Older shells put the wallpaper in the next WorkerW underneath the icon host.
            IntPtr legacy = FindWorker(process);
            return legacy == IntPtr.Zero ? null : new DesktopLayer(legacy, IntPtr.Zero, shell, process, IntPtr.Zero);
        }

        private static IntPtr FindWorker(uint process)
        {
            IntPtr result = IntPtr.Zero;
            EnumWindows(delegate(IntPtr window, IntPtr unused)
            {
                if (ProcessId(window) != process || FindWindowEx(window, IntPtr.Zero, "SHELLDLL_DefView", null) == IntPtr.Zero)
                    return true;
                var worker = window;
                while ((worker = FindWindowEx(IntPtr.Zero, worker, "WorkerW", null)) != IntPtr.Zero)
                {
                    if (ProcessId(worker) != process || !IsWindowVisible(worker) ||
                        FindWindowEx(worker, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) continue;
                    result = worker;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            return result;
        }

        internal void Place(IntPtr window, Rectangle bounds, bool show)
        {
            var corner = new Point { X = bounds.Left, Y = bounds.Top };
            if (!Alive || !ScreenToClient(Parent, ref corner))
                throw new InvalidOperationException("Windows' wallpaper layer is changing.");
            uint flags = 0x0010u | (show ? 0x0040u : 0u);
            if (!SetWindowPos(window, Icons, corner.X, corner.Y, bounds.Width, bounds.Height, flags))
            {
                int error = Marshal.GetLastWin32Error();
                throw new Win32Exception(error, "Could not place the wallpaper window (" + error + ").");
            }
        }

        internal bool IsWallpaperVisible(IntPtr window)
        {
            const int visible = 0x10000000;
            if ((GetWindowLong(window, -16) & visible) == 0) return false;
            if (Icons == IntPtr.Zero) return true;

            // Keep every GhostD display above WorkerW, while the icon view stays first.
            IntPtr sibling = GetWindow(Icons, 2);
            while (sibling != IntPtr.Zero && sibling != backdrop)
            {
                if (sibling == window) return true;
                sibling = GetWindow(sibling, 2);
            }
            return false;
        }

        private static uint ProcessId(IntPtr window)
        {
            uint pid;
            GetWindowThreadProcessId(window, out pid);
            return pid;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Point { public int X, Y; }
        private delegate bool TopWindow(IntPtr hwnd, IntPtr context);
        [DllImport("user32.dll")] private static extern bool EnumWindows(TopWindow callback, IntPtr context);
        [DllImport("user32.dll")] internal static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] internal static extern IntPtr GetParent(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint relation);
        [DllImport("user32.dll")] internal static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint process);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr wparam, IntPtr lparam,
            uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll")] private static extern bool ScreenToClient(IntPtr window, ref Point point);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);
    }

    internal sealed class DesktopSurface : IDisposable
    {
        internal readonly WallpaperView View;
        private readonly HwndSource window;
        private readonly DesktopLayer layer;
        private readonly IntPtr frame;
        private Rectangle bounds;

        internal DesktopSurface(DesktopLayer layer, WallpaperView view, Rectangle bounds)
        {
            this.layer = layer;
            this.bounds = bounds;
            View = view;
            bool layered = layer.Icons != IntPtr.Zero;
            const int child = 0x46000000;
            const uint quiet = 0x08000020;
            // Create the layered child on the desktop directly. A reparented popup can
            // have the right z-order but still present a black frame on Windows 11.
            frame = CreateWindowEx(quiet | (layered ? 0x00080000u : 0), "Static", "GhostD wallpaper",
                child, 0, 0, bounds.Width, bounds.Height, layer.Parent, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (frame == IntPtr.Zero) throw new Win32Exception();
            try
            {
                if (layered && !SetLayeredWindowAttributes(frame, 0, 255, 2))
                    throw new Win32Exception();
                if (DesktopLayer.GetParent(frame) != layer.Parent)
                    throw new InvalidOperationException("Could not attach the wallpaper window to the desktop.");
                var settings = new HwndSourceParameters("GhostD wallpaper content", bounds.Width, bounds.Height)
                {
                    ParentWindow = frame, WindowStyle = child | 0x10000000, ExtendedWindowStyle = (int)quiet
                };
                window = new HwndSource(settings);
                window.CompositionTarget.BackgroundColor = Colors.Black;
                window.AddHook(WindowMessage);
                window.RootVisual = view.Root;
                layer.Place(frame, bounds, false);
            }
            catch
            {
                if (window != null) window.Dispose();
                DestroyWindow(frame);
                throw;
            }
        }

        internal IntPtr Handle { get { return window.IsDisposed ? IntPtr.Zero : frame; } }
        internal bool Alive { get { return Handle != IntPtr.Zero && DesktopLayer.IsWindow(Handle) && DesktopLayer.GetParent(Handle) == layer.Parent; } }

        internal void Show(Rectangle rect)
        {
            bounds = rect;
            MoveWindow(window.Handle, 0, 0, rect.Width, rect.Height, true);
            layer.Place(frame, bounds, true);
        }

        internal void Resize(Rectangle rect)
        {
            if (bounds != rect) Show(rect);
            else if (!layer.IsWallpaperVisible(frame)) layer.Place(frame, bounds, true);
        }

        private static IntPtr WindowMessage(IntPtr window, int message, IntPtr wparam, IntPtr lparam, ref bool handled)
        {
            if (message == 0x0084 || message == 0x0021)
            {
                handled = true;
                return new IntPtr(message == 0x0084 ? -1 : 3);
            }
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            View.Dispose();
            if (!window.IsDisposed) window.Dispose();
            if (DesktopLayer.IsWindow(frame)) DestroyWindow(frame);
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateWindowEx(uint style, string type, string name, uint flags, int x, int y, int w, int h,
            IntPtr parent, IntPtr menu, IntPtr instance, IntPtr arguments);
        [DllImport("user32.dll")] private static extern bool MoveWindow(IntPtr hwnd, int x, int y, int width, int height, bool repaint);
        [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hwnd);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint color, byte alpha, uint flags);
    }

    internal sealed class WallpaperForeground
    {
        internal readonly bool Desktop, Maximized, Fullscreen, OtherApp, ListedApp;
        internal readonly Rectangle DisplayBounds;
        internal readonly IntPtr Window;
        private static readonly int OwnPid = Process.GetCurrentProcess().Id;

        internal WallpaperForeground(string pauseApps)
        {
            Window = GetForegroundWindow();
            if (Window == IntPtr.Zero) return;
            var text = new StringBuilder(64);
            GetClassName(Window, text, text.Capacity);
            string name = text.ToString();
            Desktop = Window == DesktopLayer.GetShellWindow() || name == "Progman" || name == "WorkerW" ||
                name == "SHELLDLL_DefView";
            uint process;
            DesktopLayer.GetWindowThreadProcessId(Window, out process);
            if (Desktop || process == 0 || process == OwnPid || name == "Shell_TrayWnd" || name == "Shell_SecondaryTrayWnd")
                return;
            OtherApp = true;
            Maximized = IsZoomed(Window);
            DisplayBounds = Forms.Screen.FromHandle(Window).Bounds;
            NativeRect rect;
            if (DwmGetWindowAttribute(Window, 9, out rect, Marshal.SizeOf(typeof(NativeRect))) != 0 &&
                !GetWindowRect(Window, out rect)) return;
            bool borderless = (GetWindowLong(Window, -16) & 0x00C00000) == 0;
            Fullscreen = (!Maximized || borderless) && Covers(Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom), DisplayBounds);
            if (String.IsNullOrEmpty(pauseApps)) return;
            try
            {
                using (var owner = Process.GetProcessById((int)process))
                {
                    foreach (string rule in pauseApps.Split(';'))
                    {
                        var exe = rule.Trim();
                        if (!String.Equals(exe, owner.ProcessName, StringComparison.OrdinalIgnoreCase) &&
                            !String.Equals(exe, owner.ProcessName + ".exe", StringComparison.OrdinalIgnoreCase)) continue;
                        ListedApp = true;
                        break;
                    }
                }
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            catch (Win32Exception) { }
        }

        internal static bool Covers(Rectangle window, Rectangle display)
        {
            const int margin = 2;
            return window.Left <= display.Left + margin && window.Top <= display.Top + margin &&
                window.Right >= display.Right - margin && window.Bottom >= display.Bottom - margin;
        }

        internal static bool Remote { get { return GetSystemMetrics(0x1000) != 0; } }
        internal static bool IdleFor(int minutes)
        {
            uint last = InputTick();
            return last != 0 && unchecked((uint)Environment.TickCount - last) >= minutes * 60000u;
        }

        internal static uint InputTick()
        {
            var info = new LastInput { Size = 8 };
            return GetLastInputInfo(ref info) ? info.Tick : 0;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        private struct LastInput { public uint Size, Tick; }
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr window, StringBuilder name, int size);
        [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr window);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);
        [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInput info);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int index, out NativeRect rect, int size);
    }
}
