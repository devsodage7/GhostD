using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace GhostD
{
    internal sealed class WallpaperProgram : HwndHost
    {
        private readonly string path, accepted;
        private readonly Action<string> fail;
        private readonly DispatcherTimer check = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        private IntPtr host, child, job, process;
        private uint pid;
        private DateTime deadline;
        private bool wanted;

        internal WallpaperProgram(string path, string accepted, Action<string> fail)
        {
            this.path = path;
            this.accepted = accepted;
            this.fail = fail;
            check.Tick += FindChild;
        }

        internal static string Fingerprint(string path)
        {
            using (var file = File.OpenRead(path)) return Fingerprint(file);
        }

        private static string Fingerprint(Stream stream)
        {
            using (var hash = SHA256.Create()) return Convert.ToBase64String(hash.ComputeHash(stream));
        }

        protected override HandleRef BuildWindowCore(HandleRef parent)
        {
            host = CreateWindowEx(0x08000020, "Static", "", 0x56000000, 0, 0, 1, 1,
                parent.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (host == IntPtr.Zero) throw new Win32Exception();
            if (wanted) Dispatcher.BeginInvoke(new Action(delegate { if (wanted) Play(true); }));
            return new HandleRef(this, host);
        }

        protected override void DestroyWindowCore(HandleRef window)
        {
            Stop();
            DestroyWindow(window.Handle);
            host = IntPtr.Zero;
        }

        internal void Play(bool play)
        {
            wanted = play;
            if (!wanted) { Stop(); return; }
            if (host == IntPtr.Zero || job != IntPtr.Zero) return;
            try
            {
                using (var file = File.OpenRead(path))
                {
                    if (Fingerprint(file) != accepted)
                        throw new InvalidOperationException("The application file changed. Apply it again to approve this version.");
                    Start();
                }
            }
            catch (Exception error) { Stop(); fail(error.GetBaseException().Message); }
        }

        private void Start()
        {
            job = CreateJobObject(IntPtr.Zero, null);
            if (job == IntPtr.Zero) throw new Win32Exception();
            var limits = new JobLimits();
            limits.Basic.Flags = 0x00002000;
            if (!SetInformationJobObject(job, 9, ref limits, (uint)Marshal.SizeOf(typeof(JobLimits)))) throw new Win32Exception();
            var startup = new Startup { Size = (uint)Marshal.SizeOf(typeof(Startup)), Flags = 1, Show = 0 };
            ProcessInfo info;
            if (!CreateProcess(path, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, false, 4, IntPtr.Zero, Path.GetDirectoryName(path),
                ref startup, out info)) throw new Win32Exception();
            process = info.Process;
            pid = info.Id;
            try
            {
                if (!AssignProcessToJobObject(job, process))
                {
                    int error = Marshal.GetLastWin32Error();
                    TerminateProcess(process, 1);
                    throw new Win32Exception(error);
                }
                if (ResumeThread(info.Thread) == UInt32.MaxValue) throw new Win32Exception();
            }
            finally { CloseHandle(info.Thread); }
            deadline = DateTime.UtcNow.AddSeconds(12);
            check.Start();
        }

        private void FindChild(object sender, EventArgs e)
        {
            if (!wanted || host == IntPtr.Zero || WaitForSingleObject(process, 0) == 0)
            {
                Stop();
                if (wanted) fail("The application closed before it could be used as a wallpaper.");
                return;
            }
            if (child != IntPtr.Zero && DesktopLayer.IsWindow(child))
            {
                check.Interval = TimeSpan.FromSeconds(1);
                return;
            }
            child = IntPtr.Zero;
            EnumWindows(delegate(IntPtr hwnd, IntPtr context)
            {
                uint owner;
                DesktopLayer.GetWindowThreadProcessId(hwnd, out owner);
                if (owner != pid || GetWindow(hwnd, 4) != IntPtr.Zero) return true;
                NativeRect bounds;
                if (!GetWindowRect(hwnd, out bounds) || bounds.Right - bounds.Left < 100 || bounds.Bottom - bounds.Top < 100)
                    return true;
                child = hwnd;
                return false;
            }, IntPtr.Zero);
            if (child != IntPtr.Zero)
            {
                SetWindowLong(child, -16, 0x46000000);
                SetParent(child, host);
                if (DesktopLayer.GetParent(child) == host)
                {
                    ResizeChild();
                    ShowWindow(child, 4);
                    return;
                }
                Stop();
                fail("This application's window could not be attached. Use a normal, non-elevated windowed app.");
            }
            else if (DateTime.UtcNow >= deadline)
            {
                Stop();
                fail("This app did not open a supported window within twelve seconds.");
            }
        }

        protected override void OnWindowPositionChanged(Rect rect)
        {
            base.OnWindowPositionChanged(rect);
            ResizeChild();
        }

        private void ResizeChild()
        {
            NativeRect bounds;
            if (child != IntPtr.Zero && GetClientRect(host, out bounds))
                MoveWindow(child, 0, 0, bounds.Right, bounds.Bottom, true);
        }

        private void Stop()
        {
            check.Stop();
            check.Interval = TimeSpan.FromMilliseconds(150);
            if (job != IntPtr.Zero) CloseHandle(job);
            if (process != IntPtr.Zero) CloseHandle(process);
            process = job = child = IntPtr.Zero;
            pid = 0;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        private struct Startup
        {
            public uint Size;
            public IntPtr Reserved, Desktop, Title;
            public uint X, Y, Width, Height, Cols, Rows, Fill, Flags;
            public ushort Show, ReservedCount;
            public IntPtr ReservedBytes, StdIn, StdOut, StdError;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct ProcessInfo { public IntPtr Process, Thread; public uint Id, ThreadId; }
        [StructLayout(LayoutKind.Sequential)]
        private struct BasicLimits
        {
            public long ProcessTime, JobTime;
            public uint Flags;
            public UIntPtr WorkingMin, WorkingMax;
            public uint ProcessCount;
            public UIntPtr Affinity;
            public uint Priority, Schedule;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct JobLimits
        {
            public BasicLimits Basic;
            public ulong ReadOps, WriteOps, OtherOps, BytesRead, BytesWritten, OtherBytes;
            public UIntPtr ProcessMemory, JobMemory, PeakProcess, PeakJob;
        }
        private delegate bool WindowVisitor(IntPtr hwnd, IntPtr context);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateWindowEx(int ex, string type, string name, int flags, int x, int y, int w, int h,
            IntPtr parent, IntPtr menu, IntPtr instance, IntPtr arguments);
        [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool EnumWindows(WindowVisitor visitor, IntPtr context);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, int relation);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hwnd, out NativeRect rect);
        [DllImport("user32.dll")] private static extern bool MoveWindow(IntPtr hwnd, int x, int y, int w, int h, bool paint);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int how);
        [DllImport("user32.dll")] private static extern IntPtr SetParent(IntPtr child, IntPtr parent);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateJobObject(IntPtr attributes, string name);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetInformationJobObject(IntPtr job, int type, ref JobLimits limits, uint length);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern uint ResumeThread(IntPtr thread);
        [DllImport("kernel32.dll")] private static extern bool TerminateProcess(IntPtr process, uint code);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(IntPtr handle, uint time);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CreateProcess(string application, IntPtr command, IntPtr processAttributes, IntPtr threadAttributes,
            bool inherit, uint flags, IntPtr environment, string directory, ref Startup startup, out ProcessInfo info);
    }
}
