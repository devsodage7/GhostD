using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Serialization;

namespace GhostD
{
    internal static class TaskbarTests
    {
        private static void Check(bool condition, string requirement)
        {
            if (!condition) throw new InvalidOperationException(requirement);
            Console.WriteLine("PASS: " + requirement);
        }

        private static TaskbarStyle Parse(string xml)
        {
            var serializer = new XmlSerializer(typeof(TaskbarStyle));
            using (var reader = new StringReader(xml))
            {
                var style = (TaskbarStyle)serializer.Deserialize(reader);
                style.Check();
                return style;
            }
        }

        private static string Serialize(TaskbarStyle style)
        {
            var serializer = new XmlSerializer(typeof(TaskbarStyle));
            using (var writer = new StringWriter())
            {
                serializer.Serialize(writer, style);
                return writer.ToString();
            }
        }

        private static TaskbarWindowFacts Window(string className, string title, string process)
        {
            return new TaskbarWindowFacts { ClassName = className, Title = title, ProcessName = process, Visible = true };
        }

        private static TaskbarRule Rule(TaskbarMatch match, string value, TaskbarMode mode, string tint, int alpha, bool ignore)
        {
            return new TaskbarRule { Match = match, Value = value, Mode = mode, Tint = tint, Alpha = alpha, Ignore = ignore };
        }

        private static TaskbarStyle StyledStyle()
        {
            var style = new TaskbarStyle { Enabled = true, Line = true, Tint = "#101114", Alpha = 140 };
            style.Check();
            var looks = new[]
            {
                new object[] { TaskbarState.Base, TaskbarMode.Acrylic, "#101010", 10 },
                new object[] { TaskbarState.Maximized, TaskbarMode.Opaque, "#202020", 20 },
                new object[] { TaskbarState.Start, TaskbarMode.Clear, "#303030", 30 },
                new object[] { TaskbarState.Search, TaskbarMode.Acrylic, "#404040", 40 },
                new object[] { TaskbarState.TaskView, TaskbarMode.Opaque, "#505050", 50 },
                new object[] { TaskbarState.Visible, TaskbarMode.Clear, "#606060", 60 },
                new object[] { TaskbarState.Desktop, TaskbarMode.Blur, "#707070", 70 },
                new object[] { TaskbarState.Battery, TaskbarMode.Original, "#808080", 80 }
            };
            foreach (object[] look in looks)
            {
                var appearance = style.Appearance((TaskbarState)look[0]);
                appearance.Enabled = true;
                appearance.Mode = (TaskbarMode)look[1];
                appearance.Tint = (string)look[2];
                appearance.Alpha = (int)look[3];
            }
            style.Check();
            return style;
        }

        private static TaskbarSnapshot TriggerSnapshot()
        {
            var snapshot = new TaskbarSnapshot { BatterySaver = true };
            var chrome = Window("Chrome_WidgetWin_1", "Inbox - Chrome", "chrome.exe");
            chrome.Maximized = true;
            snapshot.Windows.Add(Window("Windows.UI.Core.CoreWindow", "Start", "StartMenuExperienceHost"));
            snapshot.Windows.Add(Window("SearchHost", "", "SearchHost"));
            snapshot.Windows.Add(Window("XamlExplorerHostIslandWindow", "Task View", "explorer"));
            snapshot.Windows.Add(chrome);
            snapshot.Foreground = chrome;
            return snapshot;
        }

