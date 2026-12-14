using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Interop;

namespace GhostD
{
    internal sealed class Engine
    {
        public string Exe { get; set; }
        public IntPtr Control { get; set; }
        public IntPtr Tray { get; set; }
        public uint ProcessId { get; set; }
        public bool Running { get { return Control != IntPtr.Zero; } }
        public string Folder { get { return Exe == null ? null : Path.GetDirectoryName(Exe); } }
        public string Installer { get { return Folder == null ? null : Path.Combine(Folder, "SkinInstaller.exe"); } }
    }

    internal sealed class EnginePaths
    {
        public string Skins { get; set; }
        public string Settings { get; set; }
    }

    internal sealed class Rainmeter
    {
        private const int CopyData = 0x004A;
        private const int QueryMessage = 0x8000 + 1000;
        private const int SkinsPath = 4101;
        private const int SettingsPath = 4102;
        private const string ControlClass = "DummyRainWClass";
        private const string TrayClass = "RainmeterTrayClass";
        private const string SkinClass = "RainmeterMeterWindow";

        private HwndSource source;
        private IntPtr queryTray;
        private TaskCompletionSource<bool> queryReady;
        private EnginePaths queryPaths;

        private static readonly string Preference = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GhostD", "engine.txt");

        public string Preferred { get; private set; }

        public void Attach(HwndSource hwnd)
        {
            source = hwnd;
            source.AddHook(ReceivePath);
            if (File.Exists(Preference))
            {
                Preferred = File.ReadLines(Preference).FirstOrDefault();
            }
        }

        public void Choose(string exe)
        {
            if (exe != null && !IsRainmeter(exe))
            {
                throw new InvalidOperationException("Choose Rainmeter.exe from a folder that also contains Rainmeter.dll.");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(Preference));
            File.WriteAllText(Preference, exe ?? "");
            Preferred = exe;
        }

        public Engine Find()
        {
            var sessions = new List<Engine>();
            var trays = new Dictionary<uint, IntPtr>();
            VisitWindows(delegate (IntPtr window, uint pid, string kind)
            {
                if (kind == ControlClass)
                {
                    sessions.Add(new Engine { Control = window, ProcessId = pid });
                }
                else if (kind == TrayClass)
                {
                    trays[pid] = window;
                }
            });

            bool hasPreference = !String.IsNullOrWhiteSpace(Preferred);
            foreach (var session in sessions)
            {
                session.Exe = GetExecutable(session.ProcessId);
                if (!IsRainmeter(session.Exe)) continue;
                if (hasPreference && !String.Equals(session.Exe, Preferred, StringComparison.OrdinalIgnoreCase)) continue;
                IntPtr tray;
                if (trays.TryGetValue(session.ProcessId, out tray)) session.Tray = tray;
                return session;
            }

            if (hasPreference) return new Engine { Exe = IsRainmeter(Preferred) ? Preferred : null };
            var exe = new List<string>
            {
                ReadRegisteredEngine(RegistryView.Registry32),
                ReadRegisteredEngine(RegistryView.Registry64),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Rainmeter", "Rainmeter.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Rainmeter", "Rainmeter.exe"),
                Path.Combine(Path.GetDirectoryName(typeof(Rainmeter).Assembly.Location), "Engine", "Rainmeter.exe")
            }.FirstOrDefault(IsRainmeter);
            return new Engine { Exe = exe };
        }

        public async Task<EnginePaths> QueryPaths(Engine engine)
        {
            if (source == null || engine.Tray == IntPtr.Zero) return new EnginePaths();

            queryPaths = new EnginePaths();
            queryTray = engine.Tray;
            queryReady = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                bool sentSkins = PostMessage(queryTray, QueryMessage, new IntPtr(SkinsPath), source.Handle);
                bool sentSettings = PostMessage(queryTray, QueryMessage, new IntPtr(SettingsPath), source.Handle);
                if (sentSkins || sentSettings) await Task.WhenAny(queryReady.Task, Task.Delay(700));
                return queryPaths;
            }
            finally
            {
                queryTray = IntPtr.Zero;
                queryReady = null;
            }
        }

        public void Start(Engine engine)
        {
            if (engine.Running) return;
            if (!IsRainmeter(engine.Exe)) throw new InvalidOperationException("Select Rainmeter.exe in Settings first.");

            if (FindWindow(ControlClass, null) != IntPtr.Zero)
            {
                throw new InvalidOperationException("Another Rainmeter session is running. Use Auto-detect or close that session before starting this one.");
            }
            StartBinary(engine.Exe, "");
        }

