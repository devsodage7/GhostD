using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace GhostD
{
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
        private const int MaxSnapshotWindows = 64;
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

        private delegate bool EnumWindowsProc(IntPtr window, IntPtr parameter);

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

        [StructLayout(LayoutKind.Sequential)]
        private struct WindowBounds
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string title);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr window, StringBuilder name, int length);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr window, StringBuilder text, int length);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowTextLength(IntPtr window);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr parameter);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool IsZoomed(IntPtr window);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr window, out WindowBounds bounds);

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

        internal static TaskbarLook Look(TaskbarStyle style, bool preview, TaskbarState? forced)
        {
            if (style == null) return TaskbarResolver.Resolve(null, null, preview, forced);
            if (!style.Enabled && !preview) return TaskbarResolver.Resolve(style, null, false, null);
            TaskbarSnapshot snapshot = preview && forced.HasValue ? null : Capture();
            return TaskbarResolver.Resolve(style, snapshot, preview, forced);
        }

        internal static TaskbarMode Effective(TaskbarStyle style, bool preview)
        {
            return Look(style, preview, null).Mode;
        }

        internal static string Reason(TaskbarStyle style, bool preview)
        {
            return Look(style, preview, null).Reason;
        }

        internal static void Sync(TaskbarStyle style, bool preview, TaskbarState? previewState = null)
        {
            bool wanted = style != null && (style.Enabled || preview);
            if (!wanted)
            {
                if (lastKey.HasValue) Restore();
                else SetStatus(library == IntPtr.Zero ? "Styling is off." : "Original Windows look");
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

            TaskbarSnapshot snapshot = preview && previewState.HasValue ? null : Capture();
            TaskbarLook look = TaskbarResolver.Resolve(style, snapshot, preview, previewState);
            TaskbarMode mode = look.Mode;
            uint wire = look.WireTint();
            long key = (long)(uint)mode | ((long)wire << 8) | (style.Line ? 1L << 40 : 0);
            if (lastKey == key && Same(controls, lastControls))
            {
                SetStatus("Running in Explorer  ·  " + controls.Count + (controls.Count == 1 ? " surface" : " surfaces"));
                return;
            }

            int packed = unchecked((int)((uint)mode | (style.Line ? 0x100u : 0u)));
            IntPtr tint = new IntPtr(unchecked((int)wire));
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

        internal static void Restore()
        {
            IntPtr answer;
            foreach (IntPtr control in Controls()) Send(control, MsgRestore, IntPtr.Zero, IntPtr.Zero, 1200, out answer);
            lastKey = null;
            lastControls = null;
            SetStatus(library == IntPtr.Zero ? "Styling is off." : "Original Windows look");
        }

        internal static void Shutdown()
        {
            if (library == IntPtr.Zero) return;
            IntPtr answer;
            foreach (IntPtr control in Controls()) Send(control, MsgHostExit, IntPtr.Zero, IntPtr.Zero, 1200, out answer);
            lastKey = null;
            lastControls = null;
        }

        private static TaskbarSnapshot Capture()
        {
            var snapshot = new TaskbarSnapshot();
            snapshot.BatterySaver = BatterySaver();
            IntPtr foreground = GetForegroundWindow();
            var processNames = new Dictionary<uint, string>();
            TaskbarWindowFacts foregroundFacts = null;

            EnumWindowsProc callback = delegate(IntPtr window, IntPtr parameter)
            {
                if (snapshot.Windows.Count >= MaxSnapshotWindows) return false;
                TaskbarWindowFacts facts = ReadFacts(window, processNames, false);
                if (facts == null) return true;
                snapshot.Windows.Add(facts);
                if (window == foreground) foregroundFacts = facts;
                return true;
            };
            EnumWindows(callback, IntPtr.Zero);

            if (foreground != IntPtr.Zero)
            {
                if (foregroundFacts == null) foregroundFacts = ReadFacts(foreground, processNames, true);
                snapshot.Foreground = foregroundFacts;
            }
            return snapshot;
        }

        private static TaskbarWindowFacts ReadFacts(IntPtr window, Dictionary<uint, string> processNames, bool allowHidden)
        {
            bool visible = IsWindowVisible(window);
            int cloakedValue = 0;
            if (DwmGetWindowAttribute(window, 14, out cloakedValue, sizeof(int)) != 0) cloakedValue = 0;
            bool cloaked = cloakedValue != 0;
            if (!allowHidden)
            {
                if (!visible || cloaked) return null;
                WindowBounds bounds;
                if (!GetWindowRect(window, out bounds) || bounds.Right <= bounds.Left || bounds.Bottom <= bounds.Top) return null;
            }
            uint process;
            GetWindowThreadProcessId(window, out process);
            string className = ClassOf(window);
            var facts = new TaskbarWindowFacts
            {
                ClassName = className,
                Title = TitleOf(window),
                Visible = visible,
                Cloaked = cloaked,
                Maximized = IsZoomed(window),
                Desktop = TaskbarResolver.IsDesktopClass(className),
                OwnProcess = process == (uint)OurPid.ToInt64()
            };
            if (!facts.OwnProcess && !facts.Desktop && !TaskbarResolver.IsShellSurface(facts))
                facts.ProcessName = ProcessName(process, processNames);
            return facts;
        }

        private static string ClassOf(IntPtr window)
        {
            var name = new StringBuilder(256);
            return GetClassName(window, name, name.Capacity) > 0 ? name.ToString() : "";
        }

        private static string TitleOf(IntPtr window)
        {
            int length = GetWindowTextLength(window);
            if (length <= 0) return "";
            if (length > 511) length = 511;
            var text = new StringBuilder(length + 1);
            return GetWindowText(window, text, text.Capacity) > 0 ? text.ToString() : "";
        }

        private static string ProcessName(uint process, Dictionary<uint, string> names)
        {
            string name;
            if (names.TryGetValue(process, out name)) return name;
            name = "";
            if (process != 0)
            {
                try
                {
                    using (var entry = System.Diagnostics.Process.GetProcessById((int)process))
                        name = entry.ProcessName ?? "";
                }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
                catch (NotSupportedException) { }
                catch (UnauthorizedAccessException) { }
            }
            names[process] = name;
            return name;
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

        private static bool BatterySaver()
        {
            PowerStatus power;
            return GetSystemPowerStatus(out power) && power.Saver == 1;
        }
    }
}
