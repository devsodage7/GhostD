using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using Forms = System.Windows.Forms;
using Box = System.Drawing.Rectangle;

namespace GhostD
{
    // The fixed bar is a normal shell appbar. A preview and an auto-hidden bar
    // never ask Explorer to resize another application.
    internal sealed class TopStrip : IDisposable
    {
        private readonly IntPtr window;
        private readonly int taskbarCreated = RegisterWindowMessage("TaskbarCreated");
        private const int Changed = 0x8000 + 141;
        private bool registered, moving, pending = true;
        private int height;
        private Box last;
        internal bool Reserved { get { return registered; } }

        internal TopStrip(Window owner)
        {
            window = new WindowInteropHelper(owner).EnsureHandle();
            HwndSource.FromHwnd(window).AddHook(Message);
        }

        private IntPtr Message(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == taskbarCreated) { registered = false; pending = true; }
            if (msg == Changed && w == new IntPtr(1) && !moving) pending = true;
            if (msg == 0x0047 && registered && !moving)
            {
                var data = Info();
                SHAppBarMessage(9, ref data);
            }
            if (msg == 0x0002) Dispose();
            return IntPtr.Zero;
        }

        private AppBarData Info()
        {
            return new AppBarData { Size = Marshal.SizeOf(typeof(AppBarData)), Window = window, Callback = Changed, Edge = 1 };
        }

        internal Box Position(Box display, int pixels, bool reserve)
        {
            if (!reserve)
            {
                Dispose();
                return new Box(display.X, display.Y, display.Width, pixels);
            }
            if (!pending && registered && height == pixels && last.Width == display.Width) return last;
            moving = true;
            try
            {
                var data = Info();
                if (!registered)
                {
                    registered = SHAppBarMessage(0, ref data) != UIntPtr.Zero;
                    if (!registered) return new Box(display.X, display.Y, display.Width, pixels);
                    last = Box.Empty;
                }
                data.Left = display.Left; data.Top = display.Top;
                data.Right = display.Right; data.Bottom = display.Top + pixels;
                SHAppBarMessage(2, ref data);
                data.Bottom = data.Top + pixels;
                if (last != Box.FromLTRB(data.Left, data.Top, data.Right, data.Bottom))
                    SHAppBarMessage(3, ref data);
                pending = false;
                height = pixels;
                return last = Box.FromLTRB(data.Left, data.Top, data.Right, data.Bottom);
            }
            finally { moving = false; }
        }

        public void Dispose()
        {
            if (!registered) return;
            registered = false;
            var data = Info();
            SHAppBarMessage(1, ref data);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct AppBarData
        {
            internal int Size;
            internal IntPtr Window;
            internal int Callback, Edge, Left, Top, Right, Bottom;
            internal IntPtr Param;
        }

        [DllImport("shell32.dll")] private static extern UIntPtr SHAppBarMessage(int message, ref AppBarData info);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int RegisterWindowMessage(string name);
    }

    internal sealed class OpenApp
    {
        private static readonly int Own = Process.GetCurrentProcess().Id;
        internal readonly IntPtr Handle;
        internal readonly string Exe, Name;
        private readonly uint pid;

        private OpenApp(IntPtr handle, uint process, string exe)
        {
            Handle = handle;
            pid = process;
            Exe = exe;
            string name = Path.GetFileNameWithoutExtension(exe);
            Name = name.Equals("explorer", StringComparison.OrdinalIgnoreCase) ? "File Explorer" :
                Char.ToUpperInvariant(name[0]) + name.Substring(1);
        }

