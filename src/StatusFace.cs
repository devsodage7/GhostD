using System;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace GhostD
{
    internal sealed class StatusFace : Border
    {
        private readonly BarOptions options;
        private readonly Style style;
        private readonly Brush ink;
        private readonly Action<string, Button> open;
        private readonly Button front, song, power, clock, network, focus;
        private readonly double textSize;
        private readonly bool wide;
        private static DateTime checkNetwork;
        private static bool? connected;

        internal StatusFace(BarOptions options, double width, Brush surface, Brush ink, Style style, Action<string, Button> open)
        {
            this.options = options;
            this.style = style;
            this.open = open;
            this.ink = ink;
            textSize = 12.5 + options.BarSize * 1.5;
            wide = width >= 970;
            Height = options.Height;
            Background = surface;
            Padding = new Thickness(8, 1, 8, 1);
            var row = new Grid();
            Child = row;
            var left = Cluster(row, HorizontalAlignment.Left);
            var center = Cluster(row, HorizontalAlignment.Center);
            var right = Cluster(row, HorizontalAlignment.Right);
            Add(left, "Studio", new Image { Width = Height - 9, Height = Height - 9, Source = Application.Current.MainWindow.Icon }, "Open ghost|D menu");
            front = Add(left, "Front", Label("Desktop", wide ? 155 : 90), "Active app");
            front.FontWeight = FontWeights.SemiBold;
            if (width >= 720) Add(left, "Go", "Go", "Folders and apps");
            Add(left, "Window", "Window", "Window controls");
            if (wide) Add(left, "Switcher", "Switch", "Switch windows");
            focus = Add(center, "Focus", Label("", 95), "Focus timer");
            song = Add(center, "Music", Label("", Math.Max(75, Math.Min(310, width - 925))), "Now playing");
            network = Add(right, "Network", Symbol("\uE701"), "Network settings");
            if (width >= 720) Add(right, "Sound", Symbol("\uE767"), "Sound and volume");
            power = Add(right, "Power", Label("", 86), "Power and battery");
            Add(right, "Controls", Symbol("\uE713"), "Control centre");
            clock = Add(right, "Clock", Label("", 255), "Date, time and focus");
        }

        private static StackPanel Cluster(Grid parent, HorizontalAlignment alignment)
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = alignment };
            parent.Children.Add(panel);
            return panel;
        }

        private TextBlock Label(string value, double width)
        {
            return new TextBlock { Text = value, MaxWidth = width, TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = ink, VerticalAlignment = VerticalAlignment.Center };
        }

        private TextBlock Symbol(string value)
        {
            var label = Label(value, 26);
            label.FontFamily = DockArt.Symbols;
            label.FontSize = textSize + 1;
            return label;
        }

        private Button Add(Panel panel, string key, object content, string description)
        {
            var button = new Button { Content = content, Style = style, Padding = new Thickness(wide ? 8 : 5, 0, wide ? 8 : 5, 0),
                Foreground = ink, FontSize = textSize, ToolTip = description };
            AutomationProperties.SetName(button, description);
            AutomationProperties.SetAutomationId(button, "Bar" + key);
            if (open != null) button.Click += delegate { open(key, button); };
            panel.Children.Add(button);
            return button;
        }

        internal void Tick(Readout data, string app)
        {
            var now = DateTime.Now;
            string time = (wide ? "ddd d MMM    " : "") + (options.TwelveHour ? "h:mm" : "HH:mm") +
                (options.Seconds ? ":ss" : "") + (options.TwelveHour ? " tt" : "");
            ((TextBlock)clock.Content).Text = now.ToString(time);
            ((TextBlock)front.Content).Text = app;
            front.ToolTip = app;
            bool showTimer = wide && data.FocusAction == "Pause";
            focus.Visibility = showTimer ? Visibility.Visible : Visibility.Collapsed;
            song.Visibility = wide && options.Track && data.Track.HasSession && !showTimer ? Visibility.Visible : Visibility.Collapsed;
            if (showTimer) ((TextBlock)focus.Content).Text = "Focus  " + data.Remaining;
            if (song.Visibility == Visibility.Visible) ((TextBlock)song.Content).Text = data.SongLine;
            var status = Forms.SystemInformation.PowerStatus;
            float percent = status.BatteryLifePercent;
            bool battery = (status.BatteryChargeStatus & Forms.BatteryChargeStatus.NoSystemBattery) == 0 && percent >= 0 && percent <= 1;
            power.Visibility = battery ? Visibility.Visible : Visibility.Collapsed;
            if (battery) ((TextBlock)power.Content).Text = (status.PowerLineStatus == Forms.PowerLineStatus.Online ? "AC " : "") +
                Math.Round(percent * 100) + "%";
            if (DateTime.UtcNow >= checkNetwork)
            {
                checkNetwork = DateTime.UtcNow.AddSeconds(10);
                try { connected = NetworkInterface.GetIsNetworkAvailable(); }
                catch (NetworkInformationException) { connected = null; }
            }
            ((TextBlock)network.Content).Text = connected == true ? "\uE701" : "\uE774";
            network.ToolTip = !connected.HasValue ? "Network settings" :
                connected.Value ? "Network connected · Open settings" : "No network · Open settings";
        }
    }
}
