using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Serialization;

namespace GhostD
{
    public enum TaskbarMode { Original = 0, Clear = 1, Acrylic = 2, Opaque = 3, Blur = 4 }
    public enum TaskbarState { Base = 0, Maximized = 1, Start = 2, Desktop = 3, Battery = 4, Search = 5, TaskView = 6, Visible = 7 }
    public enum TaskbarMatch { Process = 0, Class = 1, Title = 2 }

    public sealed class TaskbarAppearance
    {
        [XmlAttribute] public TaskbarState State;
        [XmlAttribute] public bool Enabled;
        [XmlAttribute] public TaskbarMode Mode = TaskbarMode.Acrylic;
        [XmlAttribute] public string Tint = "#101114";
        [XmlAttribute] public int Alpha = 140;
    }

    public sealed class TaskbarRule
    {
        [XmlAttribute] public TaskbarMatch Match;
        [XmlAttribute] public string Value;
        [XmlAttribute] public bool Ignore;
        [XmlAttribute] public TaskbarMode Mode = TaskbarMode.Clear;
        [XmlAttribute] public string Tint = "#101114";
        [XmlAttribute] public int Alpha = 140;
    }

    // Saved in desk.xml next to the layouts. The flat attributes are the 0.8.0
    // schema and stay in sync with the per-state list, so older files load with
    // the same behaviour and older builds still see a valid taskbar section.
    public sealed class TaskbarStyle
    {
        [XmlAttribute] public bool Enabled;
        [XmlAttribute] public TaskbarMode Mode = TaskbarMode.Acrylic;
        [XmlAttribute] public string Tint = "#101114";
        [XmlAttribute] public int Alpha = 140;
        [XmlAttribute] public bool Line = true;
        [XmlAttribute] public bool MatchAccent;
        [XmlAttribute] public bool WhenMaximized;
        [XmlAttribute] public TaskbarMode MaximizedMode = TaskbarMode.Opaque;
        [XmlAttribute] public bool WhenStart;
        [XmlAttribute] public TaskbarMode StartMode = TaskbarMode.Clear;
        [XmlAttribute] public bool WhenDesktop;
        [XmlAttribute] public TaskbarMode DesktopMode = TaskbarMode.Clear;
        [XmlAttribute] public bool WhenBattery;
        [XmlAttribute] public TaskbarMode BatteryMode = TaskbarMode.Original;
        [XmlArray("States")] [XmlArrayItem("State")] public List<TaskbarAppearance> States = new List<TaskbarAppearance>();
        [XmlArray("Rules")] [XmlArrayItem("Rule")] public List<TaskbarRule> Rules = new List<TaskbarRule>();

        internal void Check()
        {
            if (!Enum.IsDefined(typeof(TaskbarMode), Mode)) Mode = TaskbarMode.Acrylic;
            if (!Enum.IsDefined(typeof(TaskbarMode), MaximizedMode)) MaximizedMode = TaskbarMode.Opaque;
            if (!Enum.IsDefined(typeof(TaskbarMode), StartMode)) StartMode = TaskbarMode.Clear;
            if (!Enum.IsDefined(typeof(TaskbarMode), DesktopMode)) DesktopMode = TaskbarMode.Clear;
            if (!Enum.IsDefined(typeof(TaskbarMode), BatteryMode)) BatteryMode = TaskbarMode.Original;
            if (Alpha < 0) Alpha = 0;
            else if (Alpha > 255) Alpha = 255;
            if (!ValidTint(Tint)) Tint = "#101114";
            else Tint = Tint.ToUpperInvariant();
            EnsureStates();
            foreach (var appearance in States) NormalizeAppearance(appearance);
            NormalizeRules();
            SyncLegacy();
        }

        internal static bool ValidTint(string value)
        {
            if (String.IsNullOrEmpty(value) || value.Length != 7 || value[0] != '#') return false;
            for (int i = 1; i < 7; ++i)
                if (!Uri.IsHexDigit(value[i])) return false;
            return true;
        }

