using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace GhostD
{
    internal sealed class SkinReadings
    {
        private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
        private static readonly Regex TimeCode = new Regex(@"%#?([a-zA-Z%])");
        private static readonly Regex Reference = new Regex(@"%([1-9])|\[([\w .-]{1,100})\]");
        private readonly Dictionary<string, double> numbers = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        private readonly SkinConfig config;
        private readonly Readout data;
        private int depth;
        private DateTime now;
        private static DateTime nextBin;
        private static Task<BinInfo> bin;
        private static BinInfo lastBin;

        internal SkinReadings(SkinConfig config, Readout data)
        {
            this.config = config;
            this.data = data;
            Begin();
        }

        internal void Begin()
        {
            numbers.Clear();
            now = DateTime.Now;
            if (!config.Recycle || DateTime.UtcNow < nextBin || (bin != null && !bin.IsCompleted)) return;
            if (bin != null && bin.Status == TaskStatus.RanToCompletion) lastBin = bin.Result;
            nextBin = DateTime.UtcNow.AddSeconds(5);
            bin = Task.Run(delegate
            {
                var info = new BinInfo { Size = Marshal.SizeOf(typeof(BinInfo)) };
                if (SHQueryRecycleBin(null, ref info) != 0) info.Size = 0;
                return info;
            });
        }

        private double Number(string name)
        {
            double value;
            if (numbers.TryGetValue(name, out value)) return value;
            SkinOptions measure;
            if (depth >= 12 || !config.Measures.TryGetValue(name, out measure)) return Double.NaN;
            numbers[name] = Double.NaN;
            var sample = data.Readings;
            switch (measure.Get("Measure"))
            {
                case "cpu": value = sample.CpuLoad ?? Double.NaN; break;
                case "physicalmemory":
                    if (!sample.Memory.HasValue) return Double.NaN;
                    var memory = sample.Memory.Value;
                    value = measure.Number("Total") == 1 ? memory.TotalBytes :
                        measure.Number("InvertMeasure") == 1 ? memory.TotalBytes - memory.UsedBytes : memory.UsedBytes;
                    break;
                case "uptime": value = GetTickCount64() / 1000; break;
                case "recyclemanager":
                    if (bin != null && bin.Status == TaskStatus.RanToCompletion) lastBin = bin.Result;
                    if (lastBin.Size == 0) return Double.NaN;
                    value = measure.Get("RecycleType").ToUpperInvariant() == "SIZE" ? lastBin.Bytes : lastBin.Count;
                    break;
                case "nowplaying": case "webnowplaying":
                    switch (measure.Get("PlayerType").ToLowerInvariant())
                    {
                        case "state": value = data.IsPlaying ? 1 : data.Track.HasSession ? 2 : 0; break;
                        case "position": value = data.Track.Position; break;
                        case "duration": value = data.Track.Duration; break;
                        case "progress": value = data.Track.Duration > 0 ? 100 * data.Track.Position / data.Track.Duration : 0; break;
                        default: return Double.NaN;
                    }
                    break;
                case "calc":
                    depth++;
                    try { value = SkinMath.Read(measure.Get("Formula"), Double.NaN, Number); }
                    finally { depth--; }
                    break;
                default: return Double.NaN;
            }
            numbers[name] = value;
            return value;
        }

        internal double Evaluate(string expression)
        {
            return Math.Max(-8192, Math.Min(8192, SkinMath.Read(expression, 0, Number)));
        }

        internal double Fraction(string name)
        {
            SkinOptions measure;
            if (!config.Measures.TryGetValue(name, out measure)) return 0;
            var n = Number(name);
            double max = measure.Number("MaxValue", 100), min = measure.Number("MinValue");
            if (measure.Get("Measure") == "physicalmemory" && data.Readings.Memory.HasValue)
                max = data.Readings.Memory.Value.TotalBytes;
            return Double.IsNaN(n) || max <= min ? 0 : Math.Max(0, Math.Min(1, (n - min) / (max - min)));
        }

        internal string Text(SkinOptions meter)
        {
            string pattern = meter.Get("Text", meter.ContainsKey("MeasureName") ? "%1" : "");
            int size = 0;
            string result = Reference.Replace(pattern, delegate(Match match)
            {
                if (size > 2048) return "";
                string index = match.Groups[1].Value;
                string name = index.Length == 0 ? match.Groups[2].Value : meter.Get("MeasureName" + (index == "1" ? "" : index));
                string value = Format(name, meter);
                size += value.Length;
                return value;
            });
            result = meter.Get("Prefix") + result + meter.Get("Postfix");
            if (result.Length > 2048) result = result.Substring(0, 2048);
            switch (meter.Get("StringCase").ToLowerInvariant())
            {
                case "upper": return result.ToUpperInvariant();
                case "lower": return result.ToLowerInvariant();
                case "proper": return Culture.TextInfo.ToTitleCase(result.ToLowerInvariant());
                default: return result;
            }
        }

        private string Format(string name, SkinOptions meter)
        {
            SkinOptions m;
            if (!config.Measures.TryGetValue(name, out m)) return "—";
            switch (m.Get("Measure"))
            {
                case "time": return TimeCode.Replace(m.Get("Format", "%H:%M:%S"), Clock);
                case "string": return m.Get("String");
                case "nowplaying": case "webnowplaying":
                    switch (m.Get("PlayerType").ToLowerInvariant())
                    {
                        case "title": return data.Song;
                        case "artist": return data.Artist;
                        case "album": return data.Track.Album;
                        case "position": case "duration":
                            var seconds = Number(name);
                            return ((int)seconds / 60).ToString("00") + ":" + ((int)seconds % 60).ToString("00");
                    }
                    break;
            }
            double value = meter.Number("Percentual") == 1 ? Fraction(name) * 100 : Number(name);
            if (Double.IsNaN(value) || Double.IsInfinity(value)) return "—";
            double scale = meter.Number("Scale", 1);
            if (scale > 0) value /= scale;
            int unit = 0;
            double basis = meter.Number("AutoScale") >= 2 ? 1000 : 1024;
            if (meter.Number("AutoScale") > 0)
                while (value >= basis && unit < 5) { value /= basis; unit++; }
            string format = m.Get("Substitute").Contains("0\\1") ? "00" : "F" + Math.Max(0, Math.Min(6, (int)meter.Number("NumOfDecimals")));
            return value.ToString(format, Culture) + (unit == 0 ? "" : " " + "KMGTP"[unit - 1]);
        }

        private string Clock(Match token)
        {
            bool shortNumber = token.Length == 3;
            string format;
            switch (token.Groups[1].Value)
            {
                case "%": return "%";
                case "A": format = "dddd"; break;
                case "a": format = "ddd"; break;
                case "B": format = "MMMM"; break;
                case "b": format = "MMM"; break;
                case "d": format = shortNumber ? "%d" : "dd"; break;
                case "m": format = shortNumber ? "%M" : "MM"; break;
                case "y": format = "yy"; break;
                case "Y": format = "yyyy"; break;
                case "H": format = shortNumber ? "%H" : "HH"; break;
                case "I": format = shortNumber ? "%h" : "hh"; break;
                case "M": format = "mm"; break;
                case "S": format = "ss"; break;
                case "p": format = "tt"; break;
                case "X": format = "HH:mm:ss"; break;
                case "x": format = "MM/dd/yyyy"; break;
                case "j": return now.DayOfYear.ToString("000");
                case "w": return ((int)now.DayOfWeek).ToString();
                default: return token.Value;
            }
            return now.ToString(format, Culture);
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BinInfo { internal int Size; internal long Bytes, Count; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHQueryRecycleBin(string root, ref BinInfo info);
        [DllImport("kernel32.dll")] private static extern ulong GetTickCount64();
    }
}
