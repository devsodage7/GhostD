using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace GhostD
{
    internal sealed class Studio
    {
        private readonly Rainmeter rainmeter = new Rainmeter();
        private readonly string[] pages = { "Studio", "Skins", "Layouts", "Packages", "Settings" };
        private readonly ListBox skinList;
        private readonly ListBox layoutList;
        private readonly TextBox search;
        private Engine engine = new Engine();
        private Library library;
        private string selectedPackage;
        private string filter = "";
        private bool activeOnly;
        private bool busy;

        public Window Window { get; private set; }

        public Studio()
        {
            Window = App.LoadWindow();
            skinList = Control<ListBox>("SkinList");
            layoutList = Control<ListBox>("LayoutList");
            search = Control<TextBox>("Search");

            foreach (string page in pages)
            {
                string name = page;
                Control<RadioButton>("Nav" + page).Checked += (sender, args) => ShowPage(name);
            }
            Window.Loaded += OnLoaded;
            Window.AddHandler(Button.ClickEvent, new RoutedEventHandler(OnClick));
            Window.PreviewKeyDown += OnKey;
            Window.DragOver += OnDragOver;
            Window.Drop += OnDrop;
            search.TextChanged += (sender, args) => UpdateFilter();
            skinList.SelectionChanged += (sender, args) => UpdateSkinControls();
            layoutList.SelectionChanged += (sender, args) => UpdateLayoutControls();
        }

        private async void OnLoaded(object sender, RoutedEventArgs args)
        {
            Window.Loaded -= OnLoaded;
            await Run("Reading the desktop library…", async delegate
            {
                rainmeter.Attach(HwndSource.FromHwnd(new WindowInteropHelper(Window).Handle));
                await Rescan();
                Report(engine.Running ? "Connected to Rainmeter." : "Ready.", false);
            });
        }

        private async void OnClick(object sender, RoutedEventArgs args)
        {
            var button = args.Source as ButtonBase;
            var action = button == null ? null : button.Tag as string;
            if (action == null) return;

            if (action.StartsWith("page:", StringComparison.Ordinal))
            {
                ShowPage(action.Substring(5));
                return;
            }
            switch (action)
            {
                case "close": Window.Close(); return;
                case "minimize": SystemCommands.MinimizeWindow(Window); return;
                case "maximize":
                    if (Window.WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(Window);
                    else SystemCommands.MaximizeWindow(Window);
                    return;
                case "filter-active": UpdateFilter(); return;
            }
            if (busy) return;

            switch (action)
            {
                case "scan": await ScanFromUi(); break;
                case "start-engine": await Run("Starting Rainmeter…", async delegate
                {
                    await EnsureRunning();
                    await Rescan();
                    Report("Rainmeter is connected.", false);
                }); break;
                case "engine-settings": ShowPage("Settings"); break;
                case "choose-engine": await ChooseEngine(); break;
                case "auto-engine": await SetEngine(null); break;
                case "add-starters": await AddStarters(); break;
                case "load-skin": await SetSkinLoaded(true); break;
                case "unload-skin": await SetSkinLoaded(false); break;
                case "refresh-skin": await SkinCommand("Refresh"); break;
                case "manage-skin": await SkinCommand("Manage"); break;
                case "edit-skin": await EditSkin(); break;
                case "skin-folder": await OpenFolder(library == null || SelectedSkin == null ? null : Path.GetDirectoryName(SelectedSkin.FullPath)); break;
                case "import-layout": await ImportLayout(); break;
                case "apply-layout": await ApplyLayout(); break;
                case "layout-manager": await NativeDialog("Manage", "Layouts"); break;
                case "native-settings": await NativeDialog("Manage", "Settings"); break;
                case "native-plugins": await NativeDialog("About", "Plugins"); break;
                case "browse-package": await BrowsePackage(); break;
                case "install-package": await InstallPackage(); break;
                case "extension-folder": await ShowExtension(); break;
                case "layout-folder": await OpenFolder(library == null ? null : library.LayoutsFolder); break;
                case "skins-folder": await OpenFolder(library == null ? null : library.SkinsFolder); break;
                case "profile-folder": await OpenFolder(library == null ? null : library.SettingsFolder); break;
                case "plugin-folder": await OpenFolder(library == null ? null : library.PluginsFolder); break;
                case "addons-folder": await OpenFolder(library == null ? null : library.AddonsFolder); break;
                case "get-engine": OpenUrl("https://www.rainmeter.net/"); break;
                case "manual": OpenUrl("https://docs.rainmeter.net/manual/"); break;
            }
        }

        private async void OnKey(object sender, KeyEventArgs args)
        {
            if (busy) return;
            if (args.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            {
                args.Handled = true;
                ShowPage("Skins");
                search.Focus();
                search.SelectAll();
            }
            else if (args.Key == Key.F5)
            {
                args.Handled = true;
                await ScanFromUi();
            }
        }

        private static string DroppedPackage(IDataObject data)
        {
            if (!data.GetDataPresent(DataFormats.FileDrop)) return null;
            var paths = data.GetData(DataFormats.FileDrop) as string[];
            if (paths == null || paths.Length != 1) return null;
            return String.Equals(Path.GetExtension(paths[0]), ".rmskin", StringComparison.OrdinalIgnoreCase) ? paths[0] : null;
        }

        private void OnDragOver(object sender, DragEventArgs args)
        {
            args.Effects = !busy && DroppedPackage(args.Data) != null ? DragDropEffects.Copy : DragDropEffects.None;
            args.Handled = true;
        }

        private async void OnDrop(object sender, DragEventArgs args)
        {
            args.Handled = true;
            if (busy) return;
            string file = DroppedPackage(args.Data);
            if (file != null) await InspectPackage(file);
        }

        private void ShowPage(string name)
        {
            foreach (string page in pages)
            {
                Control<FrameworkElement>(page + "Page").Visibility = page == name ? Visibility.Visible : Visibility.Collapsed;
            }
            var tab = Control<RadioButton>("Nav" + name);
            if (tab.IsChecked != true) tab.IsChecked = true;
        }

        private Task ScanFromUi()
        {
            return Run("Scanning Rainmeter folders…", async delegate
            {
                await Rescan();
                string message = "Library updated.";
                if (library.SkippedFolders > 0) message += " Some folders could not be read.";
                Report(message, false);
            });
        }

        private async Task Rescan()
        {
            var oldSkin = SelectedSkin;
            var oldLayout = SelectedLayout;
            engine = rainmeter.Find();
            var paths = await rainmeter.QueryPaths(engine);
            library = await Task.Run(() => Library.Scan(engine, paths));

            skinList.ItemsSource = library.Skins;
            CollectionViewSource.GetDefaultView(skinList.ItemsSource).Filter = MatchesFilter;
            if (oldSkin != null)
            {
                skinList.SelectedItem = library.Skins.FirstOrDefault(skin =>
                    String.Equals(skin.FullPath, oldSkin.FullPath, StringComparison.OrdinalIgnoreCase));
            }
            layoutList.ItemsSource = library.Layouts;
            if (oldLayout != null)
            {
                layoutList.SelectedItem = library.Layouts.FirstOrDefault(layout =>
                    String.Equals(layout.Folder, oldLayout.Folder, StringComparison.OrdinalIgnoreCase));
            }
            var extensions = Control<ListBox>("ExtensionList");
            extensions.ItemsSource = library.Extensions;
            extensions.Visibility = library.Extensions.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            Control<TextBlock>("ExtensionsEmpty").Visibility = library.Extensions.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
            Control<TextBlock>("LayoutsEmpty").Visibility = library.Layouts.Count > 0 ? Visibility.Collapsed : Visibility.Visible;

            ShowEngine();
            SetText("SkinTotal", library.Skins.Count.ToString());
            SetText("LayoutTotal", library.Layouts.Count.ToString());
            SetText("ExtensionTotal", library.Extensions.Count.ToString());
            SetText("ActiveTotal", library.Skins.Count(skin => skin.Active) + " on desktop");
            UpdateFilter();
            UpdateLayoutControls();
        }

        private void ShowEngine()
        {
            bool located = engine.Exe != null;
            string version = located ? FileVersionInfo.GetVersionInfo(engine.Exe).FileVersion : "";
            SetText("EngineState", engine.Running ? "Engine online" : located ? "Engine ready" : "No engine found");
            SetText("EngineCaption", located ? "Rainmeter " + version : "Connect Rainmeter in Settings");
            Control<System.Windows.Shapes.Ellipse>("EngineDot").Fill = engine.Running
                ? (Brush)Window.FindResource("SeaGlass") : new SolidColorBrush(Color.FromRgb(227, 186, 122));

            var button = Control<Button>("SidebarEngineButton");
            button.Content = engine.Running ? "Connection settings" : located ? "Start engine" : "Select engine";
            button.Tag = located && !engine.Running ? "start-engine" : "engine-settings";
            SetText("EnginePathText", engine.Exe ?? "No Rainmeter installation selected.");
            SetText("EngineVersionText", (rainmeter.Preferred == null ? "Auto-detect" : "Manual selection") +
                (located ? "  ·  Rainmeter " + version : ""));
            SetText("ProfilePathText", "Settings: " + library.SettingsFolder);
            SetText("SkinPathText", "Skins: " + library.SkinsFolder);
            Control<Button>("InstallPackageButton").IsEnabled = selectedPackage != null && File.Exists(engine.Installer);
        }

        private bool MatchesFilter(object item)
        {
            var skin = (Skin)item;
            if (activeOnly && !skin.Active) return false;
            return filter.Length == 0 || skin.Config.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0 ||
                skin.File.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void UpdateFilter()
        {
            filter = search.Text.Trim();
            activeOnly = Control<CheckBox>("ActiveOnly").IsChecked == true;
            Control<TextBlock>("SearchHint").Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (skinList.ItemsSource != null) CollectionViewSource.GetDefaultView(skinList.ItemsSource).Refresh();
            var empty = Control<TextBlock>("SkinEmpty");
            empty.Visibility = skinList.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            empty.Text = library == null || library.Skins.Count == 0
                ? "No skins yet. Add the starter skins in Studio or open a package." : "No variants match this filter.";
            UpdateSkinControls();
        }

        private void UpdateSkinControls()
        {
            var skin = SelectedSkin;
            Control<WrapPanel>("SkinActions").IsEnabled = skin != null;
            Control<Button>("LoadSkinButton").IsEnabled = skin != null && !skin.Active && engine.Exe != null;
            Control<Button>("UnloadSkinButton").IsEnabled = skin != null && skin.Active;
            Control<Button>("RefreshSkinButton").IsEnabled = skin != null && skin.Active;
            SetText("SkinDetail", skin == null ? "Select a skin to manage it." : skin.Config + "\\" + skin.File);
        }

        private void UpdateLayoutControls()
        {
            var layout = SelectedLayout;
            Control<Button>("ApplyButton").IsEnabled = engine.Exe != null && layout != null;
            SetText("LayoutDetail", layout == null ? "Select a layout to check its skins." : layout.Title + "  ·  " + layout.Subtitle);
            string hint = "";
            if (layout != null && layout.Readable)
            {
                hint = layout.Missing.Length == 0
                    ? "All referenced configs and variant slots are available."
                    : "Unavailable: " + String.Join(", ", layout.Missing.Take(4)) +
                        (layout.Missing.Length > 4 ? " +" + (layout.Missing.Length - 4) + " more" : "");
            }
            SetText("LayoutMissing", hint);
        }

        private async Task EnsureRunning()
        {
            engine = rainmeter.Find();
            if (engine.Running) return;
            rainmeter.Start(engine);
            for (int attempt = 0; attempt < 32; attempt++)
            {
                await Task.Delay(160);
                engine = rainmeter.Find();
                if (engine.Running && engine.Tray != IntPtr.Zero) return;
            }
            if (!engine.Running) throw new InvalidOperationException("Rainmeter did not open. Check your installation and try again.");
        }

        private async Task ChooseEngine()
        {
            var picker = new OpenFileDialog { Filter = "Rainmeter engine (Rainmeter.exe)|Rainmeter.exe", CheckFileExists = true };
            if (picker.ShowDialog(Window) == true) await SetEngine(picker.FileName);
        }

        private Task SetEngine(string exe)
        {
            return Run("Checking engine selection…", async delegate
            {
                rainmeter.Choose(exe);
                await Rescan();
                Report(engine.Exe == null ? "No Rainmeter installation found." : "Rainmeter installation selected.", false);
            });
        }

        private Task AddStarters()
        {
            return Run("Adding starter skins…", async delegate
            {
                await EnsureRunning();
                var paths = await rainmeter.QueryPaths(engine);
                var added = await Task.Run(delegate
                {
                    var profile = Library.ForProfile(engine, paths);
                    return Tuple.Create(profile.AddStarterSkins(), profile.AddStarterLayouts());
                });
                if (added.Item1 > 0) await Rainmeter.Send(engine, "RefreshApp");
                await Rescan();
                ShowPage("Skins");
                Control<CheckBox>("ActiveOnly").IsChecked = false;
                search.Text = "GhostD";
                UpdateFilter();
                Report(added.Item1 + added.Item2 > 0
                    ? "Starter skins and layouts are ready. Select a skin to load it."
                    : "Starter skins and layouts are already in this library.", false);
            });
        }

        private Task SetSkinLoaded(bool load)
        {
            var skin = SelectedSkin;
            if (skin == null) return Task.CompletedTask;
            return Run(load ? "Loading skin…" : "Unloading skin…", async delegate
            {
                if (!File.Exists(skin.FullPath) && load) throw new FileNotFoundException("This skin was moved or removed. Rescan the library.");
                await EnsureRunning();
                if (load) await Rainmeter.Send(engine, "ActivateConfig", skin.Config, skin.File);
                else await Rainmeter.Send(engine, "DeactivateConfig", skin.Config);

                HashSet<string> open = null;
                for (int attempt = 0; attempt < 12; attempt++)
                {
                    await Task.Delay(140);
                    open = await Task.Run(() => Rainmeter.LoadedSkins(engine));
                    if (open.Contains(skin.FullPath) == load) break;
                }
                foreach (var item in library.Skins) item.Active = open.Contains(item.FullPath);
                SetText("ActiveTotal", library.Skins.Count(item => item.Active) + " on desktop");
                ShowEngine();
                UpdateFilter();
                if (skin.Active == load) Report(load ? skin.Title + " is on the desktop." : skin.Title + " was unloaded.", false);
                else Report("Rainmeter did not change this skin. Check Game Mode or the native log.", true);
            });
        }

        private Task SkinCommand(string verb)
        {
            var skin = SelectedSkin;
            if (skin == null) return Task.CompletedTask;
            return Run("Contacting Rainmeter…", async delegate
            {
                await EnsureRunning();
                if (verb == "Manage") await Rainmeter.Send(engine, "Manage", "Skins", skin.Config, skin.File);
                else await Rainmeter.Send(engine, "Refresh", skin.Config);
                Report(verb == "Manage" ? "Opened Rainmeter’s skin controls." : "Skin refresh requested.", false);
            });
        }

        private Task NativeDialog(string verb, string tab)
        {
            return Run("Opening Rainmeter…", async delegate
            {
                await EnsureRunning();
                await Rainmeter.Send(engine, verb, tab);
                ShowEngine();
                Report("Opened Rainmeter: " + tab + ".", false);
            });
        }

        private Task EditSkin()
        {
            var skin = SelectedSkin;
            if (skin == null) return Task.CompletedTask;
            return Run("Opening the skin INI…", delegate
            {
                if (!File.Exists(skin.FullPath)) throw new FileNotFoundException("The skin file was moved or removed.");
                var notepad = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "notepad.exe");
                using (Process.Start(new ProcessStartInfo(notepad, "\"" + skin.FullPath + "\"") { UseShellExecute = false })) { }
                Report("Opened " + skin.File + " in Notepad.", false);
                return Task.CompletedTask;
            });
        }

        private async Task ImportLayout()
        {
            if (library == null || engine.Exe == null)
            {
                Report("Select an engine in Settings before importing a layout.", true);
                return;
            }
            var picker = new OpenFileDialog { Filter = "Saved layout (Rainmeter.ini)|Rainmeter.ini", CheckFileExists = true };
            if (picker.ShowDialog(Window) != true) return;
            await Run("Importing layout…", async delegate
            {
                string currentIni = Path.Combine(library.SettingsFolder, "Rainmeter.ini");
                if (String.Equals(Path.GetFullPath(picker.FileName), Path.GetFullPath(currentIni), StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("That is the active profile. Use Save in Rainmeter to capture it as a layout.");
                }
                await Task.Run(() => library.ImportLayout(picker.FileName));
                await Rescan();
                Report("Layout imported. It has not been applied.", false);
            });
        }

        private async Task ApplyLayout()
        {
            var layout = SelectedLayout;
            if (layout == null) return;
            string message = "Apply “" + layout.Title + "” to the Rainmeter desktop?";
            if (layout.Missing.Length > 0) message += "\n\n" + layout.Missing.Length + " config(s) or saved variants are unavailable.";
            if (layout.Wallpaper && layout.Name != "@Backup") message += "\n\nThis layout includes a wallpaper.";
            if (MessageBox.Show(Window, message, "Apply layout", MessageBoxButton.YesNo, MessageBoxImage.Question,
                MessageBoxResult.No) != MessageBoxResult.Yes) return;

            await Run("Applying layout…", async delegate
            {
                if (!File.Exists(Path.Combine(layout.Folder, "Rainmeter.ini"))) throw new FileNotFoundException("This layout no longer exists.");
                await EnsureRunning();
                await Rainmeter.Send(engine, "LoadLayout", layout.Name);
                await Task.Delay(350);
                await Rescan();
                Report("Layout sent to Rainmeter: " + layout.Title + ".", false);
            });
        }

        private async Task BrowsePackage()
        {
            var picker = new OpenFileDialog { Filter = "Rainmeter packages (*.rmskin)|*.rmskin", CheckFileExists = true };
            if (picker.ShowDialog(Window) == true) await InspectPackage(picker.FileName);
        }

        private Task InspectPackage(string file)
        {
            ShowPage("Packages");
            return Run("Reading package inventory…", async delegate
            {
                selectedPackage = null;
                Control<StackPanel>("PackageReview").Visibility = Visibility.Collapsed;
                SkinPackage package;
                try
                {
                    package = await Task.Run(() => SkinPackage.Inspect(file));
                }
                catch (InvalidDataException)
                {
                    selectedPackage = file;
                    SetText("PackageName", Path.GetFileName(file));
                    SetText("PackageMeta", "The ZIP inventory could not be read.");
                    SetText("PackageComponents", "Contents not verified");
                    SetText("PackageNotice", "Rainmeter’s installer can check whether this file uses a supported format.");
                    SetText("PackageFiles", "No file preview.");
                    ShowPackageActions();
                    Report("Could not preview this package.", true);
                    return;
                }
                selectedPackage = package.File;
                SetText("PackageName", package.Name);
                var metadata = new[] { package.Author, package.Version, package.MinimumRainmeter == null ? null : "Rainmeter " + package.MinimumRainmeter + " or newer" };
                var known = metadata.Where(value => !String.IsNullOrWhiteSpace(value)).Select(ShortLabel);
                SetText("PackageMeta", known.Any() ? String.Join("  ·  ", known) : Path.GetFileName(package.File));
                SetText("PackageComponents", String.Format("{0} skin suites  ·  {1} layouts  ·  {2} DLLs  ·  {3} add-ons  ·  {4} Lua files  ·  {5} executables/scripts",
                    package.Skins, package.Layouts, package.Plugins, package.Addons, package.Scripts, package.Programs));
                SetText("PackageNotice", (package.HasManifest ? "" : "No recognised package manifest. ") +
                    "Counts are based on file names. The native installer handles compatibility and installation.");
                SetText("PackageFiles", package.Contents.Length == 0 ? "No files to preview." : String.Join("\n", package.Contents.Select(ShortLabel)));
                ShowPackageActions();
                Report("Package preview ready.", false);
            });
        }

        private static string ShortLabel(string text)
        {
            return text.Length > 140 ? text.Substring(0, 137) + "…" : text;
        }

        private void ShowPackageActions()
        {
            Control<StackPanel>("PackageReview").Visibility = Visibility.Visible;
            Control<Button>("InstallPackageButton").IsEnabled = File.Exists(engine.Installer);
        }

        private Task InstallPackage()
        {
            return Run("Opening the native skin installer…", async delegate
            {
                var current = rainmeter.Find();
                var paths = await rainmeter.QueryPaths(current);
                if (paths.Settings != null && !Library.SameFolder(paths.Settings, Library.DefaultSettingsFolder(current)))
                {
                    throw new InvalidOperationException("Rainmeter’s package installer targets the standard or portable profile, not this custom INI location.");
                }
                Rainmeter.OpenPackage(current, selectedPackage);
                Report("Review the native installer. Press F5 here when it closes.", false);
            });
        }

        private Task ShowExtension()
        {
            var extension = Control<ListBox>("ExtensionList").SelectedItem as Extension;
            if (extension == null)
            {
                Report("Select a plugin or add-on first.", true);
                return Task.CompletedTask;
            }
            return OpenFolder(Directory.Exists(extension.Path) ? extension.Path : Path.GetDirectoryName(extension.Path));
        }

        private Task OpenFolder(string folder)
        {
            return Run("Opening folder…", delegate
            {
                if (!Directory.Exists(folder)) throw new DirectoryNotFoundException("This folder has not been created for the selected profile.");
                using (Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true })) { }
                Report("Opened folder.", false);
                return Task.CompletedTask;
            });
        }

        private void OpenUrl(string url)
        {
            try
            {
                using (Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })) { }
            }
            catch (System.ComponentModel.Win32Exception error) { Report(error.Message, true); }
        }

        private async Task Run(string caption, Func<Task> action)
        {
            if (busy) return;
            busy = true;
            Report(caption, false);
            var progress = Control<ProgressBar>("Working");
            progress.Visibility = Visibility.Visible;
            progress.IsIndeterminate = true;
            try { await action(); }
            catch (Exception error) { Report(error.GetBaseException().Message, true); }
            finally
            {
                progress.IsIndeterminate = false;
                progress.Visibility = Visibility.Collapsed;
                busy = false;
            }
        }

        private void Report(string text, bool error)
        {
            var status = Control<TextBlock>("StatusText");
            status.Text = text;
            status.ToolTip = text;
            status.Foreground = error ? new SolidColorBrush(Color.FromRgb(247, 170, 150)) : (Brush)Window.FindResource("Muted");
        }

        private Skin SelectedSkin { get { return skinList.SelectedItem as Skin; } }
        private Layout SelectedLayout { get { return layoutList.SelectedItem as Layout; } }

        private void SetText(string name, string text)
        {
            Control<TextBlock>(name).Text = text;
        }

        private T Control<T>(string name) where T : FrameworkElement
        {
            return (T)Window.FindName(name);
        }
    }
}