        internal static uint Argb(string tint, int alpha)
        {
            if (!ValidTint(tint)) tint = "#101114";
            if (alpha < 0) alpha = 0;
            else if (alpha > 255) alpha = 255;
            int red = Convert.ToInt32(tint.Substring(1, 2), 16);
            int green = Convert.ToInt32(tint.Substring(3, 2), 16);
            int blue = Convert.ToInt32(tint.Substring(5, 2), 16);
            return ((uint)alpha << 24) | ((uint)red << 16) | ((uint)green << 8) | (uint)blue;
        }

        internal TaskbarAppearance Appearance(TaskbarState state)
        {
            EnsureStates();
            return FindState(state);
        }

        internal void SetAccent(string hex)
        {
            if (!ValidTint(hex)) return;
            hex = hex.ToUpperInvariant();
            EnsureStates();
            var baseLook = FindState(TaskbarState.Base);
            string old = baseLook == null ? null : baseLook.Tint;
            foreach (var appearance in States)
                if (appearance.State == TaskbarState.Base ||
                    (old != null && String.Equals(appearance.Tint, old, StringComparison.OrdinalIgnoreCase)))
                    appearance.Tint = hex;
            Check();
        }

        private TaskbarAppearance FindState(TaskbarState state)
        {
            if (States != null)
                foreach (var appearance in States)
                    if (appearance != null && appearance.State == state) return appearance;
            return null;
        }

        private void EnsureStates()
        {
            if (States == null) States = new List<TaskbarAppearance>();
            var byState = new Dictionary<TaskbarState, TaskbarAppearance>();
            foreach (var appearance in States)
            {
                if (appearance == null || !Enum.IsDefined(typeof(TaskbarState), appearance.State) ||
                    byState.ContainsKey(appearance.State)) continue;
                NormalizeAppearance(appearance);
                byState.Add(appearance.State, appearance);
            }
            foreach (TaskbarState state in Enum.GetValues(typeof(TaskbarState)))
                if (!byState.ContainsKey(state)) byState.Add(state, FromLegacy(state));
            bool ordered = States.Count == byState.Count;
            int index = 0;
            foreach (TaskbarState state in Enum.GetValues(typeof(TaskbarState)))
            {
                if (!ordered) break;
                if (States[index] != byState[state]) ordered = false;
                index++;
            }
            if (ordered) return;
            States = new List<TaskbarAppearance>();
            foreach (TaskbarState state in Enum.GetValues(typeof(TaskbarState))) States.Add(byState[state]);
        }

        private TaskbarAppearance FromLegacy(TaskbarState state)
        {
            TaskbarAppearance appearance;
            switch (state)
            {
                case TaskbarState.Base:
                    appearance = new TaskbarAppearance { State = state, Enabled = true, Mode = Mode, Tint = Tint, Alpha = Alpha };
                    break;
                case TaskbarState.Maximized:
                    appearance = new TaskbarAppearance { State = state, Enabled = WhenMaximized, Mode = MaximizedMode, Tint = Tint, Alpha = Alpha };
                    break;
                case TaskbarState.Start:
                    appearance = new TaskbarAppearance { State = state, Enabled = WhenStart, Mode = StartMode, Tint = Tint, Alpha = Alpha };
                    break;
                case TaskbarState.Desktop:
                    appearance = new TaskbarAppearance { State = state, Enabled = WhenDesktop, Mode = DesktopMode, Tint = Tint, Alpha = Alpha };
                    break;
                case TaskbarState.Battery:
                    appearance = new TaskbarAppearance { State = state, Enabled = WhenBattery, Mode = BatteryMode, Tint = Tint, Alpha = Alpha };
                    break;
                default:
                    appearance = new TaskbarAppearance { State = state, Enabled = false, Mode = TaskbarMode.Clear, Tint = Tint, Alpha = Alpha };
                    break;
            }
            NormalizeAppearance(appearance);
            return appearance;
        }

