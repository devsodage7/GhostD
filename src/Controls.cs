using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;

namespace GhostD
{
    internal sealed partial class Studio
    {
        private int appliedInk = -1;
        private readonly string[] colorNames = { "Apricot", "Sea glass", "Glacier", "Rose", "Linen" };
        private readonly string[] descriptions = { "", "Local date and time", "Processor and memory", "25-minute session", "Music and playback" };
        private readonly List<Border> dots = new List<Border>();
        private readonly Dictionary<string, Button> rows = new Dictionary<string, Button>();
        private readonly Dictionary<string, ToggleButton> switches = new Dictionary<string, ToggleButton>();
        private readonly Dictionary<string, TextBlock> skinDescriptions = new Dictionary<string, TextBlock>();
        private TextBlock statsDescription;

        private static string ModeName(View mode) { return mode == View.Bar ? "Top bar" : mode.ToString(); }
        private Style StyleOf(string name) { return (Style)Window.FindResource(name); }
        private Geometry Glyph(Kind kind) { return (Geometry)Application.Current.FindResource(kind + "Glyph"); }

        private void BuildControls()
        {
            SetupSkins();
            BuildRows();
            BuildSwatches();
        }

        private void BuildRows()
        {
            var panel = Get<Panel>("Rows");
            panel.Children.Clear();
            rows.Clear();
            switches.Clear();
            skinDescriptions.Clear();
            foreach (var entry in Current.Tiles.OrderBy(t => t.Id))
            {
                var tile = entry;
                Kind id = tile.Id;
                var skin = Skin(tile.SkinId);
                string label = Label(tile);
                var row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                var content = new DockPanel { Margin = new Thickness(0, 0, 45, 0) };
                var path = new Path { Data = Glyph(id), Style = StyleOf("LineIcon"), HorizontalAlignment = HorizontalAlignment.Center };
                content.Children.Add(new Border
                {
                    Background = BrushOf("#303237"), CornerRadius = new CornerRadius(11), Width = 39, Height = 39,
                    Child = path, Margin = new Thickness(0, 0, 12, 0)
                });
                var title = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                title.Children.Add(new TextBlock { Text = label, Foreground = BrushOf("#F3F1EB"), FontSize = 14, FontWeight = FontWeights.SemiBold,
                    TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = label });
                var subtitle = new TextBlock
                {
                    Text = skin == null ? descriptions[(int)id] : "",
                    Margin = new Thickness(0, 3, 0, 0), Style = StyleOf("Hint"),
                    FontWeight = FontWeights.Normal, FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis
                };
                if (id == Kind.ScreenStats) statsDescription = subtitle;
                if (skin != null) skinDescriptions.Add(tile.Key, subtitle);
                title.Children.Add(subtitle);
                content.Children.Add(title);
                var select = new Button { Content = content, Style = StyleOf("RowButton"), Padding = new Thickness(10, 5, 10, 5) };
                AutomationProperties.SetName(select, "Edit " + label);
                AutomationProperties.SetAutomationId(select, "Select" + tile.Key);
                select.Click += delegate { Select(tile.Id, tile.SkinId); };
                var toggle = new ToggleButton
                {
                    Style = StyleOf("Toggle"), VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 12, 0), ToolTip = "Show or hide " + label
                };
                AutomationProperties.SetName(toggle, "Show " + label);
                AutomationProperties.SetAutomationId(toggle, "Show" + tile.Key);
                toggle.Click += delegate { Toggle(tile.Id, toggle.IsChecked == true, tile.SkinId); };
                row.Children.Add(select);
                row.Children.Add(toggle);
                panel.Children.Add(row);
                rows.Add(tile.Key, select);
                switches.Add(tile.Key, toggle);
            }
        }

        private void BuildSwatches()
        {
            for (int i = 0; i < colorNames.Length; ++i)
            {
                int index = i;
                var circle = new Border
                {
                    BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(17), Padding = new Thickness(3),
                    Child = new Ellipse { Fill = BrushOf(Desk.Colors[i]), Width = 22, Height = 22 }
                };
                var pick = new Button
                {
                    Content = circle, Style = StyleOf("Flat"), Padding = new Thickness(1),
                    Margin = new Thickness(0, 0, 11, 0), ToolTip = colorNames[i]
                };
                AutomationProperties.SetName(pick, colorNames[i]);
                pick.Click += delegate { Current.Ink = index; Commit(); };
                dots.Add(circle);
                Get<StackPanel>("Swatches").Children.Add(pick);
            }
        }

