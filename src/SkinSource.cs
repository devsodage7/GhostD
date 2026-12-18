using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Serialization;

namespace GhostD
{
    public sealed class SkinItem
    {
        internal const int Limit = 24;
        [XmlAttribute] public string Id, Source, Entry, Name;
        internal SkinView View;
        internal string Error;

        internal static bool ValidId(string value)
        {
            Guid id;
            return Guid.TryParseExact(value, "N", out id) && id.ToString("N") == value;
        }

        internal bool Valid()
        {
            return ValidId(Id) && !String.IsNullOrWhiteSpace(Name) && Name.Length <= 100 &&
                SkinSource.LocalFile(Source) && SkinSource.Safe(Entry) &&
                Entry.EndsWith(".ini", StringComparison.OrdinalIgnoreCase);
        }

        internal Tile Placement(int index)
        {
            return new Tile { Id = Kind.Skin, SkinId = Id, X = .5, Y = .18 + .16 * (index % 5) };
        }
    }

    // Only the selected file and its local visual resources are read. Archive names
    // are lookup keys; none are used as extraction paths.
    internal sealed class SkinSource : IDisposable
    {
        private readonly Dictionary<string, ZipArchiveEntry> entries =
            new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        private readonly ZipArchive zip;
        private readonly string source, folder;
        private int remaining = 32 * 1024 * 1024;
        private static readonly StringComparison IgnoreCase = StringComparison.OrdinalIgnoreCase;

        internal static bool LocalFile(string path)
        {
            if (String.IsNullOrWhiteSpace(path) || path.Length > 512 || path.Length < 4 || !Char.IsLetter(path[0]) ||
                path[1] != ':' || path[2] != '\\' || path.IndexOf(':', 2) >= 0 || !Safe(path.Substring(3))) return false;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            return ext == ".ini" || ext == ".rmskin" || ext == ".zip";
        }

        internal static bool Safe(string name)
        {
            if (String.IsNullOrWhiteSpace(name) || name.Length > 510) return false;
            foreach (var part in name.Split('/', '\\'))
            {
                if (part.Length == 0 || part.Length > 200 || part.EndsWith(".") || part.EndsWith(" ") ||
                    part.StartsWith(".env", IgnoreCase) || part.Equals(".secrets", IgnoreCase) ||
                    part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || WallpaperLibrary.IsDeviceName(part)) return false;
            }
            return true;
        }

        internal SkinSource(string path)
        {
            if (!LocalFile(path)) throw new InvalidDataException("Choose a local .rmskin, .zip or .ini file.");
            source = path;
            var file = new FileInfo(path);
            if (!file.Exists) throw new FileNotFoundException("The skin file is missing. Restore it and click Reload.");
            if (file.Length > 64 * 1024 * 1024) throw new InvalidDataException("Choose a skin smaller than 64 MB.");
            if (path.EndsWith(".ini", IgnoreCase))
            {
                folder = file.DirectoryName;
                return;
            }
            zip = ZipFile.OpenRead(path);
            try
            {
                if (zip.Entries.Count > 2048) throw new InvalidDataException("Too many files in this skin.");
                foreach (var fileEntry in zip.Entries)
                {
                    string key = fileEntry.FullName.Replace('\\', '/');
                    if (key.StartsWith("./", StringComparison.Ordinal)) key = key.Substring(2);
                    if (!Safe(key.TrimEnd('/'))) throw new InvalidDataException("Unsafe path in this skin package.");
                    if (key.EndsWith("/")) continue;
                    if (entries.ContainsKey(key)) throw new InvalidDataException("Duplicate path in this skin package.");
                    entries.Add(key, fileEntry);
                }
            }
            catch { zip.Dispose(); throw; }
        }