        private static void OldXmlCompatibility()
        {
            string legacy =
                "<TaskbarStyle xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\" " +
                "Enabled=\"true\" Mode=\"Acrylic\" Tint=\"#16202e\" Alpha=\"200\" Line=\"false\" MatchAccent=\"true\" " +
                "WhenMaximized=\"true\" MaximizedMode=\"Opaque\" WhenStart=\"true\" StartMode=\"Clear\" " +
                "WhenDesktop=\"false\" DesktopMode=\"Blur\" WhenBattery=\"true\" BatteryMode=\"Original\" />";
            var style = Parse(legacy);
            Check(style.Enabled && !style.Line && style.MatchAccent && style.Tint == "#16202E" && style.Alpha == 200,
                "old taskbar XML keeps its flat settings");
            Check(style.Appearance(TaskbarState.Maximized).Enabled && style.Appearance(TaskbarState.Maximized).Mode == TaskbarMode.Opaque &&
                style.Appearance(TaskbarState.Maximized).Tint == "#16202E" && style.Appearance(TaskbarState.Maximized).Alpha == 200,
                "old maximized trigger inherits the shared tint and alpha");
            Check(style.Appearance(TaskbarState.Start).Enabled && style.Appearance(TaskbarState.Start).Mode == TaskbarMode.Clear &&
                style.Appearance(TaskbarState.Start).Tint == "#16202E" && style.Appearance(TaskbarState.Start).Alpha == 200,
                "old Start trigger inherits the shared tint and alpha");
            Check(!style.Appearance(TaskbarState.Desktop).Enabled && style.Appearance(TaskbarState.Desktop).Mode == TaskbarMode.Blur &&
                style.Appearance(TaskbarState.Desktop).Tint == "#16202E", "old Desktop look loads unchanged");
            Check(style.Appearance(TaskbarState.Battery).Enabled && style.Appearance(TaskbarState.Battery).Mode == TaskbarMode.Original &&
                style.Appearance(TaskbarState.Battery).Tint == "#16202E" && style.Appearance(TaskbarState.Battery).Alpha == 200,
                "old Battery trigger inherits the shared tint and alpha");
            foreach (TaskbarState state in new[] { TaskbarState.Search, TaskbarState.TaskView, TaskbarState.Visible })
                Check(!style.Appearance(state).Enabled && style.Appearance(state).Tint == "#16202E" && style.Appearance(state).Alpha == 200,
                    "new optional trigger " + state + " stays off and inherits old tint and alpha");

            var empty = Parse("<TaskbarStyle xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\" />");
            Check(!empty.Enabled && empty.Appearance(TaskbarState.Base).Enabled &&
                empty.Appearance(TaskbarState.Base).Mode == TaskbarMode.Acrylic &&
                empty.Appearance(TaskbarState.Base).Tint == "#101114" &&
                empty.Appearance(TaskbarState.Base).Alpha == 140,
                "missing taskbar XML attribute defaults stay off with the 0.8.0 base look");
            Check(empty.States.Count == 8 && empty.States.Select(s => s.State).Distinct().Count() == 8,
                "every taskbar state is present after loading an old file");
        }

