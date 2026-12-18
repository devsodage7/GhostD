using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace GhostD
{
    // All the faces, including the miniatures, read the same snapshot.
    public sealed class Readout : INotifyPropertyChanged, IDisposable
    {
        private static readonly Brush CoolInk = Freeze(0x9D, 0xEF, 0xD1), WarmInk = Freeze(0xFF, 0xC4, 0x6E), HotInk = Freeze(0xFF, 0x82, 0x7D);
        private readonly StatsSampler sampler = new StatsSampler();
        private readonly MusicSession music = new MusicSession();
        private readonly Stopwatch focus = new Stopwatch();
        private bool started, finished, twelve;
        private DateTime now = DateTime.Now;
        private Readings sample = new Readings();
        private MusicState song = MusicState.Empty;
        private const int SessionSeconds = 25 * 60;

        public event PropertyChangedEventHandler PropertyChanged;
        public event Action SessionDone;
        public string Time { get { return now.ToString("HH:mm"); } }
        public string TideTime { get { return twelve ? now.ToString("h:mm", CultureInfo.InvariantCulture) : Time; } }
        public string Period { get { return twelve ? now.ToString("tt", CultureInfo.InvariantCulture) : ""; } }
        public string Day { get { return now.ToString("dddd", CultureInfo.InvariantCulture).ToUpperInvariant(); } }
        public string Date { get { return now.ToString("d MMMM", CultureInfo.InvariantCulture); } }
        public double DayProgress { get { return now.TimeOfDay.TotalMinutes / 1440 * 260; } }
        public string DateShort { get { return now.ToString("dd/MM", CultureInfo.InvariantCulture); } }
        public string BarTime { get { return now.ToString("h:mm", CultureInfo.InvariantCulture); } }
        public string BarPeriod { get { return now.ToString("tt", CultureInfo.InvariantCulture); } }
        public string Fps { get { return Number(sample.Fps, ""); } }
        public string Cpu { get { return Number(sample.CpuLoad, "%"); } }
        public string Gpu { get { return Number(sample.GpuLoad, "%"); } }
        public string CpuTemp { get { return Number(sample.CpuTemp, "°C"); } }
        public string GpuTemp { get { return Number(sample.GpuTemp, "°C"); } }
        public string CpuPeak { get { return Number(sample.CpuTempPeak, "°C"); } }
        public string GpuPeak { get { return Number(sample.GpuTempPeak, "°C"); } }
        public string Peaks { get { return "Peak   CPU " + CpuPeak + "    GPU " + GpuPeak; } }
        public double CpuWidth { get { return Math.Round((sample.CpuLoad ?? 0) * 2.6); } }
        public double RamWidth { get { return sample.Memory.HasValue ? sample.Memory.Value.Percent * 2.6 : 0; } }
        public string Ram { get { return sample.Memory.HasValue ? sample.Memory.Value.Percent.ToString(CultureInfo.InvariantCulture) + "%" : "—"; } }
        public string Used { get { return sample.Memory.HasValue ? (sample.Memory.Value.UsedBytes / 1073741824d).ToString("0.0", CultureInfo.InvariantCulture) + " GB" : "—"; } }
        public string MemoryUsed { get { return MemoryAmount(sample.Memory, 0); } }
        public string MemoryFree { get { return MemoryAmount(sample.Memory, 1); } }
        public string MemoryTotal { get { return MemoryAmount(sample.Memory, 2); } }
        public string MemoryPair
        {
            get
            {
                if (!sample.Memory.HasValue) return "—";
                const double gib = 1073741824d;
                return (sample.Memory.Value.UsedBytes / gib).ToString("0.0", CultureInfo.InvariantCulture) + "/" +
                    (sample.Memory.Value.TotalBytes / gib).ToString("0.0", CultureInfo.InvariantCulture) + " GiB";
            }
        }
        public bool RamHigh { get { return sample.Memory.HasValue && sample.Memory.Value.Percent >= 85; } }
        public int CpuTempLevel { get { return TemperatureLevel(sample.CpuTemp, false); } }
        public int GpuTempLevel { get { return TemperatureLevel(sample.GpuTemp, true); } }
        public int CpuPeakLevel { get { return TemperatureLevel(sample.CpuTempPeak, false); } }
        public int GpuPeakLevel { get { return TemperatureLevel(sample.GpuTempPeak, true); } }
        public string CpuTempLabel { get { return TemperatureLabel(sample.CpuTemp, false); } }
        public string GpuTempLabel { get { return TemperatureLabel(sample.GpuTemp, true); } }
        public string Song { get { return song.Title; } }
        public string Artist { get { return song.Artist; } }
        public string SongLine { get { return song.HasSession ? song.Title + " · " + song.Artist : song.Title; } }
        public bool IsPlaying { get { return song.Playback == "Playing"; } }
        public string Playback { get { return IsPlaying ? "Pause" : "Play"; } }
        public string PlaybackLabel { get { return song.Playback; } }
        public string TrayWhen { get { return now.ToString("ddd dd MMM, h:mm tt", CultureInfo.InvariantCulture); } }
        public string MemoryTip
        {
            get
            {
                string when = TrayWhen;
                if (!sample.Memory.HasValue) return "ghost|D\n" + when + "\nRAM: —";
                const double gib = 1073741824d;
                var memory = sample.Memory.Value;
                return string.Format(CultureInfo.InvariantCulture, "ghost|D\n{0}\nRAM: {1:0.0}/{2:0.0} GiB ({3}%)",
                    when, memory.UsedBytes / gib, memory.TotalBytes / gib, memory.Percent);
            }
        }
        public bool CanPlay { get { return song.CanToggle; } }
        public bool CanPrevious { get { return song.CanPrevious; } }
        public bool CanNext { get { return song.CanNext; } }
        public string FocusAction { get { return focus.IsRunning ? "Pause" : finished ? "Again" : focus.ElapsedTicks == 0 ? "Start" : "Resume"; } }
        public string Remaining { get { return TimeSpan.FromSeconds(Math.Max(0, SessionSeconds - (int)focus.Elapsed.TotalSeconds)).ToString(@"mm\:ss"); } }
        public double FocusWidth { get { return Math.Max(0, 1 - focus.Elapsed.TotalSeconds / SessionSeconds) * 260; } }
        public Brush CpuHeat { get { return Heat(sample.CpuTemp, false); } }
        public Brush GpuHeat { get { return Heat(sample.GpuTemp, true); } }
        public string StatsSummary
        {
            get
            {
                return "Screen FPS: " + Fps + "; RAM: " + Ram + "; CPU temperature: " + TemperatureDescription(sample.CpuTemp, false) +
                    "; GPU temperature: " + TemperatureDescription(sample.GpuTemp, true);
            }
        }
        public string MusicSummary { get { return "Music: " + song.Title + "; Artist: " + song.Artist + "; " + song.Playback; } }

        private static Brush Freeze(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private static Brush Heat(double? value, bool gpu)
        {
            int level = TemperatureLevel(value, gpu);
            return level < 0 ? Brushes.LightGray : level == 2 ? HotInk : level == 1 ? WarmInk : CoolInk;
        }

        private static int TemperatureLevel(double? value, bool gpu)
        {
            if (!value.HasValue) return -1;
            double shown = Math.Round(value.Value, 0, MidpointRounding.AwayFromZero);
            if (shown >= (gpu ? 85 : 90)) return 2;
            return shown >= (gpu ? 75 : 80) ? 1 : 0;
        }

        private static string TemperatureLabel(double? value, bool gpu)
        {
            int level = TemperatureLevel(value, gpu);
            return level == 2 ? "Temp!!" : level == 1 ? "Temp!" : "Temp";
        }

        private static string TemperatureDescription(double? value, bool gpu)
        {
            int level = TemperatureLevel(value, gpu);
            if (level < 0) return "unavailable";
            return Number(value, " degrees C") + (level == 2 ? " (hot)" : level == 1 ? " (warm)" : "");
        }

        private static string MemoryAmount(PhysicalMemory? memory, int part)
        {
            if (!memory.HasValue) return "—";
            const double gib = 1073741824d;
            ulong bytes = part == 0 ? memory.Value.UsedBytes : part == 1 ? memory.Value.TotalBytes - memory.Value.UsedBytes : memory.Value.TotalBytes;
            return (bytes / gib).ToString("0.0", CultureInfo.InvariantCulture) + " GiB";
        }

        private static string Number(double? value, string unit)
        {
            return value.HasValue ? value.Value.ToString("0", CultureInfo.InvariantCulture) + unit : "—";
        }

        internal Readings Readings { get { return sample; } }
        internal MusicState Track { get { return song; } }

        internal void Configure(Desk desk, bool hidden, bool skinHardware = false, bool skinMusic = false, bool barMusic = false)
        {
            twelve = desk.TwelveHour;
            bool stats = !hidden && desk.Get(Kind.ScreenStats).Visible;
            music.Enabled = barMusic || (!hidden && (skinMusic || desk.Get(Kind.Music).Visible || (stats && desk.Mode == View.Music)));
            sampler.ScreenVisible = stats && desk.Mode != View.Music;
            sampler.Enabled = sampler.ScreenVisible || (!hidden && (skinHardware || desk.Get(Kind.Pulse).Visible));
            if (sampler.Enabled && !started)
            {
                started = true;
                sampler.Start();
            }
            Tick();
        }

        internal void Ignore(Rect rect, double dpi)
        {
            sampler.OverlayBounds = new System.Drawing.Rectangle((int)Math.Floor(rect.X * dpi), (int)Math.Floor(rect.Y * dpi),
                (int)Math.Ceiling(rect.Width * dpi) + 1, (int)Math.Ceiling(rect.Height * dpi) + 1);
        }

        internal void RefreshFps()
        {
            if (!sampler.ScreenVisible) return;
            var latest = sampler.Current;
            if (latest.Fps == sample.Fps) return;
            sample = latest;
            if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs("Fps"));
        }

        internal void Tick()
        {
            now = DateTime.Now;
            sample = sampler.Current;
            song = music.Current;
            if (focus.IsRunning && focus.Elapsed.TotalSeconds >= SessionSeconds)
            {
                focus.Stop();
                finished = true;
                if (SessionDone != null) SessionDone();
            }
            if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs(""));
        }

        internal void Act(string command)
        {
            switch (command)
            {
                case "timer":
                    if (finished) { finished = false; focus.Reset(); }
                    if (focus.IsRunning) focus.Stop(); else focus.Start();
                    break;
                case "reset-timer": focus.Reset(); finished = false; break;
                case "previous": case "toggle": case "next": music.Send(command); break;
            }
            Tick();
        }

        public void Dispose()
        {
            music.Dispose();
            sampler.Dispose();
        }
    }
}
