using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Xml.Serialization;

namespace GhostD
{
    public enum WallpaperKind { Scene, Picture, Gif, Video, Web, Link, Shader, Program }
    public enum WallpaperLayout { PerDisplay, Duplicate, Span }
    public enum WallpaperFit { Fill, Fit, Stretch }

    public sealed class WallpaperItem
    {
        [XmlAttribute] public string Id;
        [XmlAttribute] public string Name;
        [XmlAttribute] public string Source;
        [XmlAttribute] public WallpaperKind Kind;
        [XmlAttribute] public bool Favourite;
        [XmlAttribute] public bool ShareReadings;
        [XmlAttribute] public bool Interactive;

        public override string ToString() { return Name; }
    }

    public sealed class WallpaperAssignment
    {
        [XmlAttribute] public string Display;
        [XmlAttribute] public string Item;
    }

    public sealed class WallpaperOptions
    {
        [XmlAttribute] public bool Enabled;
        [XmlAttribute] public string SharedItem = WallpaperLibrary.Ridge.Id;
        [XmlAttribute] public WallpaperLayout Layout;
        [XmlAttribute] public WallpaperFit Fit;
        [XmlAttribute] public int Volume;
        [XmlAttribute] public bool PauseFullscreen = true;
        [XmlAttribute] public bool PauseMaximized;
        [XmlAttribute] public bool PauseOnBattery = true;
        [XmlAttribute] public bool MuteWhileWorking;
        [XmlAttribute] public int RotateMinutes;
        [XmlAttribute] public int SaverMinutes;
        [XmlAttribute] public string PauseApps;
        [XmlArrayItem("Wallpaper")] public List<WallpaperItem> Library = new List<WallpaperItem>();
        [XmlArrayItem("Display")] public List<WallpaperAssignment> Displays = new List<WallpaperAssignment>();
        [XmlArrayItem("Playlist")] public List<WallpaperPlaylist> Playlists = new List<WallpaperPlaylist>();

        private static readonly XmlSerializer Xml = new XmlSerializer(typeof(WallpaperOptions));
        internal static readonly string PathName = Path.Combine(Files.Folder, "wallpapers.xml");

        internal static WallpaperOptions Load(string path)
        {
            if (!File.Exists(path)) return new WallpaperOptions();
            var value = (WallpaperOptions)Files.Read(path, Xml, 2 * 1024 * 1024);
            if (value == null) throw new InvalidDataException("The wallpaper profile is empty.");
            value.Check();
            return value;
        }

        internal void Save(string path) { Files.Write(path, this, Xml); }

        private void Check()
        {
            if (Library == null || Displays == null || Library.Count > 120 || Displays.Count > 32)
                throw new InvalidDataException("The wallpaper profile exceeds its library limits.");
            var ids = new HashSet<string>(StringComparer.Ordinal) { WallpaperLibrary.Ridge.Id };
            Library.RemoveAll(item => item == null || !WallpaperLibrary.ValidItem(item) || !ids.Add(item.Id));
            var displayIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Displays.RemoveAll(item => item == null || String.IsNullOrEmpty(item.Display) || item.Display.Length > 96 ||
                String.IsNullOrEmpty(item.Item) || !ids.Contains(item.Item) || !displayIds.Add(item.Display));
            if (String.IsNullOrEmpty(SharedItem) || !ids.Contains(SharedItem)) SharedItem = WallpaperLibrary.Ridge.Id;
            if (!Enum.IsDefined(typeof(WallpaperLayout), Layout)) Layout = WallpaperLayout.PerDisplay;
            if (!Enum.IsDefined(typeof(WallpaperFit), Fit)) Fit = WallpaperFit.Fill;
            Volume = Math.Max(0, Math.Min(100, Volume));
            RotateMinutes = Math.Max(0, Math.Min(1440, RotateMinutes));
            SaverMinutes = Math.Max(0, Math.Min(120, SaverMinutes));
            PauseApps = WallpaperLibrary.AppList(PauseApps);
            if (Playlists == null) Playlists = new List<WallpaperPlaylist>();
            if (Playlists.Count > WallpaperPlaylists.MaxPlaylists)
                throw new InvalidDataException("The wallpaper profile exceeds its playlist limits.");
            var libraryIds = new HashSet<string>(Library.Select(item => item.Id), StringComparer.Ordinal);
            var playlists = new List<WallpaperPlaylist>();
            var slots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var playlist in Playlists)
            {
                if (playlist == null || String.IsNullOrEmpty(playlist.Display) || playlist.Display.Length > 96 ||
                    !slots.Add(playlist.Display)) continue;
                playlist.Check(libraryIds);
                playlists.Add(playlist);
            }
            Playlists = playlists;
        }

