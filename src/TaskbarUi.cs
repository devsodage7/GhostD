using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace GhostD
{
    internal sealed partial class Studio
    {
        private static readonly string[] taskbarTints = { "#101114", "#16202E", "#14261F", "#2A1A20", "#3A3129", "#EDEAE2" };
        private static readonly string[] taskbarTintNames = { "Graphite", "Ink", "Moss", "Wine", "Walnut", "Paper" };
        private static readonly string[] taskbarRuleKeys = { "maximized", "start", "desktop", "battery", "search", "taskview", "visible" };
        private static readonly string[] taskbarRuleLabels = { "Maximised window", "Start menu open", "Desktop focused", "Battery saver", "Search open", "Task View open", "Any window open" };
        private static readonly TaskbarState[] taskbarStateOrder = { TaskbarState.Base, TaskbarState.Maximized, TaskbarState.Start, TaskbarState.Search, TaskbarState.TaskView, TaskbarState.Visible, TaskbarState.Desktop, TaskbarState.Battery };
        private static readonly string[] taskbarStateLabels = { "Always", "Maximised window", "Start menu open", "Search open", "Task View open", "Any window open", "Desktop focused", "Battery saver" };
        private static readonly int[] taskbarAlphas = { 0, 70, 140, 200, 255 };

        private readonly Dictionary<TaskbarMode, RadioButton> taskbarModes = new Dictionary<TaskbarMode, RadioButton>();
        private readonly Dictionary<string, CheckBox> taskbarRules = new Dictionary<string, CheckBox>();
        private readonly Dictionary<string, Button> taskbarRuleButtons = new Dictionary<string, Button>();
        private readonly List<Border> taskbarTintDots = new List<Border>();
        private readonly List<RadioButton> taskbarAlphaChips = new List<RadioButton>();
        private DateTime previewUntil = DateTime.MinValue;
        private bool taskbarReady;
        private bool updatingTaskbar;
        private bool updatingTaskbarRules;
        private TaskbarState taskbarEditing = TaskbarState.Base;
        private int taskbarRuleIndex = -1;

        internal TaskbarStyle Taskbar { get { return profile.Taskbar; } }
        internal bool Previewing { get { return previewUntil != DateTime.MinValue && DateTime.UtcNow < previewUntil; } }
        private TaskbarState? PreviewState { get { return Previewing ? taskbarEditing : (TaskbarState?)null; } }

        private void BuildTaskbar()
        {
            Taskbar.Check();
            var panel = Get<UniformGrid>("TaskbarModes");
            foreach (TaskbarMode mode in Enum.GetValues(typeof(TaskbarMode)))
            {
                TaskbarMode choice = mode;
                var card = new RadioButton
                {
                    Style = StyleOf("ModeCard"), Content = TaskbarStyle.Name(choice),
                    GroupName = "GhostDTaskbarMode", Tag = "tb-mode",
                    CommandParameter = choice.ToString(), VerticalContentAlignment = VerticalAlignment.Center
                };
                AutomationProperties.SetName(card, TaskbarStyle.Name(choice) + " taskbar");
                AutomationProperties.SetAutomationId(card, "TaskbarMode" + choice);
                panel.Children.Add(card);
                taskbarModes.Add(choice, card);
            }

            for (int i = 0; i < taskbarTints.Length; ++i)
            {
                int index = i;
                var dot = new Border
                {
                    BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(14), Padding = new Thickness(3),
                    Child = new Ellipse { Fill = BrushOf(taskbarTints[i]), Width = 17, Height = 17 }
                };
                var pick = new Button
                {
                    Content = dot, Style = StyleOf("Flat"), Padding = new Thickness(1), Margin = new Thickness(0, 0, 8, 0),
                    ToolTip = taskbarTintNames[i], Tag = "tb-swatch", CommandParameter = taskbarTints[i]
                };
                AutomationProperties.SetName(pick, taskbarTintNames[i] + " tint");
                taskbarTintDots.Add(dot);
                Get<StackPanel>("TaskbarTints").Children.Add(pick);
            }

            foreach (int alpha in taskbarAlphas)
            {
                int value = alpha;
                var chip = new RadioButton
                {
                    Content = Percent(value), GroupName = "GhostDTaskbarAlpha", Tag = "tb-alpha",
                    CommandParameter = value.ToString(), Margin = new Thickness(0, 0, 5, 0),
                    Padding = new Thickness(8, 4, 8, 4), FontSize = 11
                };
                AutomationProperties.SetName(chip, Percent(value) + " tint strength");
                taskbarAlphaChips.Add(chip);
                Get<StackPanel>("TaskbarAlphas").Children.Add(chip);
            }

            for (int i = 0; i < taskbarRuleKeys.Length; ++i)
            {
                string key = taskbarRuleKeys[i];
                var row = new Grid { Margin = new Thickness(0, 0, 12, 6) };
                var check = new CheckBox { Content = taskbarRuleLabels[i], Tag = "tb-rule", CommandParameter = key };
                AutomationProperties.SetName(check, taskbarRuleLabels[i]);
                var button = new Button
                {
                    Style = StyleOf("Flat"), Tag = "tb-rule-mode", CommandParameter = key,
                    HorizontalAlignment = HorizontalAlignment.Right, MinWidth = 88,
                    Padding = new Thickness(8, 4, 8, 4), FontSize = 11.5, ToolTip = "Change this rule's look"
                };
                AutomationProperties.SetName(button, "Look for " + taskbarRuleLabels[i]);
                row.Children.Add(check);
                row.Children.Add(button);
                taskbarRules.Add(key, check);
                taskbarRuleButtons.Add(key, button);
                Get<Panel>("TaskbarRules").Children.Add(row);
            }

            var stateList = Get<ComboBox>("TaskbarStateList");
            stateList.ItemsSource = taskbarStateLabels;
            stateList.SelectedIndex = 0;
            stateList.SelectionChanged += delegate
            {
                if (updatingTaskbar || !taskbarReady) return;
                int index = Get<ComboBox>("TaskbarStateList").SelectedIndex;
                if (index < 0 || index >= taskbarStateOrder.Length) return;
                taskbarEditing = taskbarStateOrder[index];
                UpdateTaskbar();
            };

            var matchBox = Get<ComboBox>("TaskbarRuleMatch");
            matchBox.ItemsSource = new[] { "Process name", "Window class", "Exact window title" };
            matchBox.SelectedIndex = 0;
            var modeBox = Get<ComboBox>("TaskbarRuleMode");
            var modeNames = new List<string>();
            foreach (TaskbarMode mode in Enum.GetValues(typeof(TaskbarMode))) modeNames.Add(TaskbarStyle.Name(mode));
            modeBox.ItemsSource = modeNames;
            modeBox.SelectedIndex = (int)TaskbarMode.Clear;
            Get<TextBox>("TaskbarRuleTint").Text = "#101114";
            Get<TextBox>("TaskbarRuleAlpha").Text = "140";
            Get<Button>("TaskbarRuleAdd").Click += delegate { AddTaskbarRule(); };
            Get<Button>("TaskbarRuleRemove").Click += delegate { RemoveTaskbarRule(); };
            Get<Button>("TaskbarRuleUp").Click += delegate { MoveTaskbarRule(-1); };
            Get<Button>("TaskbarRuleDown").Click += delegate { MoveTaskbarRule(1); };
            Get<ListBox>("TaskbarRuleList").SelectionChanged += delegate
            {
                if (updatingTaskbarRules) return;
                taskbarRuleIndex = Get<ListBox>("TaskbarRuleList").SelectedIndex;
                UpdateTaskbarRuleButtons();
            };

            foreach (var pair in taskbarModes) pair.Value.Checked += ModeChecked;
            foreach (var chip in taskbarAlphaChips) chip.Checked += AlphaChecked;
            foreach (var check in taskbarRules.Values)
            {
                check.Checked += RuleChanged;
                check.Unchecked += RuleChanged;
            }
            Get<ToggleButton>("TaskbarOn").Checked += TaskbarToggled;
            Get<ToggleButton>("TaskbarOn").Unchecked += TaskbarToggled;
            Get<CheckBox>("TopLine").Checked += TaskbarOptionChanged;
            Get<CheckBox>("TopLine").Unchecked += TaskbarOptionChanged;
            Get<CheckBox>("MatchAccent").Checked += TaskbarOptionChanged;
            Get<CheckBox>("MatchAccent").Unchecked += TaskbarOptionChanged;

            var hex = Get<TextBox>("TintHex");
            hex.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key != Key.Enter) return;
                CommitTintHex();
                e.Handled = true;
            };
            hex.LostFocus += delegate { CommitTintHex(); };

            taskbarReady = true;
            UpdateTaskbar();
        }

        private static string Percent(int alpha)
        {
            return ((alpha * 100 + 127) / 255) + "%";
        }

        private void UpdateTaskbar()
        {
            if (!taskbarReady) return;
            var style = Taskbar;
            var current = style.Appearance(taskbarEditing);
            updatingTaskbar = true;
            try
            {
                Get<ToggleButton>("TaskbarOn").IsChecked = style.Enabled;
                Get<CheckBox>("TopLine").IsChecked = style.Line;
                Get<CheckBox>("MatchAccent").IsChecked = style.MatchAccent;

                int stateIndex = Array.IndexOf(taskbarStateOrder, taskbarEditing);
                if (stateIndex < 0) stateIndex = 0;
                var stateList = Get<ComboBox>("TaskbarStateList");
                if (stateList.SelectedIndex != stateIndex) stateList.SelectedIndex = stateIndex;

                foreach (var pair in taskbarModes)
                {
                    pair.Value.IsChecked = current.Mode == pair.Key;
                    pair.Value.Background = ModeBrush(pair.Key, current.Tint, current.Alpha);
                }
                for (int i = 0; i < taskbarTintDots.Count; ++i)
                    taskbarTintDots[i].BorderBrush = String.Equals(current.Tint, taskbarTints[i], StringComparison.OrdinalIgnoreCase)
                        ? Brushes.White : Brushes.Transparent;
                foreach (var chip in taskbarAlphaChips)
                    chip.IsChecked = Int32.Parse(chip.CommandParameter.ToString()) == current.Alpha;
                var hex = Get<TextBox>("TintHex");
                if (!hex.IsKeyboardFocused) hex.Text = current.Tint;
                Get<TextBlock>("TintLabel").Text = TintName(current.Tint) + "  ·  " + Percent(current.Alpha);

                foreach (string key in taskbarRuleKeys)
                {
                    taskbarRules[key].IsChecked = RuleOn(key);
                    taskbarRuleButtons[key].Content = TaskbarStyle.Name(RuleMode(key));
                }
                RefreshTaskbarRules();
            }
            finally
            {
                updatingTaskbar = false;
            }
            UpdateTaskbarState();
        }

        private void RefreshTaskbarRules()
        {
            var list = Get<ListBox>("TaskbarRuleList");
            if (Taskbar.Rules == null) Taskbar.Rules = new List<TaskbarRule>();
            var rules = Taskbar.Rules;
            if (rules.Count == 0) taskbarRuleIndex = -1;
            else if (taskbarRuleIndex >= rules.Count) taskbarRuleIndex = rules.Count - 1;
            var labels = new List<string>();
            foreach (var rule in rules) labels.Add(DescribeRule(rule));
            updatingTaskbarRules = true;
            try
            {
                list.ItemsSource = labels;
                list.SelectedIndex = taskbarRuleIndex;
            }
            finally { updatingTaskbarRules = false; }
            UpdateTaskbarRuleButtons();
        }

        private void UpdateTaskbarRuleButtons()
        {
            int count = Taskbar.Rules == null ? 0 : Taskbar.Rules.Count;
            Get<Button>("TaskbarRuleRemove").IsEnabled = taskbarRuleIndex >= 0 && taskbarRuleIndex < count;
            Get<Button>("TaskbarRuleUp").IsEnabled = taskbarRuleIndex > 0 && taskbarRuleIndex < count;
            Get<Button>("TaskbarRuleDown").IsEnabled = taskbarRuleIndex >= 0 && taskbarRuleIndex < count - 1;
        }

        private static string DescribeRule(TaskbarRule rule)
        {
            string field = rule.Match == TaskbarMatch.Process ? "Process" : rule.Match == TaskbarMatch.Class ? "Class" : "Title";
            if (rule.Ignore) return "Skip  ·  " + field + " = " + rule.Value;
            return TaskbarStyle.Name(rule.Mode) + "  ·  " + rule.Tint + "  ·  " + Percent(rule.Alpha) +
                "  ·  " + field + " = " + rule.Value;
        }

        private void AddTaskbarRule()
        {
            if (Taskbar.Rules == null) Taskbar.Rules = new List<TaskbarRule>();
            if (Taskbar.Rules.Count >= 32)
            {
                Status("App rules are limited to 32 entries.");
                return;
            }
            string value = (Get<TextBox>("TaskbarRuleText").Text ?? "").Trim();
            if (value.Length == 0 || value.Length > 128 || value.Any(Char.IsControl))
            {
                Status("Enter a process, class or exact title (1–128 characters).");
                return;
            }
            string tint = (Get<TextBox>("TaskbarRuleTint").Text ?? "").Trim();
            if (tint.Length > 0 && tint[0] != '#') tint = "#" + tint;
            if (!TaskbarStyle.ValidTint(tint))
            {
                Status("Enter a rule tint like #101114.");
                return;
            }
            int alpha;
            if (!Int32.TryParse((Get<TextBox>("TaskbarRuleAlpha").Text ?? "").Trim(), out alpha) || alpha < 0 || alpha > 255)
            {
                Status("Enter a rule opacity from 0 to 255.");
                return;
            }
            int matchIndex = Math.Max(0, Math.Min(2, Get<ComboBox>("TaskbarRuleMatch").SelectedIndex));
            int modeIndex = Math.Max(0, Math.Min(4, Get<ComboBox>("TaskbarRuleMode").SelectedIndex));
            Taskbar.Rules.Add(new TaskbarRule
            {
                Match = (TaskbarMatch)matchIndex,
                Value = value,
                Mode = (TaskbarMode)modeIndex,
                Tint = tint.ToUpperInvariant(),
                Alpha = alpha,
                Ignore = Get<CheckBox>("TaskbarRuleIgnore").IsChecked == true
            });
            taskbarRuleIndex = Taskbar.Rules.Count - 1;
            Get<TextBox>("TaskbarRuleText").Text = "";
            ApplyTaskbar(true);
            Status("App rule added.");
        }

        private void RemoveTaskbarRule()
        {
            if (Taskbar.Rules == null || taskbarRuleIndex < 0 || taskbarRuleIndex >= Taskbar.Rules.Count) return;
            Taskbar.Rules.RemoveAt(taskbarRuleIndex);
            if (taskbarRuleIndex >= Taskbar.Rules.Count) taskbarRuleIndex = Taskbar.Rules.Count - 1;
            ApplyTaskbar(true);
        }

        private void MoveTaskbarRule(int delta)
        {
            if (Taskbar.Rules == null) return;
            int target = taskbarRuleIndex + delta;
            if (taskbarRuleIndex < 0 || taskbarRuleIndex >= Taskbar.Rules.Count || target < 0 || target >= Taskbar.Rules.Count) return;
            var rule = Taskbar.Rules[taskbarRuleIndex];
            Taskbar.Rules[taskbarRuleIndex] = Taskbar.Rules[target];
            Taskbar.Rules[target] = rule;
            taskbarRuleIndex = target;
            ApplyTaskbar(true);
        }

        private void TaskbarToggled(object sender, RoutedEventArgs e)
        {
            if (updatingTaskbar || !taskbarReady) return;
            SetTaskbarEnabled(((ToggleButton)sender).IsChecked == true);
        }

        private void ModeChecked(object sender, RoutedEventArgs e)
        {
            if (updatingTaskbar || !taskbarReady) return;
            var card = sender as RadioButton;
            if (card == null || card.IsChecked != true) return;
            Taskbar.Appearance(taskbarEditing).Mode = (TaskbarMode)Enum.Parse(typeof(TaskbarMode), card.CommandParameter.ToString());
            ApplyTaskbar(true);
        }

        private void AlphaChecked(object sender, RoutedEventArgs e)
        {
            if (updatingTaskbar || !taskbarReady) return;
            var chip = sender as RadioButton;
            if (chip == null || chip.IsChecked != true) return;
            Taskbar.Appearance(taskbarEditing).Alpha = Int32.Parse(chip.CommandParameter.ToString());
            ApplyTaskbar(true);
        }

        private void TaskbarOptionChanged(object sender, RoutedEventArgs e)
        {
            if (updatingTaskbar || !taskbarReady) return;
            var check = sender as CheckBox;
            bool on = check.IsChecked == true;
            if (check.Name == "TopLine") Taskbar.Line = on;
            else if (check.Name == "MatchAccent")
            {
                Taskbar.MatchAccent = on;
                if (on) Taskbar.SetAccent(AccentHex());
            }
            ApplyTaskbar(true);
        }

        private void RuleChanged(object sender, RoutedEventArgs e)
        {
            if (updatingTaskbar || !taskbarReady) return;
            var check = sender as CheckBox;
            if (check == null) return;
            SetRule(check.CommandParameter.ToString(), check.IsChecked == true);
            ApplyTaskbar(true);
        }

        private void UpdateTaskbarState()
        {
            if (!taskbarReady) return;
            var style = Taskbar;
            TaskbarLook look = TaskbarHost.Look(style, Previewing, PreviewState);
            bool live = style.Enabled || Previewing;
            string reason = look.Reason;

            Get<TextBlock>("TaskbarBadge").Text = Previewing
                ? "Preview  ·  " + TaskbarStyle.Name(look.Mode)
                : style.Enabled ? TaskbarStyle.Name(look.Mode) : "Off";
            var effective = Get<TextBlock>("TaskbarEffective");
            effective.Text = live ? TaskbarStyle.Name(look.Mode) : "Windows default";
            effective.ToolTip = String.IsNullOrEmpty(reason) ? null : "Because " + reason;
            Get<TextBlock>("TaskbarReason").Text = live && !String.IsNullOrEmpty(reason) ? "Because " + reason : "";
            Get<TextBlock>("TaskbarStatus").Text = TaskbarHost.Status;
            Get<TextBlock>("TaskbarSwitchHint").Text = style.Enabled
                ? "On  ·  " + TaskbarStyle.Name(look.Mode) : "Off  ·  Windows default";

            var preview = Get<Button>("PreviewTaskbar");
            preview.Content = Previewing ? "Stop preview" : "Preview for 10 seconds";
            preview.IsEnabled = !style.Enabled;
            Get<TextBlock>("PreviewHint").Visibility = style.Enabled ? Visibility.Collapsed : Visibility.Visible;

            // While styling is off the preview still shows the look being configured,
            // so the panel matches the selected state instead of jumping to Original.
            TaskbarMode shownMode = live ? look.Mode : style.Appearance(taskbarEditing).Mode;
            string shownTint = live ? look.Tint : style.Appearance(taskbarEditing).Tint;
            int shownAlpha = live ? look.Alpha : style.Appearance(taskbarEditing).Alpha;
            Get<Border>("TaskbarPreviewTint").Background = PreviewBrush(shownMode, TintColor(shownTint, shownAlpha));
            Get<Border>("TaskbarPreviewLine").Visibility = style.Line || shownMode == TaskbarMode.Original
                ? Visibility.Visible : Visibility.Collapsed;
            Get<TextBlock>("TaskbarPreviewMeta").Text = TaskbarStyle.Name(shownMode) + "  ·  " + shownTint + "  ·  " +
                Percent(shownAlpha) + (style.Line ? "  ·  hairline" : "");
            var now = DateTime.Now;
            Get<TextBlock>("PreviewClock").Text = now.ToString("H:mm");
            Get<TextBlock>("PreviewDate").Text = now.ToString("d MMM");
        }

        private static string TintName(string tint)
        {
            for (int i = 0; i < taskbarTints.Length; ++i)
                if (String.Equals(tint, taskbarTints[i], StringComparison.OrdinalIgnoreCase)) return taskbarTintNames[i];
            return tint;
        }

        private static Color TintColor(string tint, int alpha)
        {
            int red = Convert.ToInt32(tint.Substring(1, 2), 16);
            int green = Convert.ToInt32(tint.Substring(3, 2), 16);
            int blue = Convert.ToInt32(tint.Substring(5, 2), 16);
            return Color.FromArgb((byte)alpha, (byte)red, (byte)green, (byte)blue);
        }

        private static Brush Solid(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        private static Brush ModeBrush(TaskbarMode mode, string tint, int alpha)
        {
            Color color = TintColor(tint, 255);
            switch (mode)
            {
                case TaskbarMode.Opaque:
                    return Solid(color);
                case TaskbarMode.Acrylic:
                    return Solid(Color.FromArgb((byte)alpha, Frost(color.R), Frost(color.G), Frost(color.B)));
                case TaskbarMode.Blur:
                    return Solid(Color.FromArgb(26, 214, 220, 226));
                case TaskbarMode.Clear:
                    return Solid(Color.FromArgb((byte)alpha, color.R, color.G, color.B));
                default:
                    return Solid(Color.FromRgb(26, 27, 30));
            }
        }

        private static Brush PreviewBrush(TaskbarMode mode, Color tint)
        {
            switch (mode)
            {
                case TaskbarMode.Original:
                    return Solid(Color.FromRgb(24, 26, 29));
                case TaskbarMode.Opaque:
                    return Solid(Color.FromArgb(255, tint.R, tint.G, tint.B));
                case TaskbarMode.Acrylic:
                    return Gradient(Color.FromArgb((byte)Math.Min(255, tint.A + 26), Frost(tint.R), Frost(tint.G), Frost(tint.B)),
                        Color.FromArgb(tint.A, Frost(tint.R), Frost(tint.G), Frost(tint.B)), 20);
                case TaskbarMode.Blur:
                    return Solid(Color.FromArgb(18, 220, 225, 230));
                default:
                    return Solid(tint);
            }
        }

        private static byte Frost(byte value)
        {
            int lifted = value + (255 - value) * 22 / 100;
            return (byte)(lifted > 255 ? 255 : lifted);
        }

        private static Brush Gradient(Color from, Color to, double angle)
        {
            var brush = new LinearGradientBrush(from, to, angle);
            brush.Freeze();
            return brush;
        }

        private void CommitTintHex()
        {
            if (updatingTaskbar || !taskbarReady) return;
            var field = Get<TextBox>("TintHex");
            var current = Taskbar.Appearance(taskbarEditing);
            string text = (field.Text ?? "").Trim();
            if (text.Length > 0 && text[0] != '#') text = "#" + text;
            if (!TaskbarStyle.ValidTint(text))
            {
                field.Text = current.Tint;
                return;
            }
            text = text.ToUpperInvariant();
            if (String.Equals(text, current.Tint, StringComparison.OrdinalIgnoreCase)) return;
            current.Tint = text;
            Taskbar.MatchAccent = false;
            ApplyTaskbar(true);
        }

        private void SetTaskbarTint(string tint)
        {
            Taskbar.Appearance(taskbarEditing).Tint = tint;
            Taskbar.MatchAccent = false;
            ApplyTaskbar(true);
        }

        private static TaskbarState StateForRule(string key)
        {
            switch (key)
            {
                case "maximized": return TaskbarState.Maximized;
                case "start": return TaskbarState.Start;
                case "search": return TaskbarState.Search;
                case "taskview": return TaskbarState.TaskView;
                case "visible": return TaskbarState.Visible;
                case "desktop": return TaskbarState.Desktop;
                default: return TaskbarState.Battery;
            }
        }

        private bool RuleOn(string key)
        {
            return Taskbar.Appearance(StateForRule(key)).Enabled;
        }

        private TaskbarMode RuleMode(string key)
        {
            return Taskbar.Appearance(StateForRule(key)).Mode;
        }

        private void SetRule(string key, bool on)
        {
            Taskbar.Appearance(StateForRule(key)).Enabled = on;
        }

        private void CycleRule(string key)
        {
            TaskbarAppearance appearance = Taskbar.Appearance(StateForRule(key));
            TaskbarMode next;
            switch (appearance.Mode)
            {
                case TaskbarMode.Clear: next = TaskbarMode.Acrylic; break;
                case TaskbarMode.Acrylic: next = TaskbarMode.Opaque; break;
                case TaskbarMode.Opaque: next = TaskbarMode.Blur; break;
                case TaskbarMode.Blur: next = TaskbarMode.Original; break;
                default: next = TaskbarMode.Clear; break;
            }
            appearance.Mode = next;
        }

        private void ApplyTaskbar(bool save)
        {
            Taskbar.Check();
            TaskbarHost.Sync(Taskbar, Previewing, PreviewState);
            UpdateTaskbar();
            if (save) Changed();
        }

        private void SetTaskbarEnabled(bool on)
        {
            Taskbar.Enabled = on;
            previewUntil = DateTime.MinValue;
            ApplyTaskbar(true);
        }

        private void StartPreview()
        {
            if (Taskbar.Enabled) return;
            if (Previewing)
            {
                previewUntil = DateTime.MinValue;
                TaskbarHost.Sync(Taskbar, false, null);
            }
            else
            {
                previewUntil = DateTime.UtcNow.AddSeconds(10);
                TaskbarHost.Sync(Taskbar, true, taskbarEditing);
            }
            UpdateTaskbarState();
        }

        private void TaskbarTick()
        {
            if (previewUntil != DateTime.MinValue && DateTime.UtcNow >= previewUntil)
                previewUntil = DateTime.MinValue;
            TaskbarHost.Sync(Taskbar, Previewing, PreviewState);
            UpdateTaskbarState();
        }

        private void ShowTaskbar(bool on)
        {
            Show("WorkspacesPage", false);
            Get<RadioButton>("TaskbarTab").IsChecked = on;
            Show("DeskPage", !on);
            Show("TaskbarPage", on);
            Show("BarDockPage", false);
            if (!on) return;
            Show("WallpaperPage", false);
            CloseWallpaperPreview();
            UpdateTaskbar();
            var scroll = Get<ScrollViewer>("TaskbarScroll");
            scroll.ScrollToTop();
            Window.Dispatcher.BeginInvoke(new Action(delegate { scroll.ScrollToTop(); }), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        private string AccentHex()
        {
            var brush = Application.Current.Resources["Accent"] as SolidColorBrush;
            Color color = brush == null ? Colors.White : brush.Color;
            return String.Format("#{0:X2}{1:X2}{2:X2}", color.R, color.G, color.B);
        }
    }
}