        private static void NormalizeAppearance(TaskbarAppearance appearance)
        {
            if (!Enum.IsDefined(typeof(TaskbarMode), appearance.Mode))
                appearance.Mode = appearance.State == TaskbarState.Base ? TaskbarMode.Acrylic : TaskbarMode.Clear;
            if (!ValidTint(appearance.Tint)) appearance.Tint = "#101114";
            else appearance.Tint = appearance.Tint.ToUpperInvariant();
            if (appearance.Alpha < 0) appearance.Alpha = 0;
            else if (appearance.Alpha > 255) appearance.Alpha = 255;
            if (appearance.State == TaskbarState.Base) appearance.Enabled = true;
        }

        private void NormalizeRules()
        {
            if (Rules == null) Rules = new List<TaskbarRule>();
            var clean = new List<TaskbarRule>();
            foreach (var rule in Rules)
            {
                if (clean.Count >= 32) break;
                if (rule == null || !Enum.IsDefined(typeof(TaskbarMatch), rule.Match)) continue;
                string value = (rule.Value ?? "").Trim();
                if (value.Length == 0 || value.Length > 128 || value.Any(Char.IsControl)) continue;
                rule.Value = value;
                if (!Enum.IsDefined(typeof(TaskbarMode), rule.Mode)) rule.Mode = TaskbarMode.Clear;
                if (!ValidTint(rule.Tint)) rule.Tint = "#101114";
                else rule.Tint = rule.Tint.ToUpperInvariant();
                if (rule.Alpha < 0) rule.Alpha = 0;
                else if (rule.Alpha > 255) rule.Alpha = 255;
                clean.Add(rule);
            }
            Rules = clean;
        }

        private void SyncLegacy()
        {
            var baseLook = FindState(TaskbarState.Base);
            if (baseLook != null)
            {
                Mode = baseLook.Mode;
                Tint = baseLook.Tint;
                Alpha = baseLook.Alpha;
            }
            var maximized = FindState(TaskbarState.Maximized);
            if (maximized != null) { WhenMaximized = maximized.Enabled; MaximizedMode = maximized.Mode; }
            var start = FindState(TaskbarState.Start);
            if (start != null) { WhenStart = start.Enabled; StartMode = start.Mode; }
            var desktop = FindState(TaskbarState.Desktop);
            if (desktop != null) { WhenDesktop = desktop.Enabled; DesktopMode = desktop.Mode; }
            var battery = FindState(TaskbarState.Battery);
            if (battery != null) { WhenBattery = battery.Enabled; BatteryMode = battery.Mode; }
        }

        internal static string Name(TaskbarMode mode)
        {
            switch (mode)
            {
                case TaskbarMode.Clear: return "Clear";
                case TaskbarMode.Acrylic: return "Acrylic";
                case TaskbarMode.Opaque: return "Opaque";
                case TaskbarMode.Blur: return "Blur";
                default: return "Original";
            }
        }
    }

    // Window facts used by the pure taskbar rules below. The native probe fills
    // them in; tests build them directly so no desktop is needed.
    internal sealed class TaskbarWindowFacts
    {
        internal string ClassName = "";
        internal string Title = "";
        internal string ProcessName = "";
        internal bool Visible;
        internal bool Cloaked;
        internal bool Maximized;
        internal bool Desktop;
        internal bool OwnProcess;
    }

    internal sealed class TaskbarSnapshot
    {
        // Top-level visible, non-cloaked windows in z-order, top-most first.
        internal readonly List<TaskbarWindowFacts> Windows = new List<TaskbarWindowFacts>();
        internal TaskbarWindowFacts Foreground;
        internal bool BatterySaver;
    }

    internal sealed class TaskbarLook
    {
        internal TaskbarState State;
        internal TaskbarMode Mode;
        internal string Tint = "#101114";
        internal int Alpha = 140;
        internal string Reason;
        internal bool RuleMatched;

        internal uint WireTint()
        {
            uint argb = TaskbarStyle.Argb(Tint, Alpha);
            if (Mode == TaskbarMode.Blur) return argb & 0x00FFFFFFu;
            if (Mode != TaskbarMode.Acrylic) return argb;
            int red = Lift((argb >> 16) & 0xFF);
            int green = Lift((argb >> 8) & 0xFF);
            int blue = Lift(argb & 0xFF);
            return (argb & 0xFF000000u) | ((uint)red << 16) | ((uint)green << 8) | (uint)blue;
        }

