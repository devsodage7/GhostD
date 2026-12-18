using System;
using System.IO;
using System.Text;

namespace GhostD
{
    // WPF's MediaPlayer keeps many full-resolution frames in memory: a 4K
    // wallpaper costs around 900 MB. WebView2's video pipeline uses less than
    // half of that for the same picture. Large videos use WebView2, small ones
    // stay on the lighter native path, and callers fall back to native if the
    // browser cannot play the file.
    internal static class VideoChoice
    {
        internal const long BrowserPixelThreshold = 2560L * 1440L;

        internal static bool PreferBrowser(string path)
        {
            string extension = Path.GetExtension(path ?? "");
            if (!extension.Equals(".mp4", StringComparison.OrdinalIgnoreCase) &&
                !extension.Equals(".m4v", StringComparison.OrdinalIgnoreCase) &&
                !extension.Equals(".mov", StringComparison.OrdinalIgnoreCase))
                return false;
            int width, height;
            return TryMp4Size(path, out width, out height) &&
                width > 0 && height > 0 && (long)width * height >= BrowserPixelThreshold;
        }

        internal static bool TryMp4Size(string path, out int width, out int height)
        {
            width = 0;
            height = 0;
            try
            {
                using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                {
                    long length = file.Length;
                    long offset = 0;
                    int boxes = 0;
                    while (offset + 8 <= length && ++boxes <= 4096)
                    {
                        string type;
                        long header, size;
                        if (!ReadBox(file, offset, length, out type, out header, out size)) break;
                        if (type == "moov")
                        {
                            int foundWidth = 0, foundHeight = 0;
                            ReadMovie(file, offset + header, offset + size, ref foundWidth, ref foundHeight);
                            if (foundWidth > 0 && foundHeight > 0)
                            {
                                width = foundWidth;
                                height = foundHeight;
                                return true;
                            }
                            break;
                        }
                        offset += size;
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (NotSupportedException) { }
            catch (ArgumentException) { }
            return false;
        }

        private static void ReadMovie(FileStream file, long start, long end, ref int width, ref int height)
        {
            long offset = start;
            int boxes = 0;
            while (offset + 8 <= end && ++boxes <= 4096)
            {
                string type;
                long header, size;
                if (!ReadBox(file, offset, end, out type, out header, out size)) break;
                if (type == "trak")
                {
                    int trackWidth = 0, trackHeight = 0;
                    ReadTrack(file, offset + header, offset + size, ref trackWidth, ref trackHeight);
                    if ((long)trackWidth * trackHeight > (long)width * height)
                    {
                        width = trackWidth;
                        height = trackHeight;
                    }
                }
                offset += size;
            }
        }

        private static void ReadTrack(FileStream file, long start, long end, ref int width, ref int height)
        {
            long offset = start;
            int boxes = 0;
            while (offset + 8 <= end && ++boxes <= 4096)
            {
                string type;
                long header, size;
                if (!ReadBox(file, offset, end, out type, out header, out size)) break;
                if (type == "tkhd")
                {
                    long payload = offset + header;
                    long payloadSize = size - header;
                    if (payloadSize < 84) return;
                    byte[] data = new byte[(int)Math.Min(payloadSize, 96)];
                    file.Position = payload;
                    if (!ReadExactly(file, data, data.Length)) return;
                    int version = data[0];
                    int at = version == 1 ? 88 : version == 0 ? 76 : -1;
                    if (at < 0 || data.Length < at + 8) return;
                    uint w = ReadUInt32(data, at) >> 16;
                    uint h = ReadUInt32(data, at + 4) >> 16;
                    if (w > 0 && h > 0)
                    {
                        width = (int)w;
                        height = (int)h;
                    }
                    return;
                }
                offset += size;
            }
        }

        private static bool ReadBox(FileStream file, long offset, long end, out string type, out long header, out long size)
        {
            type = null;
            header = 8;
            size = 0;
            if (offset < 0 || end - offset < 8) return false;
            byte[] bytes = new byte[16];
            file.Position = offset;
            if (!ReadExactly(file, bytes, 8)) return false;
            uint small = ReadUInt32(bytes, 0);
            type = Encoding.ASCII.GetString(bytes, 4, 4);
            if (small == 1)
            {
                if (end - offset < 16 || !ReadExactly(file, bytes, 8)) return false;
                ulong large = ((ulong)ReadUInt32(bytes, 0) << 32) | ReadUInt32(bytes, 4);
                if (large < 16 || large > (ulong)(end - offset)) return false;
                header = 16;
                size = (long)large;
            }
            else if (small == 0)
            {
                size = end - offset;
            }
            else
            {
                if (small < 8 || small > (ulong)(end - offset)) return false;
                size = small;
            }
            return size >= header;
        }

        private static bool ReadExactly(FileStream file, byte[] buffer, int count)
        {
            int read = 0;
            while (read < count)
            {
                int next = file.Read(buffer, read, count - read);
                if (next <= 0) return false;
                read += next;
            }
            return true;
        }

        private static uint ReadUInt32(byte[] bytes, int offset)
        {
            return ((uint)bytes[offset] << 24) | ((uint)bytes[offset + 1] << 16) |
                ((uint)bytes[offset + 2] << 8) | bytes[offset + 3];
        }
    }
}
