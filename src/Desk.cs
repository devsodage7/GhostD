using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Xml;
using System.Xml.Serialization;

namespace GhostD
{
    public enum Kind { ScreenStats, Tide, Pulse, Focus, Music, Skin }
    public enum View { Bar, Card, Compact, Music }

    public sealed class Tile
    {
        [XmlAttribute] public Kind Id;
        [XmlAttribute] public string SkinId;
        internal string Key { get { return SkinId ?? Id.ToString(); } }
        [XmlAttribute] public bool Visible;
        [XmlAttribute] public bool Locked;
        [XmlAttribute] public bool Pinned;
        [XmlAttribute] public int Scale = 100;
        [XmlAttribute] public double X;
        [XmlAttribute] public double Y;

        internal Tile Copy() { return (Tile)MemberwiseClone(); }

        internal Rect Bounds(Rect area, Size face)
        {
            double factor = Math.Min(Scale / 100.0, Math.Min(area.Width / face.Width, area.Height / face.Height));
            double width = Math.Round(face.Width * factor), height = Math.Round(face.Height * factor);
            return new Rect(area.X + Math.Round(X * (area.Width - width)),
                area.Y + Math.Round(Y * (area.Height - height)), width, height);
        }

        internal void Move(Rect area, Size size, Point point, bool snap)
        {
            X = Position(point.X - area.X, area.Width - size.Width, snap);
            Y = Position(point.Y - area.Y, area.Height - size.Height, snap);
        }

        // Store a fraction of the free space so the right and bottom edges stay reachable.
        private static double Position(double offset, double space, bool snap)
        {
            if (space <= 0) return 0;
            if (snap && space > 80)
            {
                if (Math.Abs(offset - space / 2) < 10) return 0.5;
                if (offset < 28) return 16 / space;
                if (offset > space - 28) return 1 - 16 / space;
            }
            return Math.Max(0, Math.Min(1, offset / space));
        }
    }

    [XmlRoot("GhostDesk")]
    public sealed class Desk
    {
        [XmlAttribute] public string Name;
        [XmlAttribute] public int Ink;
        [XmlAttribute] public View Mode;
        [XmlAttribute] public bool TwelveHour;
        [XmlAttribute] public bool ClickThrough = true;
        [XmlElement("Widget")] public Tile[] Tiles;

        internal static readonly string[] Labels = { "ScreenStats", "Tide Clock", "System Pulse", "Focus Timer", "Now Playing" };
        internal static readonly string[] Colors = { "#FFB574", "#A6E6C8", "#9EC6FF", "#FF9DAB", "#E1DBCA" };
        internal static readonly string[] Presets = { "Starter", "Focus", "Performance" };

        internal Tile Get(Kind kind, string skinId = null) { return Tiles.First(t => t.Id == kind && t.SkinId == skinId); }
        internal int Count { get { return Tiles.Count(t => t.Visible); } }

        internal static Desk Preset(int index)
        {
            return new Desk {
                Name = Presets[index], Ink = index, Mode = index == 2 ? View.Compact : View.Bar,
                Tiles = new[] {
                    new Tile { Id = Kind.ScreenStats, Visible = index != 1, X = .50, Y = .014, Pinned = true },
                    new Tile { Id = Kind.Tide, Visible = index != 2, X = .035, Y = .11 },
                    new Tile { Id = Kind.Pulse, Visible = index == 0, X = .035, Y = .435 },
                    new Tile { Id = Kind.Focus, Visible = index == 1, X = .96, Y = .11 },
                    new Tile { Id = Kind.Music, X = .96, Y = .94 }
                }
            };
        }

        internal Desk Copy()
        {
            var copy = (Desk)MemberwiseClone();
            copy.Tiles = Tiles.Select(t => t.Copy()).ToArray();
            return copy;
        }

        internal void Check()
        {
            if (String.IsNullOrWhiteSpace(Name) || Name.Length > 32 || Name.Any(Char.IsControl) ||
                Ink < 0 || Ink >= Colors.Length || !Enum.IsDefined(typeof(View), Mode) ||
                Tiles == null || Tiles.Length > Labels.Length + SkinItem.Limit || Tiles.Any(t => t == null) ||
                Tiles.Where(t => t.Id != Kind.Skin).Select(t => t.Id).Distinct().Count() != Labels.Length ||
                Tiles.Select(t => t.Key).Distinct().Count() != Tiles.Length ||
                Tiles.Any(t => t.Id == Kind.Skin ? !SkinItem.ValidId(t.SkinId) : t.SkinId != null) ||
                Tiles.Any(t => !Enum.IsDefined(typeof(Kind), t.Id) || t.Scale < 75 || t.Scale > 150 ||
                    !(t.X >= 0 && t.X <= 1 && t.Y >= 0 && t.Y <= 1)))
                throw new InvalidDataException("This layout contains invalid widget settings.");
        }
    }

    public sealed class Profile
    {
        public Desk Current = Desk.Preset(0);
        public bool Snap = true;
        public List<Desk> Saved = new List<Desk>();
        [XmlElement("RainmeterSkin")] public List<SkinItem> Skins = new List<SkinItem>();
        public TaskbarStyle Taskbar = new TaskbarStyle();
    }

    internal static class Files
    {
        public static readonly string Folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GhostD");
        public static readonly string Settings = Path.Combine(Folder, "desk.xml");
        private static readonly XmlSerializer ProfileXml = new XmlSerializer(typeof(Profile));
        private static readonly XmlSerializer DeskXml = new XmlSerializer(typeof(Desk));

        internal static Profile Open()
        {
            if (!File.Exists(Settings)) return new Profile();
            var profile = (Profile)Read(Settings, ProfileXml, 1024 * 1024);
            if (profile == null || profile.Current == null || profile.Saved == null ||
                profile.Saved.Count > 64 || profile.Saved.Any(x => x == null))
                throw new InvalidDataException("Cannot read the saved desktop.");
            profile.Current.Check();
            if (profile.Skins.Count > SkinItem.Limit || profile.Skins.Any(s => s == null || !s.Valid()) ||
                profile.Skins.Select(s => s.Id).Distinct().Count() != profile.Skins.Count)
                throw new InvalidDataException("Invalid skin list.");
            foreach (var desk in profile.Saved) desk.Check();
            if (profile.Taskbar == null) profile.Taskbar = new TaskbarStyle();
            profile.Taskbar.Check();
            return profile;
        }

        internal static Desk Import(string path)
        {
            var desk = (Desk)Read(path, DeskXml);
            if (desk == null) throw new InvalidDataException("The layout is empty.");
            desk.Check();
            return desk;
        }

        internal static object Read(string path, XmlSerializer serializer, long limit = 256 * 1024)
        {
            var options = new XmlReaderSettings { XmlResolver = null, DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = limit };
            using (var input = XmlReader.Create(path, options)) return serializer.Deserialize(input);
        }

        internal static void Write(string path, object value)
        {
            Write(path, value, value is Desk ? DeskXml : ProfileXml);
        }

        internal static void Write(string path, object value, XmlSerializer serializer)
        {
            string folder = Path.GetDirectoryName(path);
            Directory.CreateDirectory(folder);
            string temp = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    serializer.Serialize(output, value);
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