        internal IEnumerable<SkinItem> Candidates()
        {
            IEnumerable<string> names = new[] { Path.GetFileName(source) };
            if (zip != null)
            {
                names = entries.Keys.Where(x => x.EndsWith(".ini", IgnoreCase) &&
                    !x.Split('/').Any(part => part.StartsWith("@") || part.Equals("Layouts", IgnoreCase) ||
                        part.Equals("Plugins", IgnoreCase) || part.Equals("Themes", IgnoreCase)) &&
                    !Path.GetFileName(x).Equals("RMSKIN.ini", IgnoreCase) &&
                    !Path.GetFileName(x).Equals("Rainmeter.ini", IgnoreCase));
                if (names.Any(x => x.StartsWith("Skins/", IgnoreCase)))
                    names = names.Where(x => x.StartsWith("Skins/", IgnoreCase));
                names = names.OrderBy(x => x, StringComparer.OrdinalIgnoreCase);
            }
            foreach (string name in names)
            {
                string title = Path.GetFileNameWithoutExtension(name);
                string suite = Root(name).TrimEnd('/').Split('/').Last();
                if (suite.Length != 0 && !suite.Equals(title, IgnoreCase)) title = suite + " · " + title;
                if (title.Length > 100) title = title.Substring(0, Char.IsHighSurrogate(title[99]) ? 99 : 100);
                yield return new SkinItem { Source = source, Entry = name, Id = Guid.NewGuid().ToString("N"), Name = title };
            }
        }

        private string Root(string name)
        {
            if (zip == null) return "";
            if (entries.Keys.Any(x => x.StartsWith("@Resources/", IgnoreCase))) return "";
            string prefix = "";
            foreach (var part in name.Split('/').Reverse().Skip(1).Reverse())
            {
                prefix += part + "/";
                if (entries.Keys.Any(x => x.StartsWith(prefix + "@Resources/", IgnoreCase))) return prefix;
            }
            string[] parts = name.Split('/');
            int count = parts[0].Equals("Skins", IgnoreCase) ? 2 : 1;
            return parts.Length > count ? String.Join("/", parts.Take(count)) + "/" : "";
        }

        internal SkinConfig Load(SkinItem item)
        {
            if (!item.Valid() || !item.Source.Equals(source, IgnoreCase) ||
                (zip == null && !item.Entry.Equals(Path.GetFileName(source), IgnoreCase)))
                throw new InvalidDataException("Invalid skin file.");
            return new SkinConfig(this, item.Entry, Root(item.Entry));
        }

        internal byte[] Read(string name, int limit)
        {
            if (!Safe(name)) throw new InvalidDataException("The skin references a file outside its folder.");
            if (zip != null)
            {
                ZipArchiveEntry entry;
                if (!entries.TryGetValue(name, out entry)) return null;
                using (var input = entry.Open()) return ReadBytes(input, entry.Length, limit);
            }
            var root = folder;
            if (name.StartsWith("@Resources/", IgnoreCase) && !Directory.Exists(Path.Combine(root, "@Resources")))
            {
                // A loose INI is often one folder below the suite's @Resources.
                var parent = Directory.GetParent(root);
                if (parent != null && Safe(parent.Name) && Directory.Exists(Path.Combine(parent.FullName, "@Resources")))
                    root = parent.FullName;
            }
            string path = root;
            foreach (var piece in name.Split('/'))
            {
                path = Path.Combine(path, piece);
                if (!File.Exists(path) && !Directory.Exists(path)) return null;
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Linked files are not supported inside skins.");
            }
            using (var input = File.OpenRead(path)) return ReadBytes(input, input.Length, limit);
        }

        private byte[] ReadBytes(Stream input, long length, int limit)
        {
            if (length < 0 || length > limit || length > remaining)
                throw new InvalidDataException("The skin exceeds the resource size limit.");
            remaining -= (int)length;
            var bytes = new byte[(int)length];
            for (int pos = 0; pos < bytes.Length;)
            {
                int read = input.Read(bytes, pos, bytes.Length - pos);
                if (read <= 0) throw new InvalidDataException("Incomplete skin resource.");
                pos += read;
            }
            if (input.ReadByte() != -1) throw new InvalidDataException("Invalid skin resource length.");
            return bytes;
        }

        internal static string Decode(byte[] bytes)
        {
            try
            {
                using (var reader = new StreamReader(new MemoryStream(bytes), new UTF8Encoding(false, true), true))
                    return reader.ReadToEnd();
            }
            catch (DecoderFallbackException) { return Encoding.Default.GetString(bytes); }
        }

        public void Dispose() { if (zip != null) zip.Dispose(); }
    }
}
