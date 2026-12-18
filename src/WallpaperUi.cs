using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace GhostD
{
    internal sealed partial class Studio
    {
        private WallpaperDeck wallpaper;
        private WallpaperView wallpaperPreview;
        private WallpaperSaver wallpaperSaver;
        private string wallpaperSettings = WallpaperOptions.PathName;
        private readonly DispatcherTimer wallpaperWrite = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        private DateTime rotateAt;
        private bool updatingWallpaper, wallpaperDirty, saverUsedThisIdle;
        private static readonly int[] RotateTimes = { 0, 1, 5, 15, 30, 60 };
        private static readonly int[] SaverTimes = { 0, 1, 5, 10, 20, 30 };
        private WallpaperOptions Wall { get { return wallpaper.Options; } }
        private WallpaperItem ChosenWallpaper { get { return Get<ListBox>("WallpaperList").SelectedItem as WallpaperItem; } }

        private void BuildWallpaper()
        {
            WallpaperOptions options;
            try { options = WallpaperOptions.Load(wallpaperSettings); }
            catch (Exception)
            {
                options = new WallpaperOptions();
                wallpaperSettings = Path.Combine(Files.Folder, "wallpapers-recovered-" + Guid.NewGuid().ToString("N") + ".xml");
                WallpaperNote("Could not read wallpapers.xml. New wallpaper settings will save to a recovery file.");
            }
            wallpaper = new WallpaperDeck(options, Data, Window.Dispatcher);
            rotateAt = DateTime.UtcNow.AddMinutes(Wall.RotateMinutes);
            wallpaperWrite.Tick += delegate { wallpaperWrite.Stop(); SaveWallpaper(); };
            updatingWallpaper = true;
            try
            {
                SetChoices("WallpaperLayout", new[] { "Per display", "Duplicate on all", "Span across displays" }, (int)Wall.Layout);
                SetChoices("WallpaperFit", new[] { "Fill · crop edges", "Fit · keep whole frame", "Stretch to display" }, (int)Wall.Fit);
                SetChoices("WallpaperRotate", RotateTimes.Select(m => m == 0 ? "Rotation off" : "Every " + Minutes(m)), Array.IndexOf(RotateTimes, Wall.RotateMinutes));
                SetChoices("WallpaperSaverTime", SaverTimes.Select(m => m == 0 ? "Idle screen saver off" : "After " + Minutes(m)), Array.IndexOf(SaverTimes, Wall.SaverMinutes));
                Get<Slider>("WallpaperVolume").Value = Wall.Volume;
                Get<CheckBox>("WallpaperFullscreen").IsChecked = Wall.PauseFullscreen;
                Get<CheckBox>("WallpaperMaximized").IsChecked = Wall.PauseMaximized;
                Get<CheckBox>("WallpaperBattery").IsChecked = Wall.PauseOnBattery;
                Get<CheckBox>("WallpaperMuteApps").IsChecked = Wall.MuteWhileWorking;
                Get<TextBox>("WallpaperAppRules").Text = Wall.PauseApps ?? "";
                WallpaperDisplays();
            }
            finally { updatingWallpaper = false; }
            Get<Button>("WallpaperImport").Click += delegate { BrowseWallpaper(); };
            Get<Button>("WallpaperImportApp").Click += delegate { BrowseWallpaperApp(); };
            Get<Button>("WallpaperAddUrl").Click += delegate { AddWallpaperLink(); };
            Get<Button>("WallpaperTry").Click += delegate { PreviewWallpaper(); };
            Get<Button>("WallpaperApply").Click += delegate { ApplyChosenWallpaper(); };
            Get<Button>("WallpaperPause").Click += delegate { PauseWallpaper(!wallpaper.Paused); };
            Get<Button>("WallpaperOff").Click += delegate { TurnWallpaperOff(); };
            Get<Button>("WallpaperShot").Click += delegate { SaveWallpaperFrame(); };
            Get<Button>("WallpaperExport").Click += delegate { ExportWallpaper(); };
            Get<Button>("WallpaperRemove").Click += delegate { RemoveWallpaper(); };
            Get<Button>("WallpaperRename").Click += delegate { RenameWallpaper(); };
            Get<Button>("WallpaperFavourite").Click += delegate
            {
                var entry = ChosenWallpaper;
                if (entry == null || entry.Kind == WallpaperKind.Scene) return;
                entry.Favourite = !entry.Favourite;
                WallpaperChanged();
                RefreshWallpaperList(entry);
            };
            Get<Button>("WallpaperSaver").Click += delegate { StartWallpaperSaver(); };
            Get<ListBox>("WallpaperList").SelectionChanged += delegate { if (!updatingWallpaper) WallpaperSelected(); };
            Get<CheckBox>("WallpaperFavourites").Checked += delegate { RefreshWallpaperList(ChosenWallpaper); };
            Get<CheckBox>("WallpaperFavourites").Unchecked += delegate { RefreshWallpaperList(ChosenWallpaper); };
            Get<CheckBox>("WallpaperReadings").Checked += WallpaperSourceOption;
            Get<CheckBox>("WallpaperReadings").Unchecked += WallpaperSourceOption;
            Get<CheckBox>("WallpaperPointer").Checked += WallpaperSourceOption;
            Get<CheckBox>("WallpaperPointer").Unchecked += WallpaperSourceOption;
            foreach (string name in new[] { "WallpaperLayout", "WallpaperFit", "WallpaperRotate", "WallpaperSaverTime" })
                Get<ComboBox>(name).SelectionChanged += delegate { if (!updatingWallpaper) PullWallpaperOptions(); };
            foreach (string name in new[] { "WallpaperFullscreen", "WallpaperMaximized", "WallpaperBattery", "WallpaperMuteApps" })
            {
                var box = Get<CheckBox>(name);
                box.Checked += delegate { if (!updatingWallpaper) PullWallpaperOptions(); };
                box.Unchecked += delegate { if (!updatingWallpaper) PullWallpaperOptions(); };
            }
            Get<Slider>("WallpaperVolume").ValueChanged += delegate { if (!updatingWallpaper) PullWallpaperOptions(); };
            var apps = Get<TextBox>("WallpaperAppRules");
            apps.LostKeyboardFocus += delegate { PullWallpaperOptions(); };
            apps.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key != Key.Enter) return;
                PullWallpaperOptions();
                e.Handled = true;
            };
            Get<TextBox>("WallpaperUrl").KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key != Key.Enter) return;
                AddWallpaperLink();
                e.Handled = true;
            };
            var page = Get<Grid>("WallpaperPage");
            page.DragOver += delegate(object sender, DragEventArgs e)
            {
                e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(DataFormats.UnicodeText)
                    ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            page.Drop += delegate(object sender, DragEventArgs e)
            {
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null) ImportWallpapers(files);
                else
                {
                    Get<TextBox>("WallpaperUrl").Text = e.Data.GetData(DataFormats.UnicodeText) as string ?? "";
                    AddWallpaperLink();
                }
                e.Handled = true;
            };
            RefreshWallpaperList(Wall.Find(Wall.SharedItem));
            WallpaperState();
        }

        private void SetChoices(string name, IEnumerable<string> values, int selected)
        {
            var box = Get<ComboBox>(name);
            box.ItemsSource = values.ToArray();
            box.SelectedIndex = Math.Max(0, selected);
        }

        private static string Minutes(int minutes) { return minutes == 1 ? "1 minute" : minutes + " minutes"; }

        private void WallpaperDisplays()
        {
            if (wallpaper == null) return;
            var box = Get<ComboBox>("WallpaperDisplay");
            string selected = WallpaperDisplay();
            wallpaper.RefreshDisplays();
            var screens = wallpaper.Screens;
            SetChoices("WallpaperDisplay", screens.Select((screen, index) => String.Format("Display {0} · {1} × {2}{3}",
                index + 1, screen.Bounds.Width, screen.Bounds.Height, screen.Primary ? " · primary" : "")),
                Array.FindIndex(screens, screen => screen.DeviceName == selected));
            box.IsEnabled = Wall.Layout == WallpaperLayout.PerDisplay;
        }

        private string WallpaperDisplay()
        {
            if (wallpaper == null || wallpaper.Screens.Length == 0) return "";
            int index = Get<ComboBox>("WallpaperDisplay").SelectedIndex;
            return wallpaper.Screens[index < 0 || index >= wallpaper.Screens.Length ? 0 : index].DeviceName;
        }

        private void ShowWallpaper()
        {
            Show("WorkspacesPage", false);
            Get<RadioButton>("WallpaperTab").IsChecked = true;
            Show("DeskPage", false);
            Show("TaskbarPage", false);
            Show("WallpaperPage", true);
            Show("BarDockPage", false);
            if (wallpaper != null) WallpaperState();
        }

        private Forms.ToolStripMenuItem WallpaperTray()
        {
            var submenu = new Forms.ToolStripMenuItem("Wallpapers");
            var open = submenu.DropDownItems.Add("Open wallpaper library", null, delegate { Open(); ShowWallpaper(); });
            var pause = submenu.DropDownItems.Add("Pause wallpaper", null, delegate { if (wallpaper != null) PauseWallpaper(!wallpaper.Paused); });
            var next = submenu.DropDownItems.Add("Next wallpaper", null, delegate { NextWallpaper(); });
            var remove = submenu.DropDownItems.Add("Return to Windows background", null, delegate { TurnWallpaperOff(); });
            submenu.DropDownItems.Add("Start screen saver", null, delegate { StartWallpaperSaver(); });
            submenu.DropDownOpening += delegate
            {
                open.Enabled = wallpaper != null;
                pause.Enabled = remove.Enabled = wallpaper != null && Wall.Enabled;
                next.Enabled = wallpaper != null && Wall.Library.Count > 0;
                pause.Text = wallpaper != null && wallpaper.Paused ? "Resume wallpaper" : "Pause wallpaper";
            };
            return submenu;
        }

        private void PullWallpaperOptions()
        {
            if (wallpaper == null || Exiting) return;
            var layout = (WallpaperLayout)Math.Max(0, Get<ComboBox>("WallpaperLayout").SelectedIndex);
            if (layout != Wall.Layout && layout == WallpaperLayout.PerDisplay && Wall.Enabled && Wall.Displays.Count == 0)
                Wall.Displays.Add(new WallpaperAssignment { Display = WallpaperDisplay(), Item = Wall.SharedItem });
            Wall.Layout = layout;
            Wall.Fit = (WallpaperFit)Math.Max(0, Get<ComboBox>("WallpaperFit").SelectedIndex);
            Wall.Volume = (int)Get<Slider>("WallpaperVolume").Value;
            Wall.PauseFullscreen = Get<CheckBox>("WallpaperFullscreen").IsChecked == true;
            Wall.PauseMaximized = Get<CheckBox>("WallpaperMaximized").IsChecked == true;
            Wall.PauseOnBattery = Get<CheckBox>("WallpaperBattery").IsChecked == true;
            Wall.MuteWhileWorking = Get<CheckBox>("WallpaperMuteApps").IsChecked == true;
            Wall.PauseApps = WallpaperLibrary.AppList(Get<TextBox>("WallpaperAppRules").Text);
            Wall.RotateMinutes = RotateTimes[Math.Max(0, Get<ComboBox>("WallpaperRotate").SelectedIndex)];
            Wall.SaverMinutes = SaverTimes[Math.Max(0, Get<ComboBox>("WallpaperSaverTime").SelectedIndex)];
            Get<ComboBox>("WallpaperDisplay").IsEnabled = Wall.Layout == WallpaperLayout.PerDisplay;
            if (wallpaperPreview != null) wallpaperPreview.SetFit(Wall.Fit);
            WallpaperChanged();
        }

        private void WallpaperSourceOption(object sender, RoutedEventArgs e)
        {
            if (updatingWallpaper) return;
            var entry = ChosenWallpaper;
            if (entry == null || (entry.Kind != WallpaperKind.Web && entry.Kind != WallpaperKind.Shader)) return;
            entry.ShareReadings = Get<CheckBox>("WallpaperReadings").IsChecked == true;
            entry.Interactive = Get<CheckBox>("WallpaperPointer").IsChecked == true;
            WallpaperChanged();
        }

        private void WallpaperChanged()
        {
            wallpaperDirty = true;
            wallpaperWrite.Stop();
            wallpaperWrite.Start();
            rotateAt = DateTime.UtcNow.AddMinutes(Wall.RotateMinutes);
            WallpaperState();
        }

        private void SaveWallpaper()
        {
            if (!wallpaperDirty || wallpaper == null) return;
            try { Wall.Save(wallpaperSettings); wallpaperDirty = false; }
            catch (Exception error) { WallpaperNote("Could not save wallpapers: " + error.GetBaseException().Message); }
        }

        private void WallpaperNote(string text) { Status(text); }

        private void WallpaperState()
        {
            Get<TextBlock>("WallpaperState").Text = wallpaper.Status;
            Get<TextBlock>("WallpaperVolumeLabel").Text = Wall.Volume + "%";
            Get<Button>("WallpaperPause").Content = wallpaper.Paused ? "Resume" : "Pause";
            Get<Button>("WallpaperPause").IsEnabled = Get<Button>("WallpaperOff").IsEnabled = Wall.Enabled;
            Get<Button>("WallpaperShot").IsEnabled = wallpaper.Surfaces > 0;
        }

        private void RefreshWallpaperList(WallpaperItem selected)
        {
            bool favourites = Get<CheckBox>("WallpaperFavourites").IsChecked == true;
            var list = Get<ListBox>("WallpaperList");
            updatingWallpaper = true;
            try
            {
                list.ItemsSource = favourites ? Wall.Library.Where(item => item.Favourite).ToList() :
                    new[] { WallpaperLibrary.Ridge }.Concat(Wall.Library).ToList();
                list.SelectedItem = selected;
                if (list.SelectedIndex < 0 && list.Items.Count > 0) list.SelectedIndex = 0;
            }
            finally { updatingWallpaper = false; }
            WallpaperSelected();
        }

        private void WallpaperSelected()
        {
            CloseWallpaperPreview();
            var item = ChosenWallpaper;
            bool editable = item != null && item.Kind != WallpaperKind.Scene;
            bool localWeb = item != null && (item.Kind == WallpaperKind.Web || item.Kind == WallpaperKind.Shader);
            Get<TextBlock>("WallpaperTitle").Text = item == null ? "No favourites yet" : item.Name;
            Get<TextBlock>("WallpaperKindLabel").Text = item == null ? "" : item.Kind == WallpaperKind.Link ? "HTTPS" : item.Kind.ToString();
            Get<Border>("WallpaperArt").Background = item != null && item.Kind == WallpaperKind.Scene
                ? Get<Grid>("Map").Background : Brushes.Transparent;
            Get<TextBlock>("WallpaperPreviewHint").Text = item == null ? "" :
                item.Kind == WallpaperKind.Scene ? "Press Preview to watch the scene" : "Press Preview to open this wallpaper";
            bool program = item != null && item.Kind == WallpaperKind.Program;
            Get<Button>("WallpaperTry").IsEnabled = item != null && !program;
            Get<Button>("WallpaperApply").IsEnabled = item != null;
            Get<Button>("WallpaperExport").IsEnabled = editable && !program;
            Get<Button>("WallpaperRemove").IsEnabled = Get<Button>("WallpaperRename").IsEnabled =
                Get<Button>("WallpaperFavourite").IsEnabled = editable;
            if (program) Get<TextBlock>("WallpaperPreviewHint").Text = "Windowed apps run only after you approve them.";
            Get<Button>("WallpaperFavourite").Content = editable && item.Favourite ? "Unfavourite" : "Favourite";
            updatingWallpaper = true;
            try
            {
                Get<CheckBox>("WallpaperReadings").IsEnabled = Get<CheckBox>("WallpaperPointer").IsEnabled = localWeb;
                Get<CheckBox>("WallpaperReadings").IsChecked = localWeb && item.ShareReadings;
                Get<CheckBox>("WallpaperPointer").IsChecked = localWeb && item.Interactive;
            }
            finally { updatingWallpaper = false; }
        }

        private void PreviewWallpaper()
        {
            if (wallpaperPreview != null) { CloseWallpaperPreview(); return; }
            var item = ChosenWallpaper;
            if (item == null) return;
            wallpaperPreview = new WallpaperView(item, Wall.Fit, 900);
            Get<Grid>("WallpaperPreview").Children.Add(wallpaperPreview.Root);
            Get<Button>("WallpaperTry").Content = "Stop preview";
            wallpaperPreview.Playback(false, 0);
            wallpaperPreview.Open();
        }

        private void CloseWallpaperPreview()
        {
            if (wallpaperPreview == null) return;
            Get<Grid>("WallpaperPreview").Children.Clear();
            wallpaperPreview.Dispose();
            wallpaperPreview = null;
            Get<Button>("WallpaperTry").Content = "Preview";
        }

        private void BrowseWallpaper()
        {
            var dialog = new OpenFileDialog { Title = "Add wallpaper files", Filter = WallpaperLibrary.PickerFilter, Multiselect = true };
            if (dialog.ShowDialog(Window) == true) ImportWallpapers(dialog.FileNames);
        }

        private void BrowseWallpaperApp()
        {
            var dialog = new OpenFileDialog { Title = "Add a trusted application", Filter = "Windows application (*.exe)|*.exe" };
            if (dialog.ShowDialog(Window) != true) return;
            try
            {
                var item = AddWallpaper(WallpaperLibrary.FromProgram(dialog.FileName));
                Get<CheckBox>("WallpaperFavourites").IsChecked = false;
                RefreshWallpaperList(item);
            }
            catch (Exception error) { WallpaperNote(error.GetBaseException().Message); }
        }

        private async void ApplyChosenWallpaper()
        {
            var item = ChosenWallpaper;
            string display = WallpaperDisplay();
            if (item == null) return;
            if (item.Kind == WallpaperKind.Program)
            {
                if (Wall.Layout == WallpaperLayout.Duplicate && wallpaper.Screens.Length > 1)
                {
                    WallpaperNote("Use Per display or Span with an application wallpaper.");
                    return;
                }
                var result = MessageBox.Show(Window, "Run this trusted windowed app as wallpaper?\n\n" + item.Source +
                    "\n\nPausing or turning the wallpaper off stops this instance. It will not start automatically after GhostD quits.",
                    "Run application wallpaper", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
                if (result != MessageBoxResult.Yes) return;
                try
                {
                    var print = await Task.Run(() => WallpaperProgram.Fingerprint(item.Source));
                    if (Exiting || !Wall.Library.Contains(item)) return;
                    wallpaper.Approve(item, print);
                    if (Wall.Layout == WallpaperLayout.PerDisplay)
                        Wall.Displays.RemoveAll(x => x.Item == item.Id && x.Display != display);
                }
                catch (Exception error) { WallpaperNote(error.GetBaseException().Message); return; }
            }
            ApplyWallpaper(item, display);
        }

        private async void ImportWallpapers(string[] paths)
        {
            var button = Get<Button>("WallpaperImport");
            if (!button.IsEnabled) return;
            button.IsEnabled = false;
            var errors = new List<string>();
            WallpaperItem last = null;
            int count = 0;
            try
            {
                foreach (string path in paths)
                {
                    if (Exiting || Wall.Library.Count >= 120) break;
                    try
                    {
                        var entry = await Task.Run(() => WallpaperLibrary.FromFile(path));
                        if (Exiting) return;
                        last = AddWallpaper(entry);
                        count++;
                    }
                    catch (Exception error) { errors.Add(error.GetBaseException().Message); }
                }
                if (last != null)
                {
                    Get<CheckBox>("WallpaperFavourites").IsChecked = false;
                    RefreshWallpaperList(last);
                }
                WallpaperNote(errors.Count > 0 ? errors[0] : count == 0 ? "The wallpaper library is full." : "Wallpaper added. Choose Apply to use it.");
            }
            finally { button.IsEnabled = true; }
        }

        private WallpaperItem AddWallpaper(WallpaperItem item)
        {
            var compare = item.Kind == WallpaperKind.Link ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            var existing = Wall.Library.Find(x => x.Kind == item.Kind && String.Equals(x.Source, item.Source, compare));
            if (existing != null) return existing;
            if (Wall.Library.Count >= 120) throw new InvalidOperationException("The wallpaper library is full.");
            Wall.Library.Add(item);
            WallpaperChanged();
            return item;
        }

        private void AddWallpaperLink()
        {
            var box = Get<TextBox>("WallpaperUrl");
            try
            {
                var item = AddWallpaper(WallpaperLibrary.FromLink(box.Text));
                Get<CheckBox>("WallpaperFavourites").IsChecked = false;
                RefreshWallpaperList(item);
                box.Clear();
                WallpaperNote("Link added to your wallpaper library.");
            }
            catch (InvalidDataException error) { WallpaperNote(error.Message); }
            catch (InvalidOperationException error) { WallpaperNote(error.Message); }
        }

        private void RenameWallpaper()
        {
            var item = ChosenWallpaper;
            if (item == null || item.Kind == WallpaperKind.Scene) return;
            var text = new TextBox { Text = item.Name, MaxLength = 80, Padding = new Thickness(6), Margin = new Thickness(0, 0, 0, 10) };
            var body = new StackPanel { Margin = new Thickness(14) };
            var keep = new Button { Content = "Save name", IsDefault = true, HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(12, 5, 12, 5) };
            body.Children.Add(text);
            body.Children.Add(keep);
            var dialog = new Window { Owner = Window, Title = "Rename wallpaper", SizeToContent = SizeToContent.Height,
                Width = 330, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = body };
            keep.Click += delegate { dialog.DialogResult = true; };
            dialog.Loaded += delegate { text.Focus(); text.SelectAll(); };
            if (dialog.ShowDialog() != true) return;
            item.Name = WallpaperLibrary.CleanName(text.Text);
            WallpaperChanged();
            RefreshWallpaperList(item);
        }

        private void RemoveWallpaper()
        {
            var item = ChosenWallpaper;
            if (item == null || item.Kind == WallpaperKind.Scene) return;
            RemoveWallpaper(item);
        }

        private void RemoveWallpaper(WallpaperItem item)
        {
            var selected = ChosenWallpaper;
            wallpaper.Forget(item);
            Wall.Library.Remove(item);
            Wall.Displays.RemoveAll(x => x.Item == item.Id);
            if (Wall.SharedItem == item.Id)
            {
                Wall.SharedItem = WallpaperLibrary.Ridge.Id;
                if (Wall.Layout != WallpaperLayout.PerDisplay) Wall.Enabled = false;
            }
            if (Wall.Layout == WallpaperLayout.PerDisplay && Wall.Displays.Count == 0) Wall.Enabled = false;
            RefreshWallpaperList(selected == item ? null : selected);
            wallpaper.Tick();
            WallpaperChanged();
        }

        private async void ExportWallpaper()
        {
            var item = ChosenWallpaper;
            if (item == null || item.Kind == WallpaperKind.Scene) return;
            var dialog = new SaveFileDialog { Filter = "Wallpaper package (*.zip)|*.zip", DefaultExt = ".zip",
                FileName = "wallpaper.zip", OverwritePrompt = true };
            if (dialog.ShowDialog(Window) != true) return;
            try
            {
                await Task.Run(() => WallpaperLibrary.Export(item, dialog.FileName));
                WallpaperNote("Wallpaper package saved.");
            }
            catch (Exception error) { WallpaperNote("Could not export: " + error.GetBaseException().Message); }
        }

        private async void SaveWallpaperFrame()
        {
            var dialog = new SaveFileDialog { Filter = "PNG image (*.png)|*.png", DefaultExt = ".png",
                FileName = "wallpaper.png", OverwritePrompt = true };
            if (dialog.ShowDialog(Window) != true) return;
            try
            {
                await wallpaper.Capture(WallpaperDisplay(), dialog.FileName);
                WallpaperNote("Wallpaper frame saved.");
            }
            catch (Exception error) { WallpaperNote("Could not save frame: " + error.GetBaseException().Message); }
        }

        private bool ApplyWallpaper(WallpaperItem item, string display)
        {
            if (item == null || wallpaper == null) return false;
            if (item.Kind != WallpaperKind.Scene && item.Kind != WallpaperKind.Link && !File.Exists(item.Source))
            {
                WallpaperNote("This file has moved. Add it again from its new location.");
                return false;
            }
            if (Wall.Layout == WallpaperLayout.PerDisplay && String.IsNullOrEmpty(display)) return false;
            CloseWallpaperPreview();
            Wall.Assign(display, item);
            Wall.Enabled = true;
            wallpaper.Paused = false;
            wallpaper.Retry();
            wallpaper.Tick();
            WallpaperChanged();
            return true;
        }

        private void TurnWallpaperOff()
        {
            if (wallpaper == null) return;
            Wall.Enabled = false;
            wallpaper.Paused = false;
            wallpaper.Tick();
            WallpaperChanged();
        }

        private void PauseWallpaper(bool pause)
        {
            if (wallpaper == null || !Wall.Enabled) return;
            wallpaper.Paused = pause;
            wallpaper.Tick();
            WallpaperState();
        }

        private bool NextWallpaper()
        {
            if (wallpaper == null || Wall.Library.Count == 0) return false;
            var choices = Wall.Library.Where(x => x.Favourite && Available(x)).ToList();
            if (choices.Count == 0) choices = Wall.Library.Where(Available).ToList();
            if (choices.Count == 0) return false;
            int next = choices.FindIndex(x => x.Id == Wall.SharedItem) + 1;
            return ApplyWallpaper(choices[next % choices.Count], WallpaperDisplay());
        }

        private static bool Available(WallpaperItem item)
        {
            return item.Kind != WallpaperKind.Program && (item.Kind == WallpaperKind.Link || File.Exists(item.Source));
        }

        private void WallpaperTick()
        {
            if (wallpaper == null) return;
            wallpaper.Tick();
            if (wallpaperPreview != null)
            {
                if (wallpaperPreview.Error != null)
                {
                    string error = wallpaperPreview.Error;
                    CloseWallpaperPreview();
                    WallpaperNote("Preview: " + error);
                }
                else if (wallpaperPreview.Ready) wallpaperPreview.Readings(Data, 0);
            }
            if (Get<Grid>("WallpaperPage").IsVisible) WallpaperState();
            if (Wall.RotateMinutes > 0 && Wall.Enabled && DateTime.UtcNow >= rotateAt && wallpaper.Status.StartsWith("Playing", StringComparison.Ordinal))
            {
                rotateAt = DateTime.UtcNow.AddMinutes(Wall.RotateMinutes);
                NextWallpaper();
            }
            if (Wall.SaverMinutes == 0 || wallpaper.Locked || WallpaperForeground.Remote || wallpaperSaver != null) return;
            if (WallpaperForeground.IdleFor(Wall.SaverMinutes))
            {
                if (!saverUsedThisIdle) StartWallpaperSaver();
                saverUsedThisIdle = true;
            }
            else saverUsedThisIdle = false;
        }

        private void StartWallpaperSaver()
        {
            if (wallpaper == null || wallpaperSaver != null || wallpaper.Locked || WallpaperForeground.Remote) return;
            CloseWallpaperPreview();
            bool wasPaused = wallpaper.Paused;
            PauseWallpaper(true);
            wallpaperSaver = new WallpaperSaver(wallpaper.Targets(true), Wall.Fit, delegate
            {
                wallpaperSaver = null;
                if (!Exiting) PauseWallpaper(wasPaused);
            });
            wallpaperSaver.Show();
        }

        private void CloseWallpaper()
        {
            CloseWallpaperPreview();
            if (wallpaperSaver != null) wallpaperSaver.Dispose();
            wallpaperWrite.Stop();
            SaveWallpaper();
            if (wallpaper != null) wallpaper.Dispose();
        }
    }
}