        private static int Lift(uint channel)
        {
            int value = (int)channel;
            return value + (255 - value) * 22 / 100;
        }
    }

    internal static class TaskbarResolver
    {
        internal static TaskbarLook Resolve(TaskbarStyle style, TaskbarSnapshot snapshot, bool preview, TaskbarState? forced)
        {
            if (style == null)
                return new TaskbarLook { State = TaskbarState.Base, Mode = TaskbarMode.Original };
            if (!style.Enabled && !preview)
                return new TaskbarLook { State = TaskbarState.Base, Mode = TaskbarMode.Original, Tint = style.Tint, Alpha = style.Alpha };
            if (preview && forced.HasValue)
                return From(style.Appearance(forced.Value), forced.Value, null, false);
            if (snapshot == null) snapshot = new TaskbarSnapshot();

            var start = style.Appearance(TaskbarState.Start);
            if (start.Enabled && AnyWindow(snapshot, IsStartWindow))
                return From(start, TaskbarState.Start, "the Start menu is open", false);

            var search = style.Appearance(TaskbarState.Search);
            if (search.Enabled && AnyWindow(snapshot, IsSearchWindow))
                return From(search, TaskbarState.Search, "the Search panel is open", false);

            var taskView = style.Appearance(TaskbarState.TaskView);
            if (taskView.Enabled && AnyWindow(snapshot, IsTaskViewWindow))
                return From(taskView, TaskbarState.TaskView, "Task View is open", false);

            var maximized = style.Appearance(TaskbarState.Maximized);
            var foreground = snapshot.Foreground;
            if (maximized.Enabled && foreground != null && foreground.Visible && !foreground.OwnProcess && foreground.Maximized)
            {
                var matched = FirstRule(style, foreground);
                if (matched == null)
                    return From(maximized, TaskbarState.Maximized, "a window is maximised", false);
                if (!matched.Ignore)
                    return FromRule(matched, TaskbarState.Maximized, foreground);
            }

            var visible = style.Appearance(TaskbarState.Visible);
            if (visible.Enabled)
            {
                foreach (var window in snapshot.Windows)
                {
                    if (!IsAppWindow(window)) continue;
                    var matched = FirstRule(style, window);
                    if (matched != null)
                    {
                        if (matched.Ignore) continue;
                        return FromRule(matched, TaskbarState.Visible, window);
                    }
                    return From(visible, TaskbarState.Visible, "a window is open", false);
                }
            }

            var desktop = style.Appearance(TaskbarState.Desktop);
            if (desktop.Enabled && foreground != null && IsDesktopClass(foreground.ClassName ?? ""))
                return From(desktop, TaskbarState.Desktop, "the desktop has focus", false);

            var battery = style.Appearance(TaskbarState.Battery);
            if (battery.Enabled && snapshot.BatterySaver)
                return From(battery, TaskbarState.Battery, "battery saver is on", false);

            return From(style.Appearance(TaskbarState.Base), TaskbarState.Base, null, false);
        }

        private static TaskbarLook From(TaskbarAppearance appearance, TaskbarState state, string reason, bool ruleMatched)
        {
            return new TaskbarLook
            {
                State = state, Mode = appearance.Mode, Tint = appearance.Tint, Alpha = appearance.Alpha,
                Reason = reason, RuleMatched = ruleMatched
            };
        }

        private static TaskbarLook FromRule(TaskbarRule rule, TaskbarState state, TaskbarWindowFacts window)
        {
            return new TaskbarLook
            {
                State = state, Mode = rule.Mode, Tint = rule.Tint, Alpha = rule.Alpha,
                Reason = "a rule matched " + RuleLabel(rule, window), RuleMatched = true
            };
        }

        internal static string RuleLabel(TaskbarRule rule, TaskbarWindowFacts window)
        {
            string name = window == null ? "" : (window.ProcessName ?? "").Trim();
            if (name.Length == 0 && rule != null) name = (rule.Value ?? "").Trim();
            return name.Length == 0 ? "a window" : name;
        }

