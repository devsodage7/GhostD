using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Markup;

[assembly: AssemblyTitle("ghost|D")]
[assembly: AssemblyProduct("ghost|D")]
[assembly: AssemblyDescription("Desktop workspace for Rainmeter")]
[assembly: AssemblyVersion("0.1.0.0")]

namespace GhostD
{
    internal static class App
    {
        [STAThread]
        private static void Main()
        {
            try
            {
                var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                var studio = new Studio();
                app.Run(studio.Window);
            }
            catch (Exception error)
            {
                MessageBox.Show(error.GetBaseException().Message, "ghost|D could not open",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        internal static Stream Resource(string name)
        {
            var stream = typeof(App).Assembly.GetManifestResourceStream("GhostD." + name);
            if (stream == null) throw new InvalidOperationException("Missing app resource: " + name);
            return stream;
        }

        internal static Window LoadWindow()
        {
            using (var xaml = Resource("Studio.xaml"))
            {
                return (Window)XamlReader.Load(xaml);
            }
        }
    }
}
