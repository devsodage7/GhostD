using System;
using System.IO;
using System.Xml;
using System.Xml.Serialization;

namespace GhostD
{
    // Test-only stand-in for the settings helper in Desk.cs. Core tests compile
    // the pure taskbar and wallpaper sources without WPF, so this keeps XML
    // loading guarded the same way as the application.
    internal static class Files
    {
        internal static readonly string Folder = Path.Combine(Path.GetTempPath(), "GhostD-CoreTests-" + Guid.NewGuid().ToString("N"));

        internal static object Read(string path, XmlSerializer serializer, long limit = 256 * 1024)
        {
            var options = new XmlReaderSettings { XmlResolver = null, DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = limit };
            using (var input = XmlReader.Create(path, options)) return serializer.Deserialize(input);
        }

        internal static void Write(string path, object value, XmlSerializer serializer)
        {
            string folder = Path.GetDirectoryName(path);
            if (!String.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    serializer.Serialize(output, value);
                if (File.Exists(path)) File.Delete(path);
                File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