        private static bool AnyWindow(TaskbarSnapshot snapshot, Func<TaskbarWindowFacts, bool> test)
        {
            foreach (var window in snapshot.Windows)
                if (window != null && test(window)) return true;
            return false;
        }

        internal static bool IsStartWindow(TaskbarWindowFacts window)
        {
            return window != null && window.Visible && !window.Cloaked &&
                ClassIs(window, "Windows.UI.Core.CoreWindow") && TitleIs(window, "Start");
        }

        internal static bool IsSearchWindow(TaskbarWindowFacts window)
        {
            if (window == null || !window.Visible || window.Cloaked) return false;
            if (ClassIs(window, "SearchHost")) return true;
            return ClassIs(window, "Windows.UI.Core.CoreWindow") && TitleIs(window, "Search");
        }

        internal static bool IsTaskViewWindow(TaskbarWindowFacts window)
        {
            if (window == null || !window.Visible || window.Cloaked) return false;
            if (!TitleIs(window, "Task View")) return false;
            return ClassIs(window, "Windows.UI.Core.CoreWindow") || ClassIs(window, "XamlExplorerHostIslandWindow") ||
                ClassIs(window, "TaskViewHost");
        }

        internal static bool IsDesktopClass(string name)
        {
            string text = (name ?? "").Trim();
            return String.Equals(text, "Progman", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(text, "WorkerW", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool IsShellSurface(TaskbarWindowFacts window)
        {
            if (window == null) return true;
            string name = (window.ClassName ?? "").Trim();
            return IsDesktopClass(name) ||
                String.Equals(name, "Shell_TrayWnd", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(name, "Shell_SecondaryTrayWnd", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(name, "SearchHost", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(name, "Windows.UI.Core.CoreWindow", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(name, "XamlExplorerHostIslandWindow", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(name, "TaskViewHost", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(name, "MultitaskingViewFrame", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(name, "TaskListThumbnailWnd", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(name, "ForegroundStaging", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool IsAppWindow(TaskbarWindowFacts window)
        {
            return window != null && window.Visible && !window.Cloaked && !window.Desktop &&
                !window.OwnProcess && !IsShellSurface(window);
        }

        private static bool ClassIs(TaskbarWindowFacts window, string name)
        {
            return String.Equals((window.ClassName ?? "").Trim(), name, StringComparison.OrdinalIgnoreCase);
        }

        private static bool TitleIs(TaskbarWindowFacts window, string title)
        {
            return String.Equals((window.Title ?? "").Trim(), title, StringComparison.OrdinalIgnoreCase);
        }

        internal static TaskbarRule FirstRule(TaskbarStyle style, TaskbarWindowFacts window)
        {
            if (style == null || style.Rules == null || window == null) return null;
            foreach (var rule in style.Rules)
                if (rule != null && RuleMatches(rule, window)) return rule;
            return null;
        }

        internal static bool RuleMatches(TaskbarRule rule, TaskbarWindowFacts window)
        {
            if (rule == null || window == null) return false;
            string value = (rule.Value ?? "").Trim();
            if (value.Length == 0) return false;
            switch (rule.Match)
            {
                case TaskbarMatch.Process: return ProcessMatches(window.ProcessName, value);
                case TaskbarMatch.Class: return Exact(window.ClassName, value);
                case TaskbarMatch.Title: return Exact(window.Title, value);
                default: return false;
            }
        }

        internal static bool ProcessMatches(string processName, string value)
        {
            string left = ProcessStem(processName), right = ProcessStem(value);
            return left.Length > 0 && String.Equals(left, right, StringComparison.OrdinalIgnoreCase);
        }

        private static string ProcessStem(string value)
        {
            string text = (value ?? "").Trim();
            if (text.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) text = text.Substring(0, text.Length - 4);
            return text;
        }

        private static bool Exact(string left, string value)
        {
            string text = (left ?? "").Trim();
            return text.Length > 0 && String.Equals(text, value, StringComparison.OrdinalIgnoreCase);
        }
    }
}