        internal static OpenApp FromWindow(IntPtr handle)
        {
            if (handle == IntPtr.Zero || !IsWindowVisible(handle) || GetWindowTextLength(handle) == 0 ||
                (GetWindowLong(handle, -20) & 0x80) != 0 || GetWindow(handle, 4) != IntPtr.Zero) return null;
            uint process;
            DesktopLayer.GetWindowThreadProcessId(handle, out process);
            if (process == Own || process == 0) return null;
            int cloaked;
            if (DwmGetWindowAttribute(handle, 14, out cloaked, 4) == 0 && cloaked != 0) return null;
            string path = Executable(process);
            if (String.IsNullOrWhiteSpace(path) || path.Length > 259 || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                path.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || String.IsNullOrEmpty(Path.GetFileNameWithoutExtension(path))) return null;
            switch (Path.GetFileName(path).ToLowerInvariant())
            {
                case "shellexperiencehost.exe": case "startmenuexperiencehost.exe": case "searchhost.exe":
                case "textinputhost.exe": case "sihost.exe": case "lockapp.exe": return null;
                case "explorer.exe":
                    var type = new StringBuilder(80);
                    GetClassName(handle, type, type.Capacity);
                    if (type.ToString() != "CabinetWClass" && type.ToString() != "ExploreWClass") return null;
                    break;
            }
            return new OpenApp(handle, process, path);
        }

        private static string Executable(uint pid)
        {
            var handle = OpenProcess(0x1000, false, pid);
            if (handle == IntPtr.Zero) return "";
            try
            {
                var buffer = new StringBuilder(512);
                int size = buffer.Capacity;
                return QueryFullProcessImageName(handle, 0, buffer, ref size) ? buffer.ToString() : "";
            }
            finally { CloseHandle(handle); }
        }

        internal static List<OpenApp> List()
        {
            var result = new List<OpenApp>();
            EnumWindows(delegate(IntPtr handle, IntPtr unused)
            {
                var app = FromWindow(handle);
                if (app != null) result.Add(app);
                return result.Count < 100;
            }, IntPtr.Zero);
            return result;
        }

        private bool Alive()
        {
            uint process;
            DesktopLayer.GetWindowThreadProcessId(Handle, out process);
            return pid == process && IsWindowVisible(Handle) &&
                String.Equals(Executable(pid), Exe, StringComparison.OrdinalIgnoreCase);
        }

        internal bool Focus()
        {
            if (!Alive()) return false;
            if (IsIconic(Handle)) ShowWindowAsync(Handle, 9);
            return SetForegroundWindow(Handle) || GetForegroundWindow() == Handle;
        }

        internal bool Arrange(string action)
        {
            if (!Alive()) return false;
            if (action == "min") return ShowWindowAsync(Handle, 6);
            if (action == "max") return ShowWindowAsync(Handle, 3);
            if (action == "restore") return ShowWindowAsync(Handle, 9);
            var area = Forms.Screen.FromHandle(Handle).WorkingArea;
            var box = Layout(action, area);
            if (IsIconic(Handle) || IsZoomed(Handle)) ShowWindowAsync(Handle, 9);
            // Queue behind restore on the target thread. Never wait on a hung app.
            return SetWindowPos(Handle, IntPtr.Zero, box.X, box.Y, box.Width, box.Height, 0x4014);
        }

        internal static Box Layout(string action, Box area)
        {
            if (action == "center")
                return new Box(area.Left + area.Width / 8, area.Top + area.Height / 8, area.Width * 3 / 4, area.Height * 3 / 4);
            int x = area.Left + area.Width / 2, y = area.Top + area.Height / 2;
            bool right = action.EndsWith("right", StringComparison.Ordinal);
            return Box.FromLTRB(right ? x : area.Left, action.StartsWith("lower") ? y : area.Top,
                right ? area.Right : x, action.StartsWith("upper") ? y : area.Bottom);
        }

        private delegate bool WindowVisitor(IntPtr hwnd, IntPtr data);
        [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint rights, bool inherit, uint pid);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder path, ref int size);
        [DllImport("user32.dll")] private static extern bool EnumWindows(WindowVisitor callback, IntPtr data);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, int command);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextLength(IntPtr hwnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder text, int capacity);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr hwnd, int action);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, int flags);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
    }
}