        private static void RoundTripAndClamp()
        {
            var style = StyledStyle();
            style.Line = false;
            style.Rules.Add(Rule(TaskbarMatch.Process, " chrome.exe ", TaskbarMode.Opaque, "#abcdef", 200, false));
            style.Rules.Add(Rule(TaskbarMatch.Class, "CabinetWClass", TaskbarMode.Blur, "#223344", 90, false));
            style.Rules.Add(Rule(TaskbarMatch.Title, "Inbox - Chrome", TaskbarMode.Clear, "#334455", 45, true));
            style.Check();
            string xml = Serialize(style);
            Check(xml.Contains("<States>") && xml.Contains("<Rules>"), "new taskbar XML writes states and rules elements");
            var loaded = Parse(xml);
            bool statesEqual = loaded.States.Count == style.States.Count;
            for (int i = 0; statesEqual && i < style.States.Count; ++i)
            {
                var left = style.States[i];
                var right = loaded.States[i];
                statesEqual = left.State == right.State && left.Enabled == right.Enabled && left.Mode == right.Mode &&
                    left.Tint == right.Tint && left.Alpha == right.Alpha;
            }
            Check(statesEqual, "new taskbar XML round-trips every state appearance");
            Check(loaded.Rules.Count == 3 && loaded.Rules[0].Match == TaskbarMatch.Process && loaded.Rules[0].Value == "chrome.exe" &&
                loaded.Rules[0].Mode == TaskbarMode.Opaque && loaded.Rules[0].Tint == "#ABCDEF" && loaded.Rules[0].Alpha == 200 &&
                loaded.Rules[1].Match == TaskbarMatch.Class && loaded.Rules[2].Ignore,
                "new taskbar XML round-trips ordered app rules");
            Check(loaded.Mode == TaskbarMode.Acrylic && loaded.Tint == "#101010" && loaded.Alpha == 10 &&
                loaded.WhenMaximized && loaded.MaximizedMode == TaskbarMode.Opaque &&
                loaded.WhenStart && loaded.StartMode == TaskbarMode.Clear && loaded.WhenDesktop &&
                loaded.DesktopMode == TaskbarMode.Blur && loaded.WhenBattery && loaded.BatteryMode == TaskbarMode.Original,
                "flat legacy fields stay in sync with per-state appearances");

            var clamped = new TaskbarStyle
            {
                Enabled = true, Mode = (TaskbarMode)99, Tint = "not-a-tint", Alpha = 999,
                MaximizedMode = (TaskbarMode)77, StartMode = (TaskbarMode)77,
                DesktopMode = (TaskbarMode)77, BatteryMode = (TaskbarMode)77,
                States = new List<TaskbarAppearance>
                {
                    null,
                    new TaskbarAppearance { State = TaskbarState.Base, Enabled = false, Mode = (TaskbarMode)88, Tint = "bad", Alpha = -7 },
                    new TaskbarAppearance { State = TaskbarState.Maximized, Enabled = true, Mode = TaskbarMode.Blur, Tint = "#a0b0c0", Alpha = 300 },
                    new TaskbarAppearance { State = TaskbarState.Maximized, Enabled = false, Mode = TaskbarMode.Clear, Tint = "#111111", Alpha = 1 },
                    new TaskbarAppearance { State = (TaskbarState)55, Enabled = true, Mode = TaskbarMode.Clear, Tint = "#111111", Alpha = 1 }
                },
                Rules = null
            };
            clamped.Check();
            Check(clamped.Mode == TaskbarMode.Acrylic && clamped.Tint == "#101114" && clamped.Alpha == 0,
                "invalid flat fields fall back and sync to the cleaned Base appearance");
            Check(clamped.States.Count == 8 && clamped.States.Select(s => s.State).Distinct().Count() == 8,
                "duplicate and unknown taskbar states are removed");
            Check(clamped.Appearance(TaskbarState.Base).Enabled &&
                clamped.Appearance(TaskbarState.Base).Tint == "#101114" &&
                clamped.Appearance(TaskbarState.Base).Alpha == 0,
                "Base stays enabled and clamps its own tint and alpha");
            Check(clamped.Appearance(TaskbarState.Maximized).Mode == TaskbarMode.Blur &&
                clamped.Appearance(TaskbarState.Maximized).Tint == "#A0B0C0" &&
                clamped.Appearance(TaskbarState.Maximized).Alpha == 255,
                "first valid per-state appearance survives and clamps");
            Check(clamped.Rules != null && clamped.Rules.Count == 0, "null app rules normalise to an empty list");

            var ruleStyle = new TaskbarStyle
            {
                Rules = new List<TaskbarRule>
                {
                    null,
                    new TaskbarRule { Match = (TaskbarMatch)99, Value = "bad", Mode = TaskbarMode.Clear, Tint = "#101114", Alpha = 140 },
                    new TaskbarRule { Match = TaskbarMatch.Process, Value = "   ", Mode = TaskbarMode.Clear, Tint = "#101114", Alpha = 140 },
                    new TaskbarRule { Match = TaskbarMatch.Process, Value = "bad\nvalue", Mode = TaskbarMode.Clear, Tint = "#101114", Alpha = 140 },
                    new TaskbarRule { Match = TaskbarMatch.Process, Value = new string('x', 129), Mode = TaskbarMode.Clear, Tint = "#101114", Alpha = 140 },
                    new TaskbarRule { Match = TaskbarMatch.Process, Value = "  Chrome.EXE  ", Mode = (TaskbarMode)99, Tint = "xyz", Alpha = 999 },
                    new TaskbarRule { Match = TaskbarMatch.Title, Value = new string('t', 128), Mode = TaskbarMode.Blur, Tint = "#abcdef", Alpha = -4 }
                }
            };
            ruleStyle.Check();
            Check(ruleStyle.Rules.Count == 2, "corrupt and oversized taskbar rules are dropped without crashing");
            Check(ruleStyle.Rules[0].Value == "Chrome.EXE" && ruleStyle.Rules[0].Mode == TaskbarMode.Clear &&
                ruleStyle.Rules[0].Tint == "#101114" && ruleStyle.Rules[0].Alpha == 255,
                "valid rule defaults and clamps invalid mode, tint and alpha");
            Check(ruleStyle.Rules[1].Value.Length == 128 && ruleStyle.Rules[1].Tint == "#ABCDEF" &&
                ruleStyle.Rules[1].Alpha == 0, "128 character rule values survive and clamp");

            var many = new TaskbarStyle { Rules = new List<TaskbarRule>() };
            for (int i = 0; i < 40; ++i)
                many.Rules.Add(Rule(TaskbarMatch.Title, "Window " + i, TaskbarMode.Clear, "#101114", 140, false));
            many.Check();
            Check(many.Rules.Count == 32 && many.Rules[0].Value == "Window 0" && many.Rules[31].Value == "Window 31",
                "app rules are capped at 32 in order");

            Check(TaskbarStyle.ValidTint("#a1B2c3") && !TaskbarStyle.ValidTint("a1B2c3") &&
                !TaskbarStyle.ValidTint("#a1B2c") && !TaskbarStyle.ValidTint("#GGGGGG"),
                "tint validation requires a seven character hash colour");
            Check(TaskbarStyle.Argb("#A1B2C3", 128) == 0x80A1B2C3u &&
                TaskbarStyle.Argb("bad", 999) == 0xFF101114u,
                "ARGB packing clamps alpha and falls back on invalid tint");
        }

