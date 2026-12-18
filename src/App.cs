using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Markup;

[assembly: AssemblyTitle("ghost|D")]
[assembly: AssemblyProduct("ghost|D")]
[assembly: AssemblyCompany("Devraj Sodage")]
[assembly: AssemblyCopyright("Copyright (c) 2026 Devraj Arun Sodage")]
[assembly: AssemblyDescription("Desktop widgets, wallpapers, taskbar styling and workspaces")]
[assembly: AssemblyVersion("0.9.1.0")]
[assembly: AssemblyFileVersion("0.9.1.0")]
[assembly: AssemblyInformationalVersion("0.9.1")]
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace GhostD
{
    internal static class App
    {
        [STAThread]
        private static void Main(string[] args)
        {
            WallpaperWebFiles.Register();
            if (args.Length == 1 && (args[0] == "--saver" || args[0].Equals("/s", StringComparison.OrdinalIgnoreCase)))
            {
                WallpaperSaver.Run(new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown });
                return;
            }
            if (args.Length > 0 && (args[0] == "--exit" || args[0] == "/exit"))
            {
                RequestExit();
                return;
            }
            bool command = args.Length > 1 && args[0] == "--wallpaper";
            bool startup = args.Length > 0 && (args[0] == "--startup" || args[0] == "/startup");
            bool first;
            using (var wake = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\GhostD.Studio", out first))
            {
                if (!first)
                {
                    if (command) Environment.ExitCode = WallpaperCommands.Send(args) ? 0 : 1;
                    else if (!startup) wake.Set();
                    return;
                }
                using (var exit = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\GhostD.Exit"))
                using (var instance = new Mutex(true, @"Local\GhostD.Studio.Instance"))
                {
                    try
                    {
                        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                        app.Resources = Read<ResourceDictionary>("Faces.xaml");
                        using (var studio = new Studio())
                        using (var commands = new WallpaperCommands(app.Dispatcher, studio.RunWallpaperCommand))
                        {
                            var listener = ThreadPool.RegisterWaitForSingleObject(wake, delegate
                            {
                                app.Dispatcher.BeginInvoke(new Action(studio.Open));
                            }, null, Timeout.Infinite, false);
                            var exitListener = ThreadPool.RegisterWaitForSingleObject(exit, delegate
                            {
                                app.Dispatcher.BeginInvoke(new Action(studio.Quit));
                            }, null, Timeout.Infinite, false);
                            app.SessionEnding += delegate { studio.Quit(); };
                            try
                            {
                                if (startup) studio.StartHidden();
                                else studio.Open();
                                if (command) app.Dispatcher.BeginInvoke(new Action(async delegate
                                {
                                    Environment.ExitCode = await studio.RunWallpaperCommand(args) ? 0 : 1;
                                }));
                                app.Run();
                            }
                            finally
                            {
                                exitListener.Unregister(null);
                                listener.Unregister(null);
                            }
                        }
                    }
                    catch (Exception error)
                    {
                        MessageBox.Show(error.GetBaseException().Message, "ghost|D", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
        }

        private static void RequestExit()
        {
            try
            {
                using (var exit = EventWaitHandle.OpenExisting(@"Local\GhostD.Exit")) exit.Set();
            }
            catch (WaitHandleCannotBeOpenedException) { return; }
            catch (UnauthorizedAccessException) { return; }
            try
            {
                using (var instance = Mutex.OpenExisting(@"Local\GhostD.Studio.Instance"))
                {
                    bool acquired = false;
                    try { acquired = instance.WaitOne(8000); }
                    catch (AbandonedMutexException) { acquired = true; }
                    if (acquired) instance.ReleaseMutex();
                }
            }
            catch (WaitHandleCannotBeOpenedException) { }
            catch (UnauthorizedAccessException) { }
        }

        internal static T Read<T>(string name)
        {
            using (Stream stream = typeof(App).Assembly.GetManifestResourceStream("GhostD." + name))
            {
                if (stream == null) throw new FileNotFoundException("Missing view: " + name);
                return (T)XamlReader.Load(stream);
            }
        }
    }
}