        internal WallpaperItem Find(string id)
        {
            return id == WallpaperLibrary.Ridge.Id ? WallpaperLibrary.Ridge : Library.Find(item => item.Id == id);
        }

        internal WallpaperItem ForDisplay(string display)
        {
            var assignment = Displays.Find(item => String.Equals(item.Display, display, StringComparison.OrdinalIgnoreCase));
            return assignment == null ? null : Find(assignment.Item);
        }

        internal void Assign(string display, WallpaperItem item)
        {
            SharedItem = item.Id;
            if (Layout != WallpaperLayout.PerDisplay) return;
            Displays.RemoveAll(x => String.Equals(x.Display, display, StringComparison.OrdinalIgnoreCase));
            Displays.Add(new WallpaperAssignment { Display = display, Item = item.Id });
        }

        internal WallpaperPlaylist PlaylistFor(string slot)
        {
            if (String.IsNullOrEmpty(slot)) return null;
            return Playlists.Find(p => p != null && String.Equals(p.Display, slot, StringComparison.OrdinalIgnoreCase));
        }

        internal WallpaperPlaylist EnsurePlaylist(string slot)
        {
            var playlist = PlaylistFor(slot);
            if (playlist != null) return playlist;
            if (Playlists.Count >= WallpaperPlaylists.MaxPlaylists || String.IsNullOrEmpty(slot) || slot.Length > 96) return null;
            playlist = new WallpaperPlaylist { Display = slot };
            Playlists.Add(playlist);
            return playlist;
        }