        private static void PerStateResolution()
        {
            var style = StyledStyle();
            var app = Window("EditorWindow", "Editor", "editor.exe");
            var minimized = new TaskbarSnapshot();
            minimized.Windows.Add(app);
            minimized.Foreground = app;
            var maximized = new TaskbarSnapshot();
            var maxFacts = Window("EditorWindow", "Editor", "editor.exe");
            maxFacts.Maximized = true;
            maximized.Windows.Add(maxFacts);
            maximized.Foreground = maxFacts;
            var start = new TaskbarSnapshot();
            start.Windows.Add(Window("Windows.UI.Core.CoreWindow", "Start", "StartMenuExperienceHost"));
            var search = new TaskbarSnapshot();
            search.Windows.Add(Window("SearchHost", "", "SearchHost"));
            var taskView = new TaskbarSnapshot();
            taskView.Windows.Add(Window("XamlExplorerHostIslandWindow", "Task View", "explorer.exe"));
            var desktop = new TaskbarSnapshot();
            desktop.Foreground = new TaskbarWindowFacts { ClassName = "Progman", Title = "", ProcessName = "explorer", Visible = true, Desktop = true };
            var battery = new TaskbarSnapshot { BatterySaver = true };

            var expected = new[]
            {
                new object[] { TaskbarState.Base, new TaskbarSnapshot(), TaskbarMode.Acrylic, "#101010", 10 },
                new object[] { TaskbarState.Maximized, maximized, TaskbarMode.Opaque, "#202020", 20 },
                new object[] { TaskbarState.Start, start, TaskbarMode.Clear, "#303030", 30 },
                new object[] { TaskbarState.Search, search, TaskbarMode.Acrylic, "#404040", 40 },
                new object[] { TaskbarState.TaskView, taskView, TaskbarMode.Opaque, "#505050", 50 },
                new object[] { TaskbarState.Visible, minimized, TaskbarMode.Clear, "#606060", 60 },
                new object[] { TaskbarState.Desktop, desktop, TaskbarMode.Blur, "#707070", 70 },
                new object[] { TaskbarState.Battery, battery, TaskbarMode.Original, "#808080", 80 }
            };
            foreach (object[] test in expected)
            {
                var look = TaskbarResolver.Resolve(style, (TaskbarSnapshot)test[1], false, null);
                Check(look.State == (TaskbarState)test[0] && look.Mode == (TaskbarMode)test[2] &&
                    look.Tint == (string)test[3] && look.Alpha == (int)test[4],
                    "per-state appearance resolves for " + test[0]);
            }
            var baseLook = TaskbarResolver.Resolve(style, new TaskbarSnapshot(), false, null);
            Check(baseLook.Reason == null && !baseLook.RuleMatched, "base look has no trigger reason");

            var disabled = StyledStyle();
            disabled.Appearance(TaskbarState.Visible).Enabled = false;
            disabled.Appearance(TaskbarState.Search).Enabled = false;
            disabled.Appearance(TaskbarState.TaskView).Enabled = false;
            var visibleFallback = TaskbarResolver.Resolve(disabled, minimized, false, null);
            Check(visibleFallback.State == TaskbarState.Base && visibleFallback.Tint == "#101010",
                "disabled visible state falls back to the base appearance");

            var off = new TaskbarStyle { Enabled = false, Tint = "#445566", Alpha = 77 };
            var offLook = TaskbarResolver.Resolve(off, minimized, false, null);
            Check(offLook.State == TaskbarState.Base && offLook.Mode == TaskbarMode.Original, "disabled taskbar styling stays Original");
            off.Enabled = true;
            off.Check();
            foreach (TaskbarState state in Enum.GetValues(typeof(TaskbarState)))
            {
                off.Enabled = false;
                var previewLook = TaskbarResolver.Resolve(off, null, true, state);
                var expectedLook = off.Appearance(state);
                Check(previewLook.State == state && previewLook.Mode == expectedLook.Mode &&
                    previewLook.Tint == expectedLook.Tint && previewLook.Alpha == expectedLook.Alpha,
                    "preview forced state works while styling is off for " + state);
            }
        }

