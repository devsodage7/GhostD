using System;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Diagnostics;

namespace GhostD
{
    internal sealed class WallpaperCommands : IDisposable
    {
        private const int Limit = 8192;
        private readonly object gate = new object();
        private readonly Dispatcher ui;
        private readonly Func<string[], Task<bool>> apply;
        private NamedPipeServerStream listening;
        private bool disposed;

        internal WallpaperCommands(Dispatcher ui, Func<string[], Task<bool>> apply)
        {
            this.ui = ui;
            this.apply = apply;
            Task.Run((Func<Task>)Listen);
        }

        private static string PipeName()
        {
            using (var identity = WindowsIdentity.GetCurrent())
            using (var process = Process.GetCurrentProcess())
                return "GhostD.Wallpapers." + identity.User.Value + "." + process.SessionId;
        }

        private static PipeSecurity Access()
        {
            using (var identity = WindowsIdentity.GetCurrent())
            {
                var acl = new PipeSecurity();
                acl.SetAccessRuleProtection(true, false);
                acl.AddAccessRule(new PipeAccessRule(identity.User, PipeAccessRights.FullControl, AccessControlType.Allow));
                return acl;
            }
        }

        private async Task Listen()
        {
            string name = PipeName();
            var acl = Access();
            while (true)
            {
                NamedPipeServerStream pipe;
                lock (gate)
                {
                    if (disposed) return;
                    listening = pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous, Limit, 16, acl);
                }
                using (pipe)
                {
                    try
                    {
                        await pipe.WaitForConnectionAsync().ConfigureAwait(false);
                        var read = Receive(pipe);
                        if (await Task.WhenAny(read, Task.Delay(2500)).ConfigureAwait(false) != read) continue;
                        var args = await read.ConfigureAwait(false);
                        if (ui.HasShutdownStarted) return;
                        var call = ui.InvokeAsync(() => apply(args));
                        bool result = await (await call.Task.ConfigureAwait(false)).ConfigureAwait(false);
                        pipe.WriteByte(result ? (byte)1 : (byte)0);
                    }
                    catch (IOException) { }
                    catch (ArgumentException) { }
                    catch (InvalidOperationException) { }
                    catch (OperationCanceledException) { }
                }
            }
        }

        private static async Task<string[]> Receive(Stream stream)
        {
            var size = new byte[4];
            await Read(stream, size).ConfigureAwait(false);
            int length = BitConverter.ToInt32(size, 0);
            if (length < 1 || length > Limit) throw new IOException("Invalid wallpaper command length.");
            var payload = new byte[length];
            await Read(stream, payload).ConfigureAwait(false);
            var arguments = new JavaScriptSerializer { MaxJsonLength = Limit, RecursionLimit = 4 }
                .Deserialize<string[]>(System.Text.Encoding.UTF8.GetString(payload));
            if (arguments == null || arguments.Length > 6) throw new IOException("Invalid wallpaper command.");
            return arguments;
        }

        private static async Task Read(Stream stream, byte[] output)
        {
            int offset = 0;
            while (offset < output.Length)
            {
                int count = await stream.ReadAsync(output, offset, output.Length - offset).ConfigureAwait(false);
                if (count == 0) throw new EndOfStreamException();
                offset += count;
            }
        }

        internal static bool Send(string[] args)
        {
            try
            {
                if (args.Length > 2 && (args[1] == "capture" || (args[1] == "apply" && args[2] != "ridge")))
                    args[2] = WallpaperLibrary.LocalPath(args[2]);
                var payload = System.Text.Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(args));
                if (payload.Length > Limit) return false;
                using (var pipe = new NamedPipeClientStream(".", PipeName(), PipeDirection.InOut, PipeOptions.Asynchronous))
                {
                    pipe.Connect(2500);
                    byte[] length = BitConverter.GetBytes(payload.Length);
                    pipe.Write(length, 0, length.Length);
                    pipe.Write(payload, 0, payload.Length);
                    var answer = new byte[1];
                    var reply = pipe.ReadAsync(answer, 0, 1);
                    return reply.Wait(7000) && reply.Result == 1 && answer[0] == 1;
                }
            }
            catch (Exception error)
            {
                if (error is TimeoutException || error is IOException || error is AggregateException) return false;
                throw;
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                disposed = true;
                if (listening != null) listening.Dispose();
            }
        }
    }

    internal sealed partial class Studio
    {
        internal async Task<bool> RunWallpaperCommand(string[] args)
        {
            if (wallpaper == null || Exiting || args.Length < 2 || args[0] != "--wallpaper") return false;
            try
            {
                int number;
                switch (args[1])
                {
                    case "pause": PauseWallpaper(true); return Wall.Enabled;
                    case "play": PauseWallpaper(false); return Wall.Enabled;
                    case "off": TurnWallpaperOff(); return true;
                    case "next": return NextWallpaper();
                    case "saver": StartWallpaperSaver(); return wallpaperSaver != null;
                    case "quit":
                        QuitAfterReply();
                        return true;
                    case "volume":
                        if (!CommandPercent(args, out number)) return false;
                        Get<Slider>("WallpaperVolume").Value = number;
                        return true;
                    case "seek":
                        return CommandPercent(args, out number) && wallpaper.Seek(number);
                    case "layout":
                        WallpaperLayout layout;
                        if (args.Length != 3 || !Enum.TryParse(args[2], true, out layout) ||
                            !Enum.IsDefined(typeof(WallpaperLayout), layout)) return false;
                        Get<ComboBox>("WallpaperLayout").SelectedIndex = (int)layout;
                        return true;
                    case "capture":
                        if (args.Length != 3) return false;
                        await wallpaper.Capture(WallpaperDisplay(), args[2]);
                        return true;
                    case "forget":
                        if (args.Length != 3) return false;
                        string source = WallpaperLibrary.LocalPath(args[2]);
                        var entry = Wall.Library.Find(x => String.Equals(x.Source, source, StringComparison.OrdinalIgnoreCase));
                        if (entry == null || Wall.SharedItem == entry.Id || Wall.Displays.Exists(x => x.Item == entry.Id)) return false;
                        RemoveWallpaper(entry);
                        return true;
                    case "apply":
                        if (args.Length < 3 || args.Length > 4) return false;
                        string display = WallpaperDisplay();
                        if (args.Length == 4)
                        {
                            if (!Int32.TryParse(args[3], out number) || number < 1 || number > wallpaper.Screens.Length) return false;
                            display = wallpaper.Screens[number - 1].DeviceName;
                        }
                        if (args[2] == "ridge") return ApplyWallpaper(WallpaperLibrary.Ridge, display);
                        var item = await Task.Run(() => WallpaperLibrary.FromFile(args[2]));
                        if (Exiting) return false;
                        item = AddWallpaper(item);
                        RefreshWallpaperList(item);
                        return ApplyWallpaper(item, display);
                    default: return false;
                }
            }
            catch (Exception error) { WallpaperNote("Wallpaper command: " + error.GetBaseException().Message); return false; }
        }

        private static bool CommandPercent(string[] args, out int number)
        {
            number = 0;
            return args.Length == 3 && Int32.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out number) &&
                number >= 0 && number <= 100;
        }

        private void QuitAfterReply() { Window.Dispatcher.BeginInvoke(new Action(Quit), DispatcherPriority.ContextIdle); }
    }
}
