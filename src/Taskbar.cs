using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml.Serialization;

namespace GhostD
{
    public enum TaskbarMode { Original = 0, Clear = 1, Acrylic = 2, Opaque = 3, Blur = 4 }

    // Saved in desk.xml next to the layouts. Every field keeps a safe default, so
    // an older file without this section simply loads with the taskbar untouched.
    public sealed class TaskbarStyle
    {
        [XmlAttribute] public bool Enabled;
        [XmlAttribute] public TaskbarMode Mode = TaskbarMode.Acrylic;
        [XmlAttribute] public string Tint = "#101114";
        [XmlAttribute] public int Alpha = 140;
        [XmlAttribute] public bool Line = true;
        [XmlAttribute] public bool MatchAccent;
        [XmlAttribute] public bool WhenMaximized;
        [XmlAttribute] public TaskbarMode MaximizedMode = TaskbarMode.Opaque;
        [XmlAttribute] public bool WhenStart;
        [XmlAttribute] public TaskbarMode StartMode = TaskbarMode.Clear;
        [XmlAttribute] public bool WhenDesktop;
        [XmlAttribute] public TaskbarMode DesktopMode = TaskbarMode.Clear;
        [XmlAttribute] public bool WhenBattery;
        [XmlAttribute] public TaskbarMode BatteryMode = TaskbarMode.Original;

        internal void Check()
        {
            if (!Enum.IsDefined(typeof(TaskbarMode), Mode)) Mode = TaskbarMode.Acrylic;
            if (!Enum.IsDefined(typeof(TaskbarMode), MaximizedMode)) MaximizedMode = TaskbarMode.Opaque;
            if (!Enum.IsDefined(typeof(TaskbarMode), StartMode)) StartMode = TaskbarMode.Clear;
            if (!Enum.IsDefined(typeof(TaskbarMode), DesktopMode)) DesktopMode = TaskbarMode.Clear;
            if (!Enum.IsDefined(typeof(TaskbarMode), BatteryMode)) BatteryMode = TaskbarMode.Original;
            if (Alpha < 0) Alpha = 0;
            else if (Alpha > 255) Alpha = 255;
            if (!IsTint(Tint)) Tint = "#101114";
            else Tint = Tint.ToUpperInvariant();
        }

        private static bool IsTint(string value)
        {
            if (String.IsNullOrEmpty(value) || value.Length != 7 || value[0] != '#') return false;
            for (int i = 1; i < 7; ++i)
                if (!Uri.IsHexDigit(value[i])) return false;
            return true;
        }

        internal uint Argb()
        {
            Check();
            int red = Convert.ToInt32(Tint.Substring(1, 2), 16);
            int green = Convert.ToInt32(Tint.Substring(3, 2), 16);
            int blue = Convert.ToInt32(Tint.Substring(5, 2), 16);
            return ((uint)Alpha << 24) | ((uint)red << 16) | ((uint)green << 8) | (uint)blue;
        }

        internal static string Name(TaskbarMode mode)
        {
            switch (mode)
            {
                case TaskbarMode.Clear: return "Clear";
                case TaskbarMode.Acrylic: return "Acrylic";
                case TaskbarMode.Opaque: return "Opaque";
                case TaskbarMode.Blur: return "Blur";
                default: return "Original";
            }
        }
    }

    // Talks to the small native helper that is loaded into Explorer only while the
    // taskbar is styled. The helper owns the XAML brushes; this class only decides
    // when to attach, which look wins and how it ends.
    internal static class TaskbarHost
    {
        private const uint Protocol = 2;
        private const string ControlClass = "GhostD.Taskbar.Control.v2";
        private const string ResourceName = "GhostD.native.GhostDTaskbar.dll";
        private const uint WmApp = 0x8000;
        private const uint MsgSet = WmApp + 1;
        private const uint MsgHostExit = WmApp + 2;
        private const uint MsgQuery = WmApp + 3;
        private const uint MsgHello = WmApp + 4;
        private const uint MsgRestore = WmApp + 5;
        private const uint SmtoBlock = 0x0001;
        private const uint SmtoAbortIfHung = 0x0002;
        private static readonly IntPtr MessageParent = new IntPtr(-3);
        private static readonly IntPtr OurPid = new IntPtr(System.Diagnostics.Process.GetCurrentProcess().Id);

        private static IntPtr library;
        private static InstallHookFn install;
        private static string status = "Styling is off.";
        private static long? lastKey;
        private static List<IntPtr> lastControls;
        private static DateTime nextAttach = DateTime.MinValue;
        private static DateTime nextPrepare = DateTime.MinValue;

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate bool InstallHookFn(IntPtr taskbar);