        private static void PrecedenceAndPredicates()
        {
            Check(TaskbarResolver.IsStartWindow(Window("Windows.UI.Core.CoreWindow", "Start", "StartMenuExperienceHost")),
                "Start trigger matches a visible uncloaked CoreWindow titled Start");
            Check(!TaskbarResolver.IsStartWindow(new TaskbarWindowFacts { ClassName = "Windows.UI.Core.CoreWindow", Title = "Start", Visible = true, Cloaked = true }),
                "cloaked Start window is ignored");
            Check(!TaskbarResolver.IsSearchWindow(Window("Windows.UI.Core.CoreWindow", "Start", "StartMenuExperienceHost")),
                "Search predicate does not misread the Start window");
            Check(TaskbarResolver.IsSearchWindow(Window("SearchHost", "", "SearchHost")) &&
                TaskbarResolver.IsSearchWindow(Window("Windows.UI.Core.CoreWindow", "Search", "SearchHost")),
                "Search trigger matches SearchHost or CoreWindow titled Search");
            Check(!TaskbarResolver.IsSearchWindow(Window("SearchHost", "", "SearchHost") == null ? null : new TaskbarWindowFacts { ClassName = "SearchHost", Visible = false }),
                "hidden SearchHost does not trigger");
            Check(TaskbarResolver.IsTaskViewWindow(Window("XamlExplorerHostIslandWindow", "Task View", "explorer")) &&
                TaskbarResolver.IsTaskViewWindow(Window("Windows.UI.Core.CoreWindow", "Task View", "explorer")) &&
                !TaskbarResolver.IsTaskViewWindow(Window("Notepad", "Task View", "notepad")) &&
                !TaskbarResolver.IsTaskViewWindow(new TaskbarWindowFacts { ClassName = "TaskViewHost", Title = "Task View", Visible = true, Cloaked = true }),
                "Task View trigger checks class, title, visibility and cloak");
            var app = Window("EditorWindow", "Editor", "editor.exe");
            Check(TaskbarResolver.IsAppWindow(app), "regular visible top-level app window counts as Visible window");
            Check(!TaskbarResolver.IsAppWindow(new TaskbarWindowFacts { ClassName = "EditorWindow", Visible = true, OwnProcess = true }) &&
                !TaskbarResolver.IsAppWindow(new TaskbarWindowFacts { ClassName = "EditorWindow", Visible = true, Cloaked = true }) &&
                !TaskbarResolver.IsAppWindow(new TaskbarWindowFacts { ClassName = "EditorWindow", Visible = false }) &&
                !TaskbarResolver.IsAppWindow(new TaskbarWindowFacts { ClassName = "Progman", Visible = true, Desktop = true }) &&
                !TaskbarResolver.IsAppWindow(Window("Shell_TrayWnd", "", "explorer")) &&
                !TaskbarResolver.IsAppWindow(Window("XamlExplorerHostIslandWindow", "Task View", "explorer")),
                "Visible window ignores own, hidden, cloaked, desktop and shell surfaces");

            var style = StyledStyle();
            var snapshot = TriggerSnapshot();
            Check(TaskbarResolver.Resolve(style, snapshot, false, null).State == TaskbarState.Start, "Start beats Search, Task View, Maximized, Visible and Battery");
            style.Appearance(TaskbarState.Start).Enabled = false;
            Check(TaskbarResolver.Resolve(style, snapshot, false, null).State == TaskbarState.Search, "Search beats Task View, Maximized, Visible and Battery");
            style.Appearance(TaskbarState.Search).Enabled = false;
            Check(TaskbarResolver.Resolve(style, snapshot, false, null).State == TaskbarState.TaskView, "Task View beats Maximized, Visible and Battery");
            style.Appearance(TaskbarState.TaskView).Enabled = false;
            Check(TaskbarResolver.Resolve(style, snapshot, false, null).State == TaskbarState.Maximized, "Maximized beats Visible and Battery");
            style.Appearance(TaskbarState.Maximized).Enabled = false;
            Check(TaskbarResolver.Resolve(style, snapshot, false, null).State == TaskbarState.Visible, "Visible window beats Battery");
            style.Appearance(TaskbarState.Visible).Enabled = false;
            Check(TaskbarResolver.Resolve(style, snapshot, false, null).State == TaskbarState.Battery, "Battery is checked after window triggers");
            style.Appearance(TaskbarState.Battery).Enabled = false;
            Check(TaskbarResolver.Resolve(style, snapshot, false, null).State == TaskbarState.Base, "Base is the final fallback");

            var deskStyle = StyledStyle();
            var desktop = new TaskbarSnapshot { BatterySaver = true };
            desktop.Foreground = new TaskbarWindowFacts { ClassName = "WorkerW", Visible = true, Desktop = true, ProcessName = "explorer" };
            Check(TaskbarResolver.Resolve(deskStyle, desktop, false, null).State == TaskbarState.Desktop, "Desktop focused beats battery saver");
            deskStyle.Appearance(TaskbarState.Desktop).Enabled = false;
            Check(TaskbarResolver.Resolve(deskStyle, desktop, false, null).State == TaskbarState.Battery, "Battery saver applies once desktop rule is off");
            deskStyle.Appearance(TaskbarState.Battery).Enabled = false;
            Check(TaskbarResolver.Resolve(deskStyle, desktop, false, null).State == TaskbarState.Base, "Desktop without lower triggers falls back to Base");

            var startReason = TaskbarResolver.Resolve(StyledStyle(), TriggerSnapshot(), false, null).Reason;
            var noStart = StyledStyle();
            noStart.Appearance(TaskbarState.Start).Enabled = false;
            var searchReason = TaskbarResolver.Resolve(noStart, TriggerSnapshot(), false, null).Reason;
            Check(startReason == "the Start menu is open" && searchReason == "the Search panel is open",
                "trigger reasons keep their readable wording");
        }

