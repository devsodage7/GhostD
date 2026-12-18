using System;
using System.Collections.Generic;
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
        private static readonly string[] taskbarRuleKeys = { "maximized", "start", "desktop", "battery" };
        private static readonly string[] taskbarRuleLabels = { "Maximised window", "Start menu open", "Desktop focused", "Battery saver" };
        private static readonly int[] taskbarAlphas = { 0, 70, 140, 200, 255 };

        private readonly Dictionary<TaskbarMode, RadioButton> taskbarModes = new Dictionary<TaskbarMode, RadioButton>();
        private readonly Dictionary<string, CheckBox> taskbarRules = new Dictionary<string, CheckBox>();
        private readonly Dictionary<string, Button> taskbarRuleButtons = new Dictionary<string, Button>();
        private readonly List<Border> taskbarTintDots = new List<Border>();
        private readonly List<RadioButton> taskbarAlphaChips = new List<RadioButton>();
        private DateTime previewUntil = DateTime.MinValue;
        private bool taskbarReady;
        private bool updatingTaskbar;

        internal TaskbarStyle Taskbar { get { return profile.Taskbar; } }
        internal bool Previewing { get { return previewUntil != DateTime.MinValue && DateTime.UtcNow < previewUntil; } }

        private void BuildTaskbar()
        {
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
            updatingTaskbar = true;
            try
            {
                Get<ToggleButton>("TaskbarOn").IsChecked = style.Enabled;
                Get<CheckBox>("TopLine").IsChecked = style.Line;
                Get<CheckBox>("MatchAccent").IsChecked = style.MatchAccent;

                foreach (var pair in taskbarModes)
                {
                    pair.Value.IsChecked = style.Mode == pair.Key;
                    pair.Value.Background = ModeBrush(pair.Key, style.Tint, style.Alpha);
                }
                for (int i = 0; i < taskbarTintDots.Count; ++i)
                    taskbarTintDots[i].BorderBrush = String.Equals(style.Tint, taskbarTints[i], StringComparison.OrdinalIgnoreCase)
                        ? Brushes.White : Brushes.Transparent;
                foreach (var chip in taskbarAlphaChips)
                    chip.IsChecked = Int32.Parse(chip.CommandParameter.ToString()) == style.Alpha;
                var hex = Get<TextBox>("TintHex");
                if (!hex.IsKeyboardFocused) hex.Text = style.Tint;
                Get<TextBlock>("TintLabel").Text = TintName(style.Tint) + "  ·  " + Percent(style.Alpha);

                foreach (string key in taskbarRuleKeys)
                {
                    taskbarRules[key].IsChecked = RuleOn(key);
                    taskbarRuleButtons[key].Content = TaskbarStyle.Name(RuleMode(key));
                }
            }
            finally
            {
                updatingTaskbar = false;
            }
            UpdateTaskbarState();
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
            Taskbar.Mode = (TaskbarMode)Enum.Parse(typeof(TaskbarMode), card.CommandParameter.ToString());
            ApplyTaskbar(true);
        }

        private void AlphaChecked(object sender, RoutedEventArgs e)
        {
            if (updatingTaskbar || !taskbarReady) return;
            var chip = sender as RadioButton;
            if (chip == null || chip.IsChecked != true) return;
            Taskbar.Alpha = Int32.Parse(chip.CommandParameter.ToString());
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
                if (on) Taskbar.Tint = AccentHex();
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
            TaskbarMode mode = TaskbarHost.Effective(style, Previewing);
            string reason = TaskbarHost.Reason(style, Previewing);
            bool live = style.Enabled || Previewing;

            Get<TextBlock>("TaskbarBadge").Text = Previewing
                ? "Preview  ·  " + TaskbarStyle.Name(mode)
                : style.Enabled ? TaskbarStyle.Name(mode) : "Off";
            var effective = Get<TextBlock>("TaskbarEffective");
            effective.Text = live ? TaskbarStyle.Name(mode) : "Windows default";
            effective.ToolTip = String.IsNullOrEmpty(reason) ? null : "Because " + reason;
            Get<TextBlock>("TaskbarStatus").Text = TaskbarHost.Status;
            Get<TextBlock>("TaskbarSwitchHint").Text = style.Enabled
                ? "On  ·  " + TaskbarStyle.Name(mode) : "Off  ·  Windows default";

            var preview = Get<Button>("PreviewTaskbar");
            preview.Content = Previewing ? "Stop preview" : "Preview for 10 seconds";
            preview.IsEnabled = !style.Enabled;
            Get<TextBlock>("PreviewHint").Visibility = style.Enabled ? Visibility.Collapsed : Visibility.Visible;

            // While styling is off the preview still shows the look being configured,
            // so the panel matches the selected card instead of jumping to Original.
            TaskbarMode shown = live ? mode : style.Mode;
            Get<Border>("TaskbarPreviewTint").Background = PreviewBrush(shown, TintColor(style.Tint, style.Alpha));
            Get<Border>("TaskbarPreviewLine").Visibility = style.Line || shown == TaskbarMode.Original
                ? Visibility.Visible : Visibility.Collapsed;
            Get<TextBlock>("TaskbarPreviewMeta").Text = TaskbarStyle.Name(shown) + "  ·  " + style.Tint + "  ·  " +
                Percent(style.Alpha) + (style.Line ? "  ·  hairline" : "");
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
            var field = Get<TextBox>("TintHex");
            string text = (field.Text ?? "").Trim();
            if (text.Length > 0 && text[0] != '#') text = "#" + text;
            bool valid = text.Length == 7 && text[0] == '#';
            for (int i = 1; valid && i < 7; ++i) valid = Uri.IsHexDigit(text[i]);
            if (!valid)
            {
                field.Text = Taskbar.Tint;
                return;
            }
            text = text.ToUpperInvariant();
            Taskbar.Tint = text;
            Taskbar.MatchAccent = false;
            ApplyTaskbar(true);
        }

        private bool RuleOn(string key)
        {
            switch (key)
            {
                case "maximized": return Taskbar.WhenMaximized;
                case "start": return Taskbar.WhenStart;
                case "desktop": return Taskbar.WhenDesktop;
                default: return Taskbar.WhenBattery;
            }
        }

        private TaskbarMode RuleMode(string key)
        {
            switch (key)
            {
                case "maximized": return Taskbar.MaximizedMode;
                case "start": return Taskbar.StartMode;
                case "desktop": return Taskbar.DesktopMode;
                default: return Taskbar.BatteryMode;
            }
        }

        private void SetRule(string key, bool on)
        {
            switch (key)
            {
                case "maximized": Taskbar.WhenMaximized = on; break;
                case "start": Taskbar.WhenStart = on; break;
                case "desktop": Taskbar.WhenDesktop = on; break;
                default: Taskbar.WhenBattery = on; break;
            }
        }

        private void CycleRule(string key)
        {
            TaskbarMode next;
            switch (RuleMode(key))
            {
                case TaskbarMode.Clear: next = TaskbarMode.Acrylic; break;
                case TaskbarMode.Acrylic: next = TaskbarMode.Opaque; break;
                case TaskbarMode.Opaque: next = TaskbarMode.Blur; break;
                case TaskbarMode.Blur: next = TaskbarMode.Original; break;
                default: next = TaskbarMode.Clear; break;
            }
            switch (key)
            {
                case "maximized": Taskbar.MaximizedMode = next; break;
                case "start": Taskbar.StartMode = next; break;
                case "desktop": Taskbar.DesktopMode = next; break;
                default: Taskbar.BatteryMode = next; break;
            }
        }

        private void ApplyTaskbar(bool save)
        {
            TaskbarHost.Sync(Taskbar, Previewing);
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
                TaskbarHost.Sync(Taskbar, false);
            }
            else
            {
                previewUntil = DateTime.UtcNow.AddSeconds(10);
                TaskbarHost.Sync(Taskbar, true);
            }
            UpdateTaskbarState();
        }

        private void TaskbarTick()
        {
            if (previewUntil != DateTime.MinValue && DateTime.UtcNow >= previewUntil)
                previewUntil = DateTime.MinValue;
            TaskbarHost.Sync(Taskbar, Previewing);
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