        internal bool HasPlaylistRotation()
        {
            return Playlists.Any(p => p != null && p.Minutes > 0 && p.Items != null && p.Items.Count > 0);
        }
    }

    internal static class WallpaperLibrary
    {
        internal static readonly WallpaperItem Ridge = new WallpaperItem
        {
            Id = "ridge", Name = "Ghats at dusk", Kind = WallpaperKind.Scene
        };
        private const long PackageLimit = 512L * 1024 * 1024;
        private const int MetadataLimit = 32 * 1024;
        private const string Manifest = "ghost-wallpaper.json";
        private const string ReferenceManifest = "LivelyInfo.json";
        private static readonly string Packages = Path.Combine(Files.Folder, "WallpaperPackages");
        internal const string PickerFilter = "Wallpapers|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.mp4;*.m4v;*.wmv;*.mov;*.avi;*.webm;*.mkv;*.html;*.htm;*.frag;*.zip|All files|*.*";

        internal static WallpaperItem FromFile(string path)
        {
            path = LocalPath(path);
            if (!File.Exists(path)) throw new FileNotFoundException("The wallpaper file could not be found.");
            if (Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase)) return ImportPackage(path);
            return FileItem(path, Guid.NewGuid().ToString("N"), null);
        }

        private static WallpaperItem FileItem(string path, string id, string name)
        {
            WallpaperKind kind;
            if (!TryKind(path, out kind)) throw new InvalidDataException("Choose an image, GIF, video, HTML file, shader or wallpaper ZIP.");
            return new WallpaperItem { Id = id, Name = CleanName(name ?? Path.GetFileNameWithoutExtension(path)), Source = path, Kind = kind };
        }

        private static bool TryKind(string path, out WallpaperKind kind)
        {
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".png": case ".jpg": case ".jpeg": case ".bmp": kind = WallpaperKind.Picture; return true;
                case ".gif": kind = WallpaperKind.Gif; return true;
                case ".wmv": case ".avi": case ".mp4": case ".m4v": case ".mov": case ".webm": case ".mkv":
                    kind = WallpaperKind.Video; return true;
                case ".html": case ".htm": kind = WallpaperKind.Web; return true;
                case ".frag": kind = WallpaperKind.Shader; return true;
                default: kind = WallpaperKind.Scene; return false;
            }
        }

        internal static WallpaperItem FromLink(string address)
        {
            Uri uri;
            if (!ValidLink((address ?? "").Trim(), out uri))
                throw new InvalidDataException("Enter an HTTPS address without a username or password.");
            return new WallpaperItem { Id = Guid.NewGuid().ToString("N"), Name = CleanName(uri.Host), Source = uri.AbsoluteUri, Kind = WallpaperKind.Link };
        }

        internal static WallpaperItem FromProgram(string path)
        {
            path = LocalPath(path);
            if (!File.Exists(path) || !Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
                (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Choose the original EXE of a trusted, windowed application.");
            return new WallpaperItem { Id = Guid.NewGuid().ToString("N"), Name = CleanName(Path.GetFileNameWithoutExtension(path)),
                Kind = WallpaperKind.Program, Source = path };
        }

        internal static bool ValidLink(string value, out Uri uri)
        {
            uri = null;
            return value != null && value.Length <= 2048 && Uri.TryCreate(value, UriKind.Absolute, out uri) &&
                uri.Scheme == Uri.UriSchemeHttps && !String.IsNullOrEmpty(uri.Host) && String.IsNullOrEmpty(uri.UserInfo);
        }

        internal static string LocalPath(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) throw new InvalidDataException("Choose a local wallpaper file.");
            string full = Path.GetFullPath(path);
            if (full.Length < 3 || full[1] != ':' || full[2] != Path.DirectorySeparatorChar ||
                full.IndexOf(':', 2) >= 0 || full.StartsWith(@"\\", StringComparison.Ordinal))
                throw new InvalidDataException("Wallpaper files must be on a local drive.");
            return full;
        }

        internal static bool ValidItem(WallpaperItem item)
        {
            Guid id;
            if (!Guid.TryParseExact(item.Id, "N", out id) || item.Name != CleanName(item.Name) ||
                item.Source == null || item.Source.Length > 2048) return false;
            try
            {
                Uri link;
                WallpaperKind kind;
                if (item.Kind == WallpaperKind.Program)
                    return LocalPath(item.Source) == item.Source && Path.GetExtension(item.Source).Equals(".exe", StringComparison.OrdinalIgnoreCase);
                return item.Kind == WallpaperKind.Link ? ValidLink(item.Source, out link) :
                    LocalPath(item.Source) == item.Source && TryKind(item.Source, out kind) && item.Kind == kind;
            }
            catch (ArgumentException) { return false; }
            catch (IOException) { return false; }
            catch (NotSupportedException) { return false; }
        }

        internal static string CleanName(string value)
        {
            var name = new string((value ?? "").Where(c => !Char.IsControl(c)).Take(80).ToArray()).Trim();
            return name.Length == 0 ? "Untitled wallpaper" : name;
        }

        internal static string AppList(string value)
        {
            return String.Join("; ", (value ?? "").Split(new[] { ';', ',', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim()).Where(x => x.Length > 0 && x.Length <= 80 &&
                    x.All(c => Char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == '_' || c == ' '))
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(32));
        }

        private static JavaScriptSerializer Json()
        {
            return new JavaScriptSerializer { MaxJsonLength = MetadataLimit, RecursionLimit = 12 };
        }

        private static string Field(Dictionary<string, object> metadata, string name)
        {
            object value;
            return metadata.TryGetValue(name, out value) ? value as string : null;
        }

        private static WallpaperItem ImportPackage(string path)
        {
            using (var zip = ZipFile.OpenRead(path))
            {
                var entry = zip.GetEntry(Manifest) ?? zip.GetEntry(ReferenceManifest);
                if (entry == null || entry.Length > MetadataLimit || zip.Entries.Count > 1024)
                    throw new InvalidDataException("This ZIP does not have a supported wallpaper manifest.");

                Dictionary<string, object> metadata;
                using (var reader = new StreamReader(entry.Open(), Encoding.UTF8))
                {
                    var text = new char[MetadataLimit + 1];
                    int count = reader.ReadBlock(text, 0, text.Length);
                    if (count > MetadataLimit) throw new InvalidDataException("The wallpaper manifest is too large.");
                    metadata = Json().Deserialize<Dictionary<string, object>>(new string(text, 0, count));
                }
                if (metadata == null) throw new InvalidDataException("The wallpaper manifest is empty.");
                bool own = entry.Name == Manifest;
                var title = Field(metadata, own ? "name" : "Title");
                var source = Field(metadata, own ? "source" : "FileName");
                Uri url;
                if (ValidLink(source, out url))
                {
                    var link = FromLink(url.AbsoluteUri);
                    if (title != null) link.Name = CleanName(title);
                    return link;
                }

                var id = Guid.NewGuid().ToString("N");
                var folder = Path.Combine(Packages, id);
                var item = FileItem(PackagePath(folder, source), id, title);
                var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                long size = 0;
                foreach (var file in zip.Entries)
                {
                    string target = PackagePath(folder, file.FullName.TrimEnd('/', '\\'));
                    if (String.IsNullOrEmpty(file.Name)) continue;
                    if (!paths.Add(target) || file.Length < 0 || file.Length > PackageLimit - size)
                        throw new InvalidDataException("The wallpaper ZIP is too large or contains duplicate files.");
                    if (ExecutableName(file.Name))
                        throw new InvalidDataException("Executable and script-launcher files cannot be imported from a wallpaper ZIP.");
                    size += file.Length;
                }
                if (!paths.Contains(item.Source)) throw new InvalidDataException("The main file is missing from this wallpaper ZIP.");
                try
                {
                    var buffer = new byte[65536];
                    foreach (var file in zip.Entries.Where(file => !String.IsNullOrEmpty(file.Name)))
                    {
                        string target = PackagePath(folder, file.FullName);
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        using (var input = file.Open())
                        using (var output = new FileStream(target, FileMode.CreateNew))
                        {
                            int count;
                            while ((count = input.Read(buffer, 0, buffer.Length)) != 0)
                            {
                                if (output.Length + count > file.Length)
                                    throw new InvalidDataException("A file in the ZIP is larger than declared.");
                                output.Write(buffer, 0, count);
                            }
                            if (output.Length != file.Length)
                                throw new InvalidDataException("A file in the ZIP ended early.");
                        }
                    }
                    return item;
                }
                catch
                {
                    if (Directory.Exists(folder)) Directory.Delete(folder, true);
                    throw;
                }
            }
        }

        private static string PackagePath(string folder, string name)
        {
            if (String.IsNullOrWhiteSpace(name) || name.Length > 220)
                throw new InvalidDataException("The wallpaper ZIP has an invalid file path.");
            var parts = name.Split('/', '\\');
            if (parts.Any(part => part.Length == 0 || part.EndsWith(".", StringComparison.Ordinal) ||
                part.EndsWith(" ", StringComparison.Ordinal) || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                IsDeviceName(part)))
                throw new InvalidDataException("The wallpaper ZIP has an unsafe file path.");
            return Path.Combine(folder, String.Join(Path.DirectorySeparatorChar.ToString(), parts));
        }

        internal static bool IsDeviceName(string name)
        {
            string stem = name.Split('.')[0].ToUpperInvariant();
            if (stem == "CON" || stem == "PRN" || stem == "AUX" || stem == "NUL") return true;
            return stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) ||
                stem.StartsWith("LPT", StringComparison.Ordinal)) && "0123456789¹²³".IndexOf(stem[3]) >= 0;
        }

        private static bool ExecutableName(string name)
        {
            switch (Path.GetExtension(name).ToLowerInvariant())
            {
                case ".exe": case ".dll": case ".sys": case ".com": case ".scr": case ".msi": case ".lnk":
                case ".url": case ".cmd": case ".bat": case ".vbs": case ".ps1": case ".hta": case ".wsf":
                    return true;
                default: return false;
            }
        }

        internal static void Export(WallpaperItem item, string path)
        {
            if (item.Kind == WallpaperKind.Scene || item.Kind == WallpaperKind.Program)
                throw new InvalidOperationException("This wallpaper cannot be exported as a data package.");
            string root = Path.Combine(Packages, item.Id) + Path.DirectorySeparatorChar;
            bool package = item.Source.StartsWith(root, StringComparison.OrdinalIgnoreCase);
            string entryName = item.Kind == WallpaperKind.Link ? item.Source :
                package ? item.Source.Substring(root.Length).Replace('\\', '/') : Path.GetFileName(item.Source);
            var paths = new List<string>();
            if (package) CollectPackageFiles(root, paths);
            else if (item.Kind != WallpaperKind.Link) paths.Add(item.Source);
            string temp = Path.Combine(Path.GetDirectoryName(path), "." + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew))
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
                {
                    using (var writer = new StreamWriter(zip.CreateEntry(Manifest).Open()))
                        writer.Write(Json().Serialize(new { name = item.Name, source = entryName }));
                    foreach (string file in paths)
                    {
                        var name = package ? file.Substring(root.Length).Replace('\\', '/') : entryName;
                        if (name.Equals(Manifest, StringComparison.OrdinalIgnoreCase) ||
                            name.Equals(ReferenceManifest, StringComparison.OrdinalIgnoreCase)) continue;
                        zip.CreateEntryFromFile(file, name, CompressionLevel.Fastest);
                    }
                }
                File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        private static void CollectPackageFiles(string folder, List<string> paths)
        {
            foreach (var child in Directory.EnumerateFileSystemEntries(folder))
            {
                var attributes = File.GetAttributes(child);
                if ((attributes & FileAttributes.ReparsePoint) != 0) continue;
                if ((attributes & FileAttributes.Directory) != 0) CollectPackageFiles(child, paths);
                else if (!ExecutableName(child)) paths.Add(child);
            }
        }
    }
}