        public static Task Send(Engine engine, string verb, params string[] arguments)
        {
            if (!engine.Running) throw new InvalidOperationException("Start the Rainmeter engine first.");
            string command = "!" + verb + String.Concat(arguments.Select(argument => " " + Quote(argument)));

            return Task.Run(delegate
            {
                uint processId;
                GetWindowThreadProcessId(engine.Control, out processId);
                if (processId != engine.ProcessId) throw new InvalidOperationException("The Rainmeter session changed. Rescan and try again.");

                IntPtr text = Marshal.StringToHGlobalUni(command);
                try
                {
                    var data = new CopyDataPacket
                    {
                        Type = new IntPtr(1),
                        Size = (command.Length + 1) * sizeof(char),
                        Text = text
                    };
                    IntPtr unused;
                    if (SendMessageTimeout(engine.Control, CopyData, IntPtr.Zero, ref data, 2, 3000, out unused) == IntPtr.Zero)
                    {
                        throw new InvalidOperationException("Rainmeter did not accept the message. Check that both apps run at the same privilege level and Rainmeter is responding.");
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(text);
                }
            });
        }

        public static HashSet<string> LoadedSkins(Engine engine)
        {
            var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!engine.Running) return files;

            VisitWindows(delegate (IntPtr window, uint pid, string kind)
            {
                if (pid != engine.ProcessId || kind != SkinClass) return;
                var title = new StringBuilder(32768);
                if (GetWindowText(window, title, title.Capacity) > 0 && Path.IsPathRooted(title.ToString()))
                {
                    files.Add(title.ToString());
                }
            });
            return files;
        }

        public static void OpenPackage(Engine engine, string file)
        {
            if (!File.Exists(engine.Installer)) throw new InvalidOperationException("SkinInstaller.exe is missing from the selected engine folder.");
            if (!File.Exists(file) || !String.Equals(Path.GetExtension(file), ".rmskin", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Select an existing .rmskin package first.");
            }
            StartBinary(engine.Installer, Quote(file));
        }

        private IntPtr ReceivePath(IntPtr window, int message, IntPtr sender, IntPtr packet, ref bool handled)
        {
            if (message != CopyData || queryTray == IntPtr.Zero || sender != queryTray || packet == IntPtr.Zero) return IntPtr.Zero;

            var data = (CopyDataPacket)Marshal.PtrToStructure(packet, typeof(CopyDataPacket));
            if (data.Text == IntPtr.Zero || data.Size < 2 || data.Size > 65536 || data.Size % 2 != 0) return IntPtr.Zero;
            var path = Marshal.PtrToStringUni(data.Text, data.Size / 2).TrimEnd('\0');
            if (path.IndexOf('\0') >= 0 || !Path.IsPathRooted(path)) return IntPtr.Zero;

            long id = data.Type.ToInt64();
            if (id == SkinsPath) queryPaths.Skins = path;
            else if (id == SettingsPath) queryPaths.Settings = path;
            else return IntPtr.Zero;

            if (queryPaths.Skins != null && queryPaths.Settings != null) queryReady.TrySetResult(true);
            handled = true;
            return new IntPtr(1);
        }

        private static string Quote(string argument)
        {
            if (String.IsNullOrEmpty(argument) || argument.Any(character => Char.IsControl(character) || character == '"'))
            {
                throw new InvalidOperationException("This file or config name cannot be passed to Rainmeter.");
            }
            return "\"" + argument + "\"";
        }

        private static void StartBinary(string exe, string arguments)
        {
            using (Process.Start(new ProcessStartInfo(exe, arguments)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(exe)
            })) { }
        }

        private static bool IsRainmeter(string path)
        {
            return !String.IsNullOrWhiteSpace(path) &&
                String.Equals(Path.GetFileName(path), "Rainmeter.exe", StringComparison.OrdinalIgnoreCase) &&
                File.Exists(path) && File.Exists(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)), "Rainmeter.dll"));
        }

        private static string ReadRegisteredEngine(RegistryView view)
        {
            using (var hive = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
            using (var key = hive.OpenSubKey(@"SOFTWARE\Rainmeter"))
            {
                var folder = key == null ? null : key.GetValue("") as string;
                return String.IsNullOrWhiteSpace(folder) ? null : Path.Combine(folder, "Rainmeter.exe");
            }
        }

        private static string GetExecutable(uint id)
        {
            try
            {
                using (var process = Process.GetProcessById((int)id)) return process.MainModule.FileName;
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
            catch (Win32Exception) { return null; }
        }

        private static void VisitWindows(Action<IntPtr, uint, string> visit)
        {
            var kind = new StringBuilder(96);
            EnumWindows(delegate (IntPtr window, IntPtr unused)
            {
                if (GetClassName(window, kind, kind.Capacity) == 0) return true;
                string name = kind.ToString();
                if (name != ControlClass && name != TrayClass && name != SkinClass) return true;
                uint pid;
                GetWindowThreadProcessId(window, out pid);
                visit(window, pid, name);
                return true;
            }, IntPtr.Zero);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CopyDataPacket
        {
            public IntPtr Type;
            public int Size;
            public IntPtr Text;
        }

        private delegate bool WindowVisitor(IntPtr window, IntPtr parameter);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(WindowVisitor visitor, IntPtr parameter);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr window, StringBuilder name, int length);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr window, StringBuilder text, int length);
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint id);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string name, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageTimeout(IntPtr window, int message, IntPtr wParam,
            ref CopyDataPacket packet, uint flags, uint timeout, out IntPtr result);
    }
}
