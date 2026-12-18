using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace GhostD
{
    internal sealed class SkinOptions : Dictionary<string, string>
    {
        internal SkinOptions() : base(StringComparer.OrdinalIgnoreCase) { }

        internal string Get(string key, string fallback = "")
        {
            string value;
            return TryGetValue(key, out value) ? value : fallback;
        }

        internal double Number(string key, double fallback = 0)
        {
            return SkinMath.Read(Get(key), fallback);
        }
    }

    internal sealed class SkinConfig
    {
        private static readonly Regex Variable = new Regex(@"#([^#\r\n]{1,100})#");
        private readonly Dictionary<string, SkinOptions> sections =
            new Dictionary<string, SkinOptions>(StringComparer.OrdinalIgnoreCase);
        private readonly List<SkinOptions> order = new List<SkinOptions>();
        private readonly HashSet<string> loaded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly string folder, root;
        internal readonly List<SkinOptions> Meters = new List<SkinOptions>();
        internal readonly Dictionary<string, SkinOptions> Measures =
            new Dictionary<string, SkinOptions>(StringComparer.OrdinalIgnoreCase);
        internal readonly Dictionary<string, byte[]> Assets =
            new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        internal readonly SkinOptions General, Variables;
        internal bool Hardware, Music, Audio, Recycle, Limited;
        private int options, expanded, inherited;

        internal SkinConfig(SkinSource source, string entry, string root)
        {
            this.root = root;
            folder = entry.Substring(0, entry.LastIndexOf('/') + 1);
            Variables = Section("Variables");
            General = Section("Rainmeter");
            Parse(source, entry, General, 0);
            foreach (var pair in sections)
            {
                var part = pair.Value;
                if (part == Variables) continue;
                foreach (var key in part.Keys.ToArray()) part[key] = Expand(part[key]);
                string type = part.Get("Measure").ToLowerInvariant();
                if (type == "") continue;
                if (type == "plugin") type = part.Get("Plugin").ToLowerInvariant().Replace(".dll", "");
                part["Measure"] = type;
                Measures[pair.Key] = part;
                switch (type)
                {
                    case "cpu": case "physicalmemory": Hardware = true; break;
                    case "nowplaying": case "webnowplaying": Music = true; break;
                    case "audiolevel": case "audiolevelbeta": Audio = true; break;
                    case "recyclemanager": Recycle = true; break;
                    case "time": case "calc": case "string": case "uptime": break;
                    default: Limited = true; break;
                }
            }
            foreach (var part in order)
            {
                if (!part.ContainsKey("Meter")) continue;
                var meter = new SkinOptions();
                foreach (var style in part.Get("MeterStyle").Split('|').Take(8))
                {
                    SkinOptions parent;
                    if (!sections.TryGetValue(style.Trim(), out parent)) continue;
                    inherited += parent.Count;
                    if (inherited > 64000) throw new InvalidDataException("Too many inherited meter options.");
                    foreach (var pair in parent) meter[pair.Key] = pair.Value;
                }
                foreach (var pair in part) meter[pair.Key] = pair.Value;
                if (meter.Number("Hidden") != 0) continue;
                string kind = meter.Get("Meter").ToLowerInvariant();
                if (kind != "string" && kind != "shape" && kind != "image" && kind != "bar")
                {
                    Limited = true;
                    continue;
                }
                meter["Meter"] = kind;
                if (kind == "image")
                {
                    string name = meter.Get("ImageName");
                    if (name.StartsWith("[") && name.EndsWith("]") && Music)
                    {
                        Asset(source, "@Resources/Play.png");
                        Asset(source, "@Resources/Pause.png");
                    }
                    else if (name.Length > 0) Asset(source, name);
                }
                if (kind == "string")
                {
                    var font = meter.Get("FontFace");
                    if (font.Length > 0 && font.Length < 80 && font.All(c => Char.IsLetterOrDigit(c) || c == ' ' || c == '-'))
                    {
                        var prefix = "@Resources/Fonts/" + font;
                        if (!Asset(source, prefix + ".otf")) Asset(source, prefix + ".ttf");
                    }
                }
                Meters.Add(meter);
                if (Meters.Count > 320) throw new InvalidDataException("This skin has too many meters.");
            }
            if (Meters.Count == 0) throw new InvalidDataException("No supported visible meters in this skin.");
            if (Measures.Values.Any(m => m.Get("Measure") == "webparser"))
                throw new InvalidDataException("Online WebParser skins are not supported.");
        }

        private SkinOptions Section(string name)
        {
            SkinOptions part;
            if (sections.TryGetValue(name, out part)) return part;
            if (sections.Count >= 1024) throw new InvalidDataException("Too many sections in this skin.");
            sections.Add(name, part = new SkinOptions());
            order.Add(part);
            return part;
        }

        private string Resolve(string name)
        {
            string path = name.Replace('\\', '/');
            if (path.StartsWith("./")) path = path.Substring(2);
            if (!SkinSource.Safe(path)) throw new InvalidDataException("External resource paths are not supported.");
            return (path.StartsWith("@Resources/", StringComparison.OrdinalIgnoreCase) ? root : folder) + path;
        }

        private bool Asset(SkinSource source, string name)
        {
            byte[] bytes;
            if (Assets.TryGetValue(name, out bytes)) return bytes != null;
            if (Assets.Count >= 96) throw new InvalidDataException("Too many images or fonts.");
            var ext = Path.GetExtension(name).ToLowerInvariant();
            bool font = name.StartsWith("@Resources/Fonts/") && (ext == ".otf" || ext == ".ttf");
            if (!font && ext != ".png" && ext != ".jpg" && ext != ".jpeg" && ext != ".bmp" && ext != ".gif")
                return false;
            bytes = source.Read(Resolve(name), font ? 1024 * 1024 : 5 * 1024 * 1024);
            Assets[name] = bytes;
            return bytes != null;
        }

        private void Parse(SkinSource source, string file, SkinOptions part, int depth)
        {
            if (!loaded.Add(file)) return;
            if (depth > 6 || loaded.Count > 24) throw new InvalidDataException("Too many included skin files.");
            byte[] bytes = source.Read(file, 512 * 1024);
            if (bytes == null)
            {
                if (depth == 0) throw new InvalidDataException("The selected configuration is missing.");
                Limited = true;
                return;
            }
            using (var reader = new StringReader(SkinSource.Decode(bytes)))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    line = line.Trim();
                    if (line.Length == 0 || line[0] == ';') continue;
                    if (line.Length > 8192 || ++options > 12000)
                        throw new InvalidDataException("This skin configuration is too large.");
                    if (line[0] == '[' && line.EndsWith("]"))
                    {
                        part = Section(line.Substring(1, line.Length - 2).Trim());
                        continue;
                    }
                    int split = line.IndexOf('=');
                    if (split < 1) continue;
                    string key = line.Substring(0, split).Trim();
                    string value = line.Substring(split + 1).Trim();
                    if (value.Length >= 2 && value[0] == '"' && value[value.Length - 1] == '"' &&
                        !key.Equals("Substitute", StringComparison.OrdinalIgnoreCase))
                        value = value.Substring(1, value.Length - 2);
                    if (key.StartsWith("@Include", StringComparison.OrdinalIgnoreCase))
                    {
                        var name = Expand(value);
                        if (name.EndsWith(".inc", StringComparison.OrdinalIgnoreCase) ||
                            name.EndsWith(".ini", StringComparison.OrdinalIgnoreCase))
                            Parse(source, Resolve(name), part, depth + 1);
                        else Limited = true;
                    }
                    else if (key.EndsWith("Action", StringComparison.OrdinalIgnoreCase))
                    {
                        // Only translate three literal media buttons. Never execute a bang.
                        if (key.Equals("LeftMouseUpAction", StringComparison.OrdinalIgnoreCase))
                        {
                            var match = Regex.Match(value, @"^\[!(?:CommandMeasure|PluginBang)\s+""[\w -]{1,100}?""?\s+""?(Previous|PlayPause|Next)""\]$", RegexOptions.IgnoreCase);
                            if (match.Success) part["MediaButton"] = match.Groups[1].Value.ToLowerInvariant();
                        }
                    }
                    else if (key.Length < 128) part[key] = value;
                }
            }
        }

        private string Expand(string text)
        {
            for (int pass = 0; pass < 8 && text.IndexOf('#') >= 0; pass++)
            {
                int length = 0;
                string next = Variable.Replace(text, delegate(Match m)
                {
                    string key = m.Groups[1].Value;
                    string value;
                    switch (key.ToLowerInvariant())
                    {
                        case "@": value = "@Resources/"; break;
                        case "currentpath": value = ""; break;
                        case "crlf": value = "\n"; break;
                        default: value = Variables.Get(key, m.Value); break;
                    }
                    length += value.Length;
                    expanded += value.Length;
                    if (length > 8192 || expanded > 2 * 1024 * 1024)
                        throw new InvalidDataException("Too many variable substitutions.");
                    return value;
                });
                if (next == text) break;
                text = next;
            }
            return text;
        }
    }

    // Small numeric expressions only. Names can resolve to measured numbers, never code.
    internal sealed class SkinMath
    {
        private string text;
        private int pos;
        private Func<string, double> lookup;

        internal static double Read(string value, double fallback = 0, Func<string, double> lookup = null)
        {
            if (String.IsNullOrWhiteSpace(value) || value.Length > 512) return fallback;
            double number;
            if (!Double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number))
            {
                var parser = new SkinMath { text = value.Replace(" ", ""), lookup = lookup };
                number = parser.Expression(0);
                if (parser.pos != parser.text.Length) return fallback;
            }
            return Double.IsNaN(number) || Double.IsInfinity(number) ? fallback : number;
        }

        private bool Take(char c)
        {
            if (pos >= text.Length || text[pos] != c) return false;
            pos++;
            return true;
        }

        private double Expression(int depth)
        {
            double x = Term(depth);
            while (pos < text.Length)
            {
                if (Take('+')) x += Term(depth);
                else if (Take('-')) x -= Term(depth);
                else break;
            }
            return x;
        }

        private double Term(int depth)
        {
            double x = Atom(depth);
            while (pos < text.Length)
            {
                if (Take('*')) x *= Atom(depth);
                else if (Take('/')) x /= Atom(depth);
                else if (Take('%')) x %= Atom(depth);
                else break;
            }
            return x;
        }

        private double Atom(int depth)
        {
            if (depth > 16 || pos >= text.Length) return Double.NaN;
            if (Take('-')) return -Atom(depth + 1);
            if (Take('+')) return Atom(depth + 1);
            if (Take('('))
            {
                double inner = Expression(depth + 1);
                return Take(')') ? inner : Double.NaN;
            }
            bool bracket = Take('[');
            int start = pos;
            while (pos < text.Length && (Char.IsLetterOrDigit(text[pos]) || text[pos] == '.' || text[pos] == '_')) pos++;
            if (start == pos) return Double.NaN;
            string token = text.Substring(start, pos - start);
            if (bracket && !Take(']')) return Double.NaN;
            if (token.Equals("Trunc", StringComparison.OrdinalIgnoreCase) && Take('('))
            {
                double a = Expression(depth + 1);
                return Take(')') ? Math.Truncate(a) : Double.NaN;
            }
            double number;
            if (Double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) return number;
            return lookup != null ? lookup(token) : Double.NaN;
        }
    }
}
