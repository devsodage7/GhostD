using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace GhostD
{
    public sealed class Skin : INotifyPropertyChanged
    {
        private bool active;

        public event PropertyChangedEventHandler PropertyChanged;
        public string Config { get; internal set; }
        public string File { get; internal set; }
        public string FullPath { get; internal set; }
        public bool Active
        {
            get { return active; }
            internal set
            {
                if (active == value) return;
                active = value;
                var handler = PropertyChanged;
                if (handler == null) return;
                handler(this, new PropertyChangedEventArgs("Active"));
                handler(this, new PropertyChangedEventArgs("State"));
            }
        }
        public string Title { get { return Path.GetFileNameWithoutExtension(File); } }
        public string State { get { return Active ? "On desktop" : "Available"; } }
    }

    public sealed class Layout
    {
        public string Name { get; internal set; }
        public string Folder { get; internal set; }
        public string[] Missing { get; internal set; }
        public int Skins { get; internal set; }
        public bool Wallpaper { get; internal set; }
        public bool Readable { get; internal set; }
        public string Title { get { return Name == "@Backup" ? "Previous desktop" : Name; } }
        public string Subtitle
        {
            get
            {
                if (!Readable) return "Could not read layout";
                return Skins + (Skins == 1 ? " active config" : " active configs") +
                    (Wallpaper ? "  ·  Includes wallpaper" : "");
            }
        }
        public string State
        {
            get { return !Readable ? "Unverified" : Missing.Length == 0 ? "Ready" : Missing.Length + " unavailable"; }
        }
    }

    public sealed class Extension
    {
        public string Name { get; internal set; }
        public string Type { get; internal set; }
        public string Location { get; internal set; }
        public string Path { get; internal set; }
    }

    internal sealed class Library
    {
        private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;

        public string SettingsFolder { get; private set; }
        public string SkinsFolder { get; private set; }
        public string LayoutsFolder { get { return Path.Combine(SettingsFolder, "Layouts"); } }
        public string PluginsFolder { get { return Path.Combine(SettingsFolder, "Plugins"); } }
        public string AddonsFolder { get { return Path.Combine(SettingsFolder, "Addons"); } }
        public List<Skin> Skins { get; private set; }
        public List<Layout> Layouts { get; private set; }
        public List<Extension> Extensions { get; private set; }
        public int SkippedFolders { get; private set; }

        private Library()
        {
            Skins = new List<Skin>();
            Layouts = new List<Layout>();
            Extensions = new List<Extension>();
        }

        public static Library Scan(Engine engine, EnginePaths livePaths)
        {
            var result = ForProfile(engine, livePaths);
            result.ScanSkins(Rainmeter.LoadedSkins(engine));
            result.ScanLayouts();
            string program = engine.Folder;
            if (program != null && !SameFolder(program, result.SettingsFolder))
            {
                result.ScanPlugins(Path.Combine(program, "Plugins"), "Engine folder");
            }
            result.ScanPlugins(result.PluginsFolder, SameFolder(program, result.SettingsFolder) ? "Portable engine" : "Profile folder");
            foreach (string addon in result.ListFolder(result.AddonsFolder, true))
            {
                result.Extensions.Add(new Extension { Name = Path.GetFileName(addon), Type = "Add-on", Location = "Profile folder", Path = addon });
            }
            result.Extensions = result.Extensions.OrderBy(extension => extension.Name, Names).ToList();
            return result;
        }

        public static string DefaultSettingsFolder(Engine engine)
        {
            string program = engine.Folder;
            return program != null && File.Exists(Path.Combine(program, "Rainmeter.ini")) ? program :
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Rainmeter");
        }

        public static Library ForProfile(Engine engine, EnginePaths livePaths)
        {
            string settings = livePaths.Settings ?? DefaultSettingsFolder(engine);
            string profile = Path.Combine(settings, "Rainmeter.ini");
            string configured = Ini.ReadFile(profile).Get("Rainmeter", "SkinPath");
            if (configured != null) configured = Environment.ExpandEnvironmentVariables(configured);

            string skins = livePaths.Skins;
            if (skins == null && !String.IsNullOrWhiteSpace(configured) && Path.IsPathRooted(configured) && Directory.Exists(configured))
            {
                skins = configured;
            }
            if (skins == null)
            {
                skins = SameFolder(engine.Folder, settings) ? Path.Combine(settings, "Skins") : Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Rainmeter", "Skins");
            }

            return new Library { SettingsFolder = settings, SkinsFolder = skins };
        }

        public int AddStarterSkins()
        {
            if (!Directory.Exists(SkinsFolder))
            {
                throw new InvalidOperationException("Rainmeter has not created the skin folder. Start the engine first.");
            }

            string suite = EnsureLocalFolder(SkinsFolder, "GhostD");
            var clock = EnsureLocalFolder(suite, "Tide Clock");
            var system = EnsureLocalFolder(suite, "System Pulse");
            return AddResource(clock, "Tide Clock.ini", "Clock.ini") + AddResource(system, "System Pulse.ini", "System.ini");
        }

        public int AddStarterLayouts()
        {
            string layouts = EnsureLocalFolder(SettingsFolder, "Layouts");
            var starter = EnsureLocalFolder(layouts, "GhostD Starter");
            var focus = EnsureLocalFolder(layouts, "GhostD Focus");
            return AddResource(starter, "Rainmeter.ini", "StarterLayout.ini") + AddResource(focus, "Rainmeter.ini", "FocusLayout.ini");
        }

        public void ImportLayout(string file)
        {
            if (!String.Equals(Path.GetFileName(file), "Rainmeter.ini", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Choose the Rainmeter.ini file from a saved layout folder.");
            }

            string folder = Path.GetDirectoryName(file);
            string name = Path.GetFileName(folder);
            if (String.IsNullOrWhiteSpace(name) || name.StartsWith("@", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("This layout folder name is reserved or empty.");
            }
            if (!Ini.ReadFile(file).Sections.Any())
            {
                throw new InvalidDataException("The selected file does not contain any INI sections.");
            }

            Directory.CreateDirectory(LayoutsFolder);
            string destination = Path.Combine(LayoutsFolder, name);
            if (Directory.Exists(destination) || File.Exists(destination))
            {
                throw new InvalidOperationException("A layout named \"" + name + "\" already exists.");
            }

            string staging = Path.Combine(LayoutsFolder, ".ghostd-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            try
            {
                File.Copy(file, Path.Combine(staging, "Rainmeter.ini"));
                string wallpaper = Path.Combine(folder, "Wallpaper.bmp");
                if (File.Exists(wallpaper)) File.Copy(wallpaper, Path.Combine(staging, "Wallpaper.bmp"));
                Directory.Move(staging, destination);
            }
            finally
            {
                if (Directory.Exists(staging))
                {
                    File.Delete(Path.Combine(staging, "Rainmeter.ini"));
                    File.Delete(Path.Combine(staging, "Wallpaper.bmp"));
                    Directory.Delete(staging);
                }
            }
        }

        private static string EnsureLocalFolder(string parent, string name)
        {
            string folder = Path.Combine(parent, name);
            Directory.CreateDirectory(folder);
            if (IsLink(folder)) throw new InvalidOperationException("The starter folder points to another location: " + name);
            return folder;
        }

        private static int AddResource(string folder, string file, string resource)
        {
            string destination = Path.Combine(folder, file);
            if (File.Exists(destination)) return 0;

            string temporary = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var content = App.Resource(resource))
                using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    content.CopyTo(output);
                }
                File.Move(temporary, destination);
                return 1;
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        private void ScanSkins(HashSet<string> loaded)
        {
            var folders = new Stack<KeyValuePair<string, string>>();
            folders.Push(new KeyValuePair<string, string>(Path.GetFullPath(SkinsFolder), ""));
            while (folders.Count > 0)
            {
                var folder = folders.Pop();
                if (folder.Value.Length != 0)
                {
                    foreach (string file in ListFolder(folder.Key, false, "*.ini"))
                    {
                        if (!Names.Equals(Path.GetExtension(file), ".ini")) continue;
                        Skins.Add(new Skin { Config = folder.Value, File = Path.GetFileName(file), FullPath = file, Active = loaded.Contains(file) });
                    }
                }

                foreach (string child in ListFolder(folder.Key, true))
                {
                    string name = Path.GetFileName(child);
                    if (folder.Value.Length == 0 && (Names.Equals(name, "@Backup") || Names.Equals(name, "Backup") || Names.Equals(name, "@Vault"))) continue;
                    if (!folder.Value.Contains("\\") && folder.Value.Length > 0 && Names.Equals(name, "@Resources")) continue;
                    if (IsLink(child)) continue;
                    string config = folder.Value.Length == 0 ? name : folder.Value + "\\" + name;
                    folders.Push(new KeyValuePair<string, string>(child, config));
                }
            }
            Skins = Skins.OrderBy(skin => skin.Config, Names).ThenBy(skin => skin.File, Names).ToList();
        }

        private void ScanLayouts()
        {
            var variants = Skins.GroupBy(skin => skin.Config, Names).ToDictionary(group => group.Key, group => group.Count(), Names);
            foreach (string folder in ListFolder(LayoutsFolder, true).OrderBy(path => path, Names))
            {
                string name = Path.GetFileName(folder);
                if (name.StartsWith(".ghostd-", StringComparison.Ordinal)) continue;
                string file = Path.Combine(folder, "Rainmeter.ini");
                if (!File.Exists(file)) continue;

                var layout = new Layout
                {
                    Folder = folder,
                    Name = name,
                    Wallpaper = File.Exists(Path.Combine(folder, "Wallpaper.bmp")),
                    Missing = new string[0]
                };
                try
                {
                    var ini = Ini.ReadFile(file);
                    var missing = new List<string>();
                    foreach (string section in ini.Sections)
                    {
                        int index;
                        if (!Int32.TryParse(ini.Get(section, "Active"), NumberStyles.Integer, CultureInfo.InvariantCulture, out index) || index <= 0) continue;
                        layout.Skins++;
                        int count;
                        if (!variants.TryGetValue(section, out count) || index > count) missing.Add(section);
                    }
                    layout.Missing = missing.OrderBy(config => config, Names).ToArray();
                    layout.Readable = ini.Sections.Any();
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                Layouts.Add(layout);
            }
        }

        private void ScanPlugins(string folder, string location)
        {
            foreach (string dll in ListFolder(folder, false, "*.dll"))
            {
                if (!Names.Equals(Path.GetExtension(dll), ".dll")) continue;
                Extensions.Add(new Extension { Name = Path.GetFileName(dll), Type = "Plugin DLL", Location = location, Path = dll });
            }
        }

        private string[] ListFolder(string folder, bool subfolders, string pattern = "*")
        {
            if (!Directory.Exists(folder)) return new string[0];
            try
            {
                return subfolders ? Directory.GetDirectories(folder) : Directory.GetFiles(folder, pattern);
            }
            catch (IOException) { SkippedFolders++; return new string[0]; }
            catch (UnauthorizedAccessException) { SkippedFolders++; return new string[0]; }
        }

        public static bool SameFolder(string first, string second)
        {
            return first != null && second != null && Names.Equals(
                Path.GetFullPath(first).TrimEnd('\\'), Path.GetFullPath(second).TrimEnd('\\'));
        }

        private static bool IsLink(string path)
        {
            try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
            catch (IOException) { return true; }
            catch (UnauthorizedAccessException) { return true; }
        }
    }

    internal sealed class Ini
    {
        private readonly Dictionary<string, Dictionary<string, string>> values =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        public IEnumerable<string> Sections { get { return values.Keys; } }

        public string Get(string section, string key)
        {
            Dictionary<string, string> options;
            string value;
            return values.TryGetValue(section, out options) && options.TryGetValue(key, out value) ? value : null;
        }

        public static Ini ReadFile(string file)
        {
            if (!File.Exists(file)) return new Ini();
            using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                try
                {
                    using (var reader = new StreamReader(stream, new UTF8Encoding(false, true), true, 4096, true))
                    {
                        return Parse(reader);
                    }
                }
                catch (DecoderFallbackException)
                {
                    stream.Position = 0;
                    using (var reader = new StreamReader(stream, Encoding.Default)) return Parse(reader);
                }
            }
        }

        public static Ini Parse(TextReader reader)
        {
            var ini = new Ini();
            Dictionary<string, string> current = null;
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                line = line.Trim();
                if (line.Length == 0 || line[0] == ';') continue;
                if (line[0] == '[' && line.EndsWith("]", StringComparison.Ordinal))
                {
                    string section = line.Substring(1, line.Length - 2);
                    current = null;
                    if (!ini.values.ContainsKey(section))
                    {
                        current = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        ini.values.Add(section, current);
                    }
                    continue;
                }
                if (current == null) continue;
                int equals = line.IndexOf('=');
                if (equals <= 0) continue;
                string key = line.Substring(0, equals).Trim();
                string value = line.Substring(equals + 1).Trim();
                if (value.Length >= 2 && (value[0] == '"' || value[0] == '\'') && value[0] == value[value.Length - 1])
                {
                    value = value.Substring(1, value.Length - 2);
                }
                if (!current.ContainsKey(key)) current.Add(key, value);
            }
            return ini;
        }
    }
}