        [StructLayout(LayoutKind.Sequential)]
        private struct PowerStatus
        {
            public byte AC;
            public byte Battery;
            public byte Percent;
            public byte Saver;
            public int Life;
            public int Full;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string title);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr window, StringBuilder name, int length);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool IsZoomed(IntPtr window);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr wparam, IntPtr lparam,
            uint flags, uint timeout, out IntPtr result);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryW(string path);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
        private static extern IntPtr GetProcAddress(IntPtr module, string name);

        [DllImport("kernel32.dll")]
        private static extern bool GetSystemPowerStatus(out PowerStatus status);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);

        internal static string Status { get { return status; } }

        internal static TaskbarMode Effective(TaskbarStyle style, bool preview)
        {
            if (!style.Enabled && !preview) return TaskbarMode.Original;
            if (style.WhenStart && StartMenuOpen()) return style.StartMode;
            if (style.WhenMaximized && MaximizedWindow()) return style.MaximizedMode;
            if (style.WhenDesktop && DesktopFocused()) return style.DesktopMode;
            if (style.WhenBattery && BatterySaver()) return style.BatteryMode;
            return style.Mode;
        }

        internal static string Reason(TaskbarStyle style, bool preview)
        {
            if (!style.Enabled && !preview) return null;
            if (style.WhenStart && StartMenuOpen()) return "the Start menu is open";
            if (style.WhenMaximized && MaximizedWindow()) return "a window is maximised";
            if (style.WhenDesktop && DesktopFocused()) return "the desktop has focus";
            if (style.WhenBattery && BatterySaver()) return "battery saver is on";
            return null;
        }

        internal static void Sync(TaskbarStyle style, bool preview)
        {
            bool wanted = style != null && (style.Enabled || preview);
            if (!wanted)
            {
                if (lastKey.HasValue)
                {
                    IntPtr answer;
                    foreach (IntPtr control in Controls()) Send(control, MsgRestore, IntPtr.Zero, IntPtr.Zero, 800, out answer);
                    lastKey = null;
                    lastControls = null;
                }
                SetStatus(library == IntPtr.Zero ? "Styling is off." : "Original Windows look");
                return;
            }

            if (!Prepare()) return;
            Attach();

            List<IntPtr> controls = Controls();
            if (controls.Count == 0)
            {
                SetStatus("Waiting for the Windows taskbar.");
                return;
            }

            TaskbarMode mode = Effective(style, preview);
            long key = (long)(uint)mode | ((long)WireTint(style, mode) << 8) | (style.Line ? 1L << 40 : 0);
            if (lastKey == key && Same(controls, lastControls))
            {
                SetStatus("Running in Explorer  ·  " + controls.Count + (controls.Count == 1 ? " surface" : " surfaces"));
                return;
            }

            int packed = unchecked((int)((uint)mode | (style.Line ? 0x100u : 0u)));
            IntPtr tint = new IntPtr(unchecked((int)WireTint(style, mode)));
            IntPtr reply;
            foreach (IntPtr control in controls)
            {
                Send(control, MsgHello, OurPid, IntPtr.Zero, 800, out reply);
                Send(control, MsgSet, new IntPtr(packed), tint, 1200, out reply);
            }
            lastKey = key;
            lastControls = controls;
            SetStatus("Running in Explorer  ·  " + controls.Count + (controls.Count == 1 ? " surface" : " surfaces"));
        }

        // Acrylic and Blur carry their own tint treatment so the three see-through
        // looks stay distinguishable even when the system draws a flat fallback.
        private static uint WireTint(TaskbarStyle style, TaskbarMode mode)
        {
            uint argb = style.Argb();
            if (mode == TaskbarMode.Blur) return argb & 0x00FFFFFFu;
            if (mode != TaskbarMode.Acrylic) return argb;
            int red = Lift((argb >> 16) & 0xFF);
            int green = Lift((argb >> 8) & 0xFF);
            int blue = Lift(argb & 0xFF);
            return (argb & 0xFF000000u) | ((uint)red << 16) | ((uint)green << 8) | (uint)blue;
        }

        private static int Lift(uint channel)
        {
            int value = (int)channel;
            return value + (255 - value) * 22 / 100;
        }

        internal static void Restore()
        {
            IntPtr answer;
            foreach (IntPtr control in Controls()) Send(control, MsgRestore, IntPtr.Zero, IntPtr.Zero, 1200, out answer);
            lastKey = null;
            lastControls = null;
            if (library != IntPtr.Zero) SetStatus("Original Windows look");
        }

        internal static void Shutdown()
        {
            if (library == IntPtr.Zero) return;
            IntPtr answer;
            foreach (IntPtr control in Controls()) Send(control, MsgHostExit, IntPtr.Zero, IntPtr.Zero, 1200, out answer);
            lastKey = null;
            lastControls = null;
        }

        private static bool Prepare()
        {
            if (library != IntPtr.Zero) return true;
            if (DateTime.UtcNow < nextPrepare) return false;
            nextPrepare = DateTime.UtcNow.AddSeconds(15);

            string path = Extract();
            if (path == null) return false;

            IntPtr loaded = LoadLibraryW(path);
            if (loaded == IntPtr.Zero)
            {
                SetStatus("Could not load the taskbar helper (error " + Marshal.GetLastWin32Error() + ").");
                return false;
            }
            IntPtr entry = GetProcAddress(loaded, "GhostDInstallHook");
            if (entry == IntPtr.Zero)
            {
                SetStatus("The taskbar helper is incomplete.");
                return false;
            }
            install = (InstallHookFn)Marshal.GetDelegateForFunctionPointer(entry, typeof(InstallHookFn));
            library = loaded;
            SetStatus("Ready");
            return true;
        }

        private static string Extract()
        {
            Assembly assembly = typeof(TaskbarHost).Assembly;
            Stream source = assembly.GetManifestResourceStream(ResourceName);
            if (source == null)
            {
                SetStatus("This build does not include the taskbar helper.");
                return null;
            }
            using (source)
            {
                string folder = Path.Combine(Files.Folder, "native", "0.4");
                string path = Path.Combine(folder, "GhostDTaskbar.dll");
                try
                {
                    Directory.CreateDirectory(folder);
                    var existing = new FileInfo(path);
                    if (!existing.Exists || existing.Length != source.Length)
                    {
                        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                        try
                        {
                            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                                source.CopyTo(output);
                            if (existing.Exists) File.Delete(path);
                            File.Move(temp, path);
                        }
                        finally { if (File.Exists(temp)) File.Delete(temp); }
                    }
                    return path;
                }
                catch (Exception error)
                {
                    SetStatus("Could not place the taskbar helper: " + error.GetBaseException().Message);
                    return null;
                }
            }
        }

        private static void Attach()
        {
            DateTime now = DateTime.UtcNow;
            if (now < nextAttach) return;
            nextAttach = now.AddSeconds(3);
            if (install == null) return;

            var ready = new List<uint>();
            foreach (IntPtr control in Controls())
            {
                uint process;
                ready.Add(GetWindowThreadProcessId(control, out process));
            }
            foreach (IntPtr taskbar in Taskbars())
            {
                uint process;
                uint thread = GetWindowThreadProcessId(taskbar, out process);
                if (thread == 0 || ready.Contains(thread)) continue;
                if (!install(taskbar)) SetStatus("Explorer did not accept the taskbar helper.");
            }
        }

        private static List<IntPtr> Taskbars()
        {
            var list = new List<IntPtr>();
            IntPtr primary = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null);
            if (primary != IntPtr.Zero) list.Add(primary);
            IntPtr secondary = IntPtr.Zero;
            while ((secondary = FindWindowEx(IntPtr.Zero, secondary, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero)
                list.Add(secondary);
            return list;
        }

        private static List<IntPtr> Controls()
        {
            var list = new List<IntPtr>();
            IntPtr control = IntPtr.Zero;
            while ((control = FindWindowEx(MessageParent, control, ControlClass, null)) != IntPtr.Zero)
            {
                IntPtr answer;
                if (Send(control, MsgQuery, IntPtr.Zero, IntPtr.Zero, 500, out answer) &&
                    (answer.ToInt64() & 0xFFFF) == Protocol)
                    list.Add(control);
            }
            return list;
        }

        private static bool Send(IntPtr window, uint message, IntPtr wparam, IntPtr lparam, uint timeout, out IntPtr result)
        {
            result = IntPtr.Zero;
            if (window == IntPtr.Zero) return false;
            return SendMessageTimeout(window, message, wparam, lparam,
                SmtoBlock | SmtoAbortIfHung, timeout, out result) != IntPtr.Zero;
        }

        private static bool Same(List<IntPtr> left, List<IntPtr> right)
        {
            if (right == null || left.Count != right.Count) return false;
            for (int i = 0; i < left.Count; ++i) if (left[i] != right[i]) return false;
            return true;
        }

        private static void SetStatus(string value)
        {
            status = value;
        }

        private static bool StartMenuOpen()
        {
            IntPtr start = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Windows.UI.Core.CoreWindow", "Start");
            if (start == IntPtr.Zero || !IsWindowVisible(start)) return false;
            // Windows 11 keeps the Start window alive in the background. Cloaked
            // means the shell has it parked, so it is not actually on screen.
            int cloaked;
            return DwmGetWindowAttribute(start, 14, out cloaked, sizeof(int)) != 0 || cloaked == 0;
        }

        private static bool MaximizedWindow()
        {
            IntPtr window = GetForegroundWindow();
            if (window == IntPtr.Zero) return false;
            uint process;
            GetWindowThreadProcessId(window, out process);
            if (process == (uint)OurPid.ToInt64()) return false;
            return IsWindowVisible(window) && IsZoomed(window);
        }

        private static bool DesktopFocused()
        {
            IntPtr window = GetForegroundWindow();
            if (window == IntPtr.Zero) return false;
            var name = new StringBuilder(64);
            if (GetClassName(window, name, name.Capacity) == 0) return false;
            string kind = name.ToString();
            return kind == "Progman" || kind == "WorkerW";
        }

        private static bool BatterySaver()
        {
            PowerStatus power;
            return GetSystemPowerStatus(out power) && power.Saver == 1;
        }
    }
}