        private static SolidColorBrush BrushOf(string hex)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        }

        private void UpdateRow(Tile tile)
        {
            rows[tile.Key].Background = IsSelected(tile) ? BrushOf("#292B2F") : Brushes.Transparent;
            switches[tile.Key].IsChecked = tile.Visible;
            if (tile.Id == Kind.ScreenStats)
                statsDescription.Text = Current.Mode == View.Music ? "Music bar" : ModeName(Current.Mode) + "  ·  Screen FPS";
            if (tile.Id == Kind.Skin)
            {
                var skin = Skin(tile.SkinId);
                skinDescriptions[tile.Key].Text = skin.Error != null ? "Check file · Reload" :
                    skin.View != null && skin.View.Limited ? "Rainmeter · Partial" : "Rainmeter skin";
            }
        }

        private void Show(string name, bool visible)
        {
            Get<FrameworkElement>(name).Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Inspector()
        {
            var tile = SelectedTile;
            bool stats = Selected == Kind.ScreenStats;
            Get<Path>("ChosenIcon").Data = Glyph(Selected);
            Get<TextBlock>("Chosen").Text = Label(tile);
            Get<TextBlock>("Chosen").ToolTip = Label(tile);
            Show("SkinActions", Selected == Kind.Skin);
            if (Selected == Kind.Skin)
            {
                var skin = Skin(tile.SkinId);
                var note = Get<TextBlock>("SkinHint");
                note.Text = skin.Error ?? (skin.View == null ? "Switch on to load this skin." : skin.View.Note);
                note.ToolTip = note.Text + "\n" + skin.Source + "\n" + skin.Entry;
            }
            Get<TextBlock>("SizeText").Text = tile.Scale + "%";
            Get<CheckBox>("Pinned").IsChecked = tile.Pinned;
            Get<CheckBox>("Locked").IsChecked = tile.Locked;
            Get<CheckBox>("Twelve").IsChecked = Current.TwelveHour;
            Get<CheckBox>("PassThrough").IsChecked = Current.ClickThrough;
            Get<RadioButton>(Current.Mode.ToString()).IsChecked = true;
            Show("Modes", stats);
            Show("PassThrough", stats && Current.Mode != View.Card);
            Show("Twelve", Selected == Kind.Tide);
            Show("TimerActions", Selected == Kind.Focus);
            Show("SongActions", Selected == Kind.Music);
            Show("Explanation", Selected == Kind.Pulse || Selected == Kind.Tide);
            Get<TextBlock>("Explanation").Text = Selected == Kind.Pulse
                ? "The upper line shows processor load. The lower line shows physical memory in use."
                : "The dot travels from midnight to midnight in your local time.";
            var hint = Get<TextBlock>("StatsHint");
            hint.Visibility = stats ? Visibility.Visible : Visibility.Collapsed;
            if (stats)
            {
                switch (Current.Mode)
                {
                    case View.Bar:
                        hint.Text = "Hover fades the bar; hold one second for peaks and memory, then move away to collapse.";
                        break;
                    case View.Compact:
                        hint.Text = "FPS, CPU and GPU load and temperatures. Hold for one second to see peaks and memory.";
                        break;
                    case View.Music:
                        hint.Text = "Shows the Windows media session. Hold the pointer for one second to reveal the track details and controls.";
                        break;
                    default:
                        hint.Text = "Screen FPS, CPU, GPU and memory on a rounded card.";
                        break;
                }
            }
        }

        private void ShowLayouts(bool layouts)
        {
            Show("WorkspacesPage", false);
            Get<RadioButton>(layouts ? "LayoutsTab" : "WidgetsTab").IsChecked = true;
            Get<RadioButton>("TaskbarTab").IsChecked = false;
            Show("DeskPage", true);
            Show("TaskbarPage", false);
            Show("WallpaperPage", false);
            Show("BarDockPage", false);
            CloseWallpaperPreview();
            Show("WidgetPanel", !layouts);
            Show("LayoutPanel", layouts);
        }

        private void NameLayout()
        {
            ShowLayouts(true);
            Show("NamePanel", true);
            var name = Get<TextBox>("LayoutName");
            name.Text = "Desk " + (profile.Saved.Count + 1);
            name.Focus();
            name.SelectAll();
        }

        private void LayoutList()
        {
            var panel = Get<StackPanel>("LayoutRows");
            panel.Children.Clear();
            for (int i = 0; i < Desk.Presets.Length; i++) AddLayoutRow(panel, Desk.Preset(i), false);
            if (profile.Saved.Count == 0) return;
            panel.Children.Add(new TextBlock { Style = StyleOf("Small"), Text = "SAVED", Margin = new Thickness(4, 14, 0, 7) });
            foreach (var item in profile.Saved) AddLayoutRow(panel, item, true);
        }

        private void AddLayoutRow(Panel panel, Desk desk, bool saved)
        {
            var line = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            if (saved)
            {
                var remove = new Button { Style = StyleOf("Flat"), Content = "×", ToolTip = "Remove " + desk.Name };
                AutomationProperties.SetName(remove, "Remove " + desk.Name);
                remove.Click += delegate
                {
                    if (MessageBox.Show(Window, "Remove the saved layout “" + desk.Name + "”?", "ghost|D",
                        MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    profile.Saved.Remove(desk);
                    LayoutList();
                    Changed();
                };
                DockPanel.SetDock(remove, Dock.Right);
                line.Children.Add(remove);
            }
            var content = new DockPanel();
            var miniature = new Canvas { Width = 48, Height = 31, Background = BrushOf("#141519"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            var brush = BrushOf(Desk.Colors[desk.Ink]);
            foreach (var tile in desk.Tiles.Where(t => t.Visible))
            {
                bool strip = tile.Id == Kind.ScreenStats && desk.Mode != View.Card;
                var glyph = new Border { Width = strip ? 18 : 11, Height = strip ? 3 : 6, CornerRadius = new CornerRadius(1.5), Background = brush };
                Canvas.SetLeft(glyph, 2 + tile.X * (44 - glyph.Width));
                Canvas.SetTop(glyph, 2 + tile.Y * (27 - glyph.Height));
                miniature.Children.Add(glyph);
            }
            content.Children.Add(miniature);
            var title = new StackPanel();
            title.Children.Add(new TextBlock { Text = desk.Name, FontSize = 14, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis });
            string details = String.Join(", ", desk.Tiles.Where(t => t.Visible).Select(Label));
            title.Children.Add(new TextBlock { Style = StyleOf("Hint"), Text = desk.Count == 0 ? "Clear desktop" : details,
                TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 11.5, FontWeight = FontWeights.Normal, Margin = new Thickness(0, 3, 0, 0) });
            content.Children.Add(title);
            var apply = new Button { Content = content, Style = StyleOf("RowButton"), Background = BrushOf("#24262A"), ToolTip = "Apply " + desk.Name };
            AutomationProperties.SetName(apply, "Apply " + desk.Name);
            apply.Click += delegate { Apply(desk); };
            line.Children.Add(apply);
            panel.Children.Add(line);
        }

        private void Apply(Desk desk)
        {
            lastLayout = Current.Copy();
            Switch(desk);
            Show("Undo", true);
        }

        private void Switch(Desk desk)
        {
            profile.Current = desk.Copy();
            SyncSkinTiles();
            BuildRows();
            Hidden = false;
            SelectFirst();
            Commit();
        }

        private void UndoLayout()
        {
            if (lastLayout == null) return;
            Switch(lastLayout);
            lastLayout = null;
            Show("Undo", false);
        }

        private void SaveLayout()
        {
            var name = Get<TextBox>("LayoutName").Text.Trim();
            if (name.Length == 0) { Status("Enter a layout name."); return; }
            if (profile.Saved.Count >= 64) { Status("Remove a saved layout to make room."); return; }
            if (Desk.Presets.Concat(profile.Saved.Select(x => x.Name)).Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                Status("That name is already in use. Choose a different name.");
                return;
            }
            Current.Name = name;
            profile.Saved.Insert(0, Current.Copy());
            Show("NamePanel", false);
            LayoutList();
            Changed();
        }

        private void Export()
        {
            var dialog = new SaveFileDialog { Filter = "ghost|D layout|*.gdesk", DefaultExt = ".gdesk", FileName = "Desktop.gdesk" };
            if (dialog.ShowDialog(Window) != true) return;
            try { Files.Write(dialog.FileName, Current); Status("Layout exported."); }
            catch (Exception e) { Status(e.GetBaseException().Message); }
        }

        private void Import()
        {
            var dialog = new OpenFileDialog { Filter = "ghost|D layout|*.gdesk", CheckFileExists = true };
            if (dialog.ShowDialog(Window) != true) return;
            try { Apply(Files.Import(dialog.FileName)); }
            catch (Exception) { Status("Could not open this layout. Choose a valid .gdesk file."); }
        }
    }
}
