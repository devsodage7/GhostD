using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml.Serialization;

namespace GhostD
{
    public sealed class BarOptions
    {
        internal const int PinLimit = 16;
        internal static readonly string FileName = Path.Combine(Files.Folder, "bar-dock.xml");
        internal static readonly XmlSerializer Xml = new XmlSerializer(typeof(BarOptions));

        public bool StatusBar, Dock, BarAuto, DockAuto, Seconds, TwelveHour;
        public bool Track = true, Running = true, Dots = true, Downloads = true, Bin = true;
        public int Edge, Look, BarSize;
        public int IconSize = 44, Zoom = 150, Gap = 8, Opacity = 85;
        [XmlElement("Pin")] public List<DockPin> Pins = new List<DockPin>();
        internal int Height { get { return 28 + BarSize * 6; } }

        internal static BarOptions Load(string file)
        {
            if (!File.Exists(file)) return new BarOptions();
            var o = (BarOptions)Files.Read(file, Xml, 64 * 1024);
            if (o == null || o.Edge < 0 || o.Edge > 2 || o.Look < 0 || o.Look > 2 ||
                o.BarSize < 0 || o.BarSize > 2 || o.IconSize < 30 || o.IconSize > 68 ||
                o.Zoom < 100 || o.Zoom > 200 || o.Gap < 0 || o.Gap > 24 ||
                o.Opacity < 45 || o.Opacity > 100 || o.Pins.Count > PinLimit ||
                o.Pins.Any(p => p == null || !p.Valid()) ||
                o.Pins.Select(p => p.Target).Distinct(StringComparer.OrdinalIgnoreCase).Count() != o.Pins.Count)
                throw new InvalidDataException("Invalid bar or dock settings.");
            return o;
        }
    }

    public sealed class DockPin
    {
        [XmlAttribute] public string Target;
        [XmlAttribute] public bool Folder;
        internal string Name
        {
            get { return Folder ? Path.GetFileName(Target) : Path.GetFileNameWithoutExtension(Target); }
        }

        private static bool SafePath(string path)
        {
            return !String.IsNullOrWhiteSpace(path) && path.Length >= 4 && path.Length <= 259 &&
                path[1] == ':' && path[2] == '\\' && Char.IsLetter(path[0]) &&
                !path.Contains("/") && SkinSource.Safe(path.Substring(3));
        }

        internal static bool Local(string path)
        {
            if (!SafePath(path)) return false;
            var type = new DriveInfo(path.Substring(0, 3)).DriveType;
            return type == DriveType.Fixed || type == DriveType.Removable;
        }

        internal bool Valid()
        {
            // A removable drive can be absent when the profile is opened.
            return SafePath(Target) && (Folder || Target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
        }

        internal bool Available()
        {
            return Valid() && Local(Target) && (Folder ? Directory.Exists(Target) : File.Exists(Target)) &&
                (File.GetAttributes(Target) & FileAttributes.ReparsePoint) == 0;
        }

        internal static DockPin FromPath(string path)
        {
            if (!Local(path)) throw new InvalidDataException("Choose a local application or folder.");
            if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && File.Exists(path))
                path = ShortcutTarget(path);
            if (!Local(path)) throw new InvalidDataException("This shortcut has no local target.");
            var pin = new DockPin { Target = path, Folder = Directory.Exists(path) };
            if (!pin.Available()) throw new InvalidDataException("Choose a local .exe or folder. Scripts are not supported.");
            return pin;
        }

        // Resolve only simple local links. Do not run the link or inherit its command line.
        private static string ShortcutTarget(string file)
        {
            var link = (IShellLink)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046")));
            try
            {
                ((System.Runtime.InteropServices.ComTypes.IPersistFile)link).Load(file, 0);
                var path = new StringBuilder(1024);
                link.GetPath(path, path.Capacity, IntPtr.Zero, 4);
                var args = new StringBuilder(1024);
                link.GetArguments(args, args.Capacity);
                if (args.Length != 0) throw new InvalidDataException("This shortcut uses arguments. Choose the app's .exe instead.");
                return path.ToString();
            }
            finally { Marshal.ReleaseComObject(link); }
        }

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellLink
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int length, IntPtr data, uint flags);
            void GetIDList(out IntPtr list);
            void SetIDList(IntPtr list);
            void GetDescription(IntPtr text, int length);
            void SetDescription(IntPtr text);
            void GetWorkingDirectory(IntPtr text, int length);
            void SetWorkingDirectory(IntPtr text);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int length);
        }
    }
}