        private static TaskbarStyle RuleStyle()
        {
            var style = new TaskbarStyle { Enabled = true, Tint = "#101010", Alpha = 10 };
            style.Check();
            style.Appearance(TaskbarState.Maximized).Enabled = true;
            style.Appearance(TaskbarState.Maximized).Mode = TaskbarMode.Acrylic;
            style.Appearance(TaskbarState.Maximized).Tint = "#111111";
            style.Appearance(TaskbarState.Maximized).Alpha = 100;
            style.Appearance(TaskbarState.Visible).Enabled = true;
            style.Appearance(TaskbarState.Visible).Mode = TaskbarMode.Clear;
            style.Appearance(TaskbarState.Visible).Tint = "#222222";
            style.Appearance(TaskbarState.Visible).Alpha = 120;
            return style;
        }

        private static TaskbarSnapshot MaximizedChrome()
        {
            var snapshot = new TaskbarSnapshot();
            var chrome = Window("Chrome_WidgetWin_1", "Inbox - Chrome", "chrome.exe");
            chrome.Maximized = true;
            snapshot.Windows.Add(chrome);
            snapshot.Foreground = chrome;
            return snapshot;
        }

        private static void RuleMatching()
        {
            var byProcess = RuleStyle();
            byProcess.Rules.Add(Rule(TaskbarMatch.Process, "  CHROME.EXE  ", TaskbarMode.Opaque, "#abcdef", 210, false));
            byProcess.Check();
            var look = TaskbarResolver.Resolve(byProcess, MaximizedChrome(), false, null);
            Check(look.State == TaskbarState.Maximized && look.RuleMatched && look.Mode == TaskbarMode.Opaque &&
                look.Tint == "#ABCDEF" && look.Alpha == 210,
                "process rule overrides mode, tint and alpha case-insensitively with .exe");
            Check(look.Reason == "a rule matched chrome.exe", "rule reason names the matched process");

            var byStem = RuleStyle();
            byStem.Rules.Add(Rule(TaskbarMatch.Process, "Chrome", TaskbarMode.Blur, "#112233", 50, false));
            byStem.Check();
            Check(TaskbarResolver.Resolve(byStem, MaximizedChrome(), false, null).Tint == "#112233",
                "process rule without .exe still matches the process stem");

            var byClass = RuleStyle();
            byClass.Rules.Add(Rule(TaskbarMatch.Class, " chrome_widgetwin_1 ", TaskbarMode.Clear, "#334455", 77, false));
            byClass.Check();
            var classLook = TaskbarResolver.Resolve(byClass, MaximizedChrome(), false, null);
            Check(classLook.State == TaskbarState.Maximized && classLook.RuleMatched && classLook.Tint == "#334455",
                "window class rule is trimmed and case-insensitive");

            var byTitle = RuleStyle();
            byTitle.Rules.Add(Rule(TaskbarMatch.Title, "  inbox - chrome  ", TaskbarMode.Opaque, "#445566", 88, false));
            byTitle.Check();
            var titleLook = TaskbarResolver.Resolve(byTitle, MaximizedChrome(), false, null);
            Check(titleLook.State == TaskbarState.Maximized && titleLook.RuleMatched && titleLook.Tint == "#445566",
                "exact window title rule is trimmed and case-insensitive");
            var partial = RuleStyle();
            partial.Rules.Add(Rule(TaskbarMatch.Title, "Inbox", TaskbarMode.Opaque, "#445566", 88, false));
            partial.Check();
            var partialLook = TaskbarResolver.Resolve(partial, MaximizedChrome(), false, null);
            Check(!partialLook.RuleMatched && partialLook.Tint == "#111111", "title rule requires an exact match, not a substring");

            var firstWins = RuleStyle();
            firstWins.Rules.Add(Rule(TaskbarMatch.Process, "chrome.exe", TaskbarMode.Opaque, "#AAAAAA", 200, false));
            firstWins.Rules.Add(Rule(TaskbarMatch.Process, "chrome.exe", TaskbarMode.Clear, "#BBBBBB", 80, false));
            firstWins.Check();
            var firstLook = TaskbarResolver.Resolve(firstWins, MaximizedChrome(), false, null);
            Check(firstLook.RuleMatched && firstLook.Tint == "#AAAAAA" && firstLook.Alpha == 200,
                "first matching rule wins in list order");

            var ignoredMax = RuleStyle();
            ignoredMax.Appearance(TaskbarState.Visible).Enabled = false;
            ignoredMax.Rules.Add(Rule(TaskbarMatch.Process, "chrome.exe", TaskbarMode.Opaque, "#CCCCCC", 180, true));
            ignoredMax.Rules.Add(Rule(TaskbarMatch.Title, "Inbox - Chrome", TaskbarMode.Opaque, "#DDDDDD", 190, false));
            ignoredMax.Check();
            var ignoredLook = TaskbarResolver.Resolve(ignoredMax, MaximizedChrome(), false, null);
            Check(ignoredLook.State == TaskbarState.Base && !ignoredLook.RuleMatched && ignoredLook.Tint == "#101010",
                "an earlier ignore rule wins and skips Maximized trigger for that window");

            var visibleOnly = RuleStyle();
            var chrome = Window("Chrome_WidgetWin_1", "Inbox - Chrome", "chrome.exe");
            var notepad = Window("Notepad", "Notes", "notepad.exe");
            var twoWindows = new TaskbarSnapshot();
            twoWindows.Windows.Add(chrome);
            twoWindows.Windows.Add(notepad);
            twoWindows.Foreground = new TaskbarWindowFacts { ClassName = "Shell_TrayWnd", Visible = true };
            visibleOnly.Rules.Add(Rule(TaskbarMatch.Process, "chrome.exe", TaskbarMode.Opaque, "#EEEEEE", 240, true));
            visibleOnly.Check();
            var visibleLook = TaskbarResolver.Resolve(visibleOnly, twoWindows, false, null);
            Check(visibleLook.State == TaskbarState.Visible && !visibleLook.RuleMatched && visibleLook.Tint == "#222222",
                "ignored window is skipped while another ordinary app window still triggers Visible");
            var single = new TaskbarSnapshot();
            single.Windows.Add(chrome);
            single.Foreground = new TaskbarWindowFacts { ClassName = "Shell_TrayWnd", Visible = true };
            var singleLook = TaskbarResolver.Resolve(visibleOnly, single, false, null);
            Check(singleLook.State == TaskbarState.Base, "ignoring the only app window hides Visible trigger");

            var visibleRule = RuleStyle();
            visibleRule.Rules.Add(Rule(TaskbarMatch.Process, "chrome.exe", TaskbarMode.Opaque, "#123456", 150, false));
            visibleRule.Rules.Add(Rule(TaskbarMatch.Process, "notepad.exe", TaskbarMode.Clear, "#654321", 50, false));
            visibleRule.Check();
            var visibleRuleLook = TaskbarResolver.Resolve(visibleRule, twoWindows, false, null);
            Check(visibleRuleLook.State == TaskbarState.Visible && visibleRuleLook.RuleMatched &&
                visibleRuleLook.Tint == "#123456" && visibleRuleLook.Alpha == 150 &&
                visibleRuleLook.Reason == "a rule matched chrome.exe",
                "Visible rule matches the first app window in z-order rather than a later window");

            var triggers = StyledStyle();
            triggers.Rules.Add(Rule(TaskbarMatch.Class, "Windows.UI.Core.CoreWindow", TaskbarMode.Blur, "#FFFFFF", 255, false));
            triggers.Rules.Add(Rule(TaskbarMatch.Class, "Progman", TaskbarMode.Blur, "#FFFFFF", 255, false));
            triggers.Check();
            var startSnap = new TaskbarSnapshot();
            startSnap.Windows.Add(Window("Windows.UI.Core.CoreWindow", "Start", "StartMenuExperienceHost"));
            var startLook = TaskbarResolver.Resolve(triggers, startSnap, false, null);
            Check(startLook.State == TaskbarState.Start && !startLook.RuleMatched && startLook.Tint == "#303030",
                "app rules do not override the Start appearance");
            var desktopSnap = new TaskbarSnapshot();
            desktopSnap.Foreground = new TaskbarWindowFacts { ClassName = "Progman", Visible = true, Desktop = true };
            var desktopLook = TaskbarResolver.Resolve(triggers, desktopSnap, false, null);
            Check(desktopLook.State == TaskbarState.Desktop && !desktopLook.RuleMatched && desktopLook.Tint == "#707070",
                "app rules do not override the Desktop appearance");

            Check(TaskbarResolver.FirstRule(byProcess, null) == null && TaskbarResolver.FirstRule(null, chrome) == null &&
                !TaskbarResolver.RuleMatches(null, chrome) && !TaskbarResolver.RuleMatches(byProcess.Rules[0], null),
                "rule helpers tolerate missing style, rule or window facts");
            var corrupt = RuleStyle();
            corrupt.Rules = new List<TaskbarRule>
            {
                null,
                new TaskbarRule { Match = (TaskbarMatch)99, Value = "chrome.exe", Mode = TaskbarMode.Opaque, Tint = "#000000", Alpha = 10 }
            };
            Check(TaskbarResolver.FirstRule(corrupt, chrome) == null, "unrecognised rule match kind never matches");
        }

