using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace GhostD
{
    internal sealed class SkinPackage
    {
        public string File { get; private set; }
        public string Name { get; private set; }
        public string Author { get; private set; }
        public string Version { get; private set; }
        public string MinimumRainmeter { get; private set; }
        public bool HasManifest { get; private set; }
        public int Skins { get; private set; }
        public int Layouts { get; private set; }
        public int Plugins { get; private set; }
        public int Addons { get; private set; }
        public int Scripts { get; private set; }
        public int Programs { get; private set; }
        public string[] Contents { get; private set; }

        public static SkinPackage Inspect(string file)
        {
            if (!String.Equals(Path.GetExtension(file), ".rmskin", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("Only Rainmeter .rmskin packages can be opened here.");
            }

            var result = new SkinPackage { File = file, Name = Path.GetFileNameWithoutExtension(file) };
            var skinFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var layouts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var addons = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var contents = new List<string>();

            using (var zip = ZipFile.OpenRead(file))
            {
                foreach (var entry in zip.Entries)
                {
                    string path = entry.FullName.Replace('\\', '/').Trim('/');
                    if (String.IsNullOrEmpty(entry.Name) || entry.FullName.EndsWith("\\", StringComparison.Ordinal)) continue;
                    var pieces = path.Split('/');
                    var extension = Path.GetExtension(path).ToLowerInvariant();
                    var root = pieces[0].ToLowerInvariant();
                    if (pieces.Length == 1 && (root == "rmskin.ini" || root == "rainstaller.cfg") && !result.HasManifest)
                    {
                        result.ReadManifest(entry, root == "rmskin.ini" ? "rmskin" : "Rainstaller");
                        continue;
                    }
                    if (pieces.Length >= 3 && root == "skins") skinFolders.Add(pieces[1]);
                    if (pieces.Length >= 3 && (root == "layouts" || root == "themes")) layouts.Add(pieces[1]);
                    if (pieces.Length >= 3 && root == "addons") addons.Add(pieces[1]);
                    if (extension == ".dll") result.Plugins++;
                    if (extension == ".lua" || extension == ".luac") result.Scripts++;
                    if (extension == ".exe" || extension == ".cmd" || extension == ".bat" || extension == ".ps1" ||
                        extension == ".vbs" || extension == ".js" || extension == ".lnk") result.Programs++;

                    if (contents.Count < 12)
                    {
                        contents.Add(String.Concat(path.Where(character => !Char.IsControl(character))));
                    }
                }
                result.Skins = skinFolders.Count;
                result.Layouts = layouts.Count;
                result.Addons = addons.Count;
                result.Contents = contents.ToArray();
            }
            return result;
        }

        private void ReadManifest(ZipArchiveEntry entry, string section)
        {
            if (entry.Length > 64 * 1024) return;
            using (var stream = entry.Open())
            using (var reader = new StreamReader(stream, Encoding.Default, true))
            {
                var buffer = new char[64 * 1024];
                int read = reader.ReadBlock(buffer, 0, buffer.Length);
                if (reader.Peek() >= 0) return;
                using (var text = new StringReader(new String(buffer, 0, read)))
                {
                    var manifest = Ini.Parse(text);
                    HasManifest = manifest.Sections.Contains(section, StringComparer.OrdinalIgnoreCase);
                    if (!HasManifest) return;
                    Name = manifest.Get(section, "Name") ?? Name;
                    Author = manifest.Get(section, "Author");
                    Version = manifest.Get(section, "Version");
                    MinimumRainmeter = manifest.Get(section, "MinimumRainmeter");
                }
            }
        }
    }
}
