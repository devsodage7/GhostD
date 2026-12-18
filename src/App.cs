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
[assembly: AssemblyVersion("0.8.0.0")]
[assembly: AssemblyFileVersion("0.8.0.0")]
[assembly: AssemblyInformationalVersion("0.8.0")]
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
            bool command = args.Length > 1 && args[0] == "--wallpaper";
            bool first;
            using (var wake = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\GhostD.Studio", out first))
            {
                if (!first)
                {
                    if (command) Environment.ExitCode = WallpaperCommands.Send(args) ? 0 : 1;
                    else wake.Set();
                    return;
                }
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
                        try
                        {
                            studio.Open();
                            if (command) app.Dispatcher.BeginInvoke(new Action(async delegate
                            {
                                Environment.ExitCode = await studio.RunWallpaperCommand(args) ? 0 : 1;
                            }));
                            app.Run();
                        }
                        finally { listener.Unregister(null); }
                    }
                }
                catch (Exception error)
                {
                    MessageBox.Show(error.GetBaseException().Message, "ghost|D", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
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