        private static void RestorePathsForAllStates()
        {
            var style = StyledStyle();
            foreach (TaskbarState state in Enum.GetValues(typeof(TaskbarState)))
            {
                var look = TaskbarHost.Look(style, true, state);
                var appearance = style.Appearance(state);
                Check(look.State == state && look.Mode == appearance.Mode && look.Tint == appearance.Tint && look.Alpha == appearance.Alpha,
                    "preview look passes through " + state + " without a desktop");
                TaskbarHost.Sync(style, true, state);
                TaskbarHost.Restore();
                TaskbarHost.Shutdown();
            }
            Check(TaskbarHost.Status == "Styling is off.", "restore resets status when no helper was loaded");
            TaskbarHost.Sync(null, false);
            TaskbarHost.Sync(new TaskbarStyle { Enabled = false }, false);
            Check(TaskbarHost.Status == "Styling is off.", "disabled styling stays off after null and disabled sync");
            Check(TaskbarResolver.Resolve(null, null, false, null).Mode == TaskbarMode.Original &&
                TaskbarResolver.Resolve(style, null, false, null).State == TaskbarState.Base,
                "missing style or empty snapshot falls back safely");
        }

        private static int Main()
        {
            try
            {
                OldXmlCompatibility();
                RoundTripAndClamp();
                PerStateResolution();
                PrecedenceAndPredicates();
                RuleMatching();
                RestorePathsForAllStates();
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("FAIL: " + error);
                return 1;
            }
        }
    }
}
