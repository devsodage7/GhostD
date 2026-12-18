using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace GhostD.CandidateQa
{
    internal static class PortableCandidateTests
    {
        private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;

        private static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
            Console.WriteLine("PASS artifact: " + message);
        }

        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                using (var zip = ZipFile.OpenRead(args[0]))
                {
                    var names = new HashSet<string>(zip.Entries.Select(x => x.FullName.Replace('\\', '/')), StringComparer.Ordinal);
                    var expected = new[] { "GhostD.exe", "README.md", "LICENSE", "CHANGELOG.md",
                        "SECURITY.md", "PRIVACY.md", "THIRD-PARTY-NOTICES.md",
                        "docs/RELEASE-VERIFICATION.md", "src/web/LICENSE.txt" };
                    Check(zip.Entries.Count == expected.Length && names.SetEquals(expected), "portable ZIP has only intended entries");
                    zip.Entries.Single(e => e.FullName == "GhostD.exe").ExtractToFile(args[1]);
                }
                var version = FileVersionInfo.GetVersionInfo(args[1]);
                Check(version.FileVersion == "0.9.3.0", "extracted executable file version matches the candidate");
                using (var file = new BinaryReader(File.OpenRead(args[1])))
                {
                    Check(file.ReadUInt16() == 0x5a4d, "extracted executable has a DOS header");
                    file.BaseStream.Position = 0x3c;
                    file.BaseStream.Position = file.ReadUInt32();
                    Check(file.ReadUInt32() == 0x4550 && file.ReadUInt16() == 0x8664, "extracted executable is Windows PE x64");
                }

                // Load the packaged assembly without running its entry point, starting a WSL guest,
                // opening a visible window or using the runner account's real settings folder.
                var image = Assembly.LoadFrom(args[1]);
                Check(image.GetName().Version == new Version(0, 9, 3, 0), "assembly version matches the candidate");
                var read = image.GetType("GhostD.App", true).GetMethod("Read", Static);
                var app = new Application();
                app.Resources = (ResourceDictionary)read.MakeGenericMethod(typeof(ResourceDictionary))
                    .Invoke(null, new object[] { "Faces.xaml" });
                var studio = (Window)read.MakeGenericMethod(typeof(Window)).Invoke(null, new object[] { "Studio.xaml" });
                Check(studio.FindName("WorkspacesTab") is RadioButton && studio.FindName("WorkspacesPage") is ScrollViewer
                    && studio.FindName("WorkspaceInstalled") is ListBox && studio.FindName("WorkspaceLaunch") is Button,
                    "embedded Studio resources parse and expose Workspace controls (no desktop launch)");

                var decode = image.GetType("GhostD.WindowsWorkspaceProcess", true).GetMethod("Decode", Static);
                const string sample = "Fixture \u65e5\u672c\u8a9e\r\n";
                var decoded = (string)decode.Invoke(null, new object[] { Encoding.Unicode.GetBytes(sample) });
                Check(decoded == sample, "packaged WSL decoder handles UTF-16LE fixture");

                var pinType = image.GetType("GhostD.WorkspacePins", true);
                var folder = Path.GetDirectoryName(args[1]);
                var fixture = Path.Combine(folder, "workspaces.xml");
                var legacy = Path.Combine(folder, "desk.xml");
                File.WriteAllText(legacy, "isolated-compatible-settings-fixture");
                Func<object> open = () => Activator.CreateInstance(pinType, Instance, null, new object[] { fixture }, null);
                var store = open();
                pinType.GetMethod("Save", Instance).Invoke(store, new object[] { new[] { "Fixture Linux" } });
                var list = (IEnumerable)pinType.GetMethod("Load", Instance).Invoke(open(), null);
                Check(list.Cast<string>().SequenceEqual(new[] { "Fixture Linux" }) &&
                    File.ReadAllText(legacy) == "isolated-compatible-settings-fixture",
                    "packaged favourites survive reload without touching the legacy fixture");
                Console.WriteLine("NOT RUN: real desktop interaction, real WSL, desktop regressions and performance");
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error.GetBaseException().Message);
                return 1;
            }
        }
    }
}
