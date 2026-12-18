using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Forms = System.Windows.Forms;

namespace GhostD
{
    internal sealed partial class Studio
    {
        private const int WorkspacePinLimit = 16;
        private readonly WorkspaceService workspaceService = new WorkspaceService();
        private readonly CancellationTokenSource workspaceLifetime = new CancellationTokenSource();
        private WorkspaceSnapshot workspaceSnapshot;
        private CancellationTokenSource workspaceRefresh;
        private WorkspacePins workspaceStore;
        private List<string> workspacePins;
        private bool workspaceLaunching, workspaceAttempted;
        private string workspaceTrayStatus;
        private Forms.ToolStripMenuItem workspaceTray;

        private sealed class WorkspaceRow
        {
            internal readonly string Name;
            internal readonly bool Missing;
            private readonly string display;

            internal WorkspaceRow(string name, string details, bool missing = false)
            {
                Name = name; Missing = missing;
                display = String.IsNullOrEmpty(details) ? name : name + "  ·  " + details;
            }

            public override string ToString() { return display; }
        }

        private void BuildWorkspaceControls()
        {
            Get<Button>("WorkspaceRefresh").Click += delegate { StartWorkspaceRefresh(); };
            Get<Button>("WorkspaceHelp").Click += delegate
            {
                try
                {
                    using (Process.Start(new ProcessStartInfo("https://learn.microsoft.com/windows/wsl/install")
                    { UseShellExecute = true })) { }
                }
                catch (Exception) { WorkspaceMessage("Could not open the Microsoft WSL setup guide."); }
            };
            Get<ListBox>("WorkspaceInstalled").SelectionChanged += delegate { WorkspaceButtons(); };
            Get<ListBox>("WorkspaceFavourites").SelectionChanged += delegate { WorkspaceButtons(); };
            Get<Button>("WorkspaceLaunch").Click += async delegate { await OpenSelectedWorkspace("WorkspaceInstalled"); };
            Get<Button>("WorkspaceLaunchFavourite").Click += async delegate { await OpenSelectedWorkspace("WorkspaceFavourites"); };
            Get<Button>("WorkspacePin").Click += delegate { ChangeWorkspacePin("WorkspaceInstalled", true); };
            Get<Button>("WorkspaceRemove").Click += delegate { ChangeWorkspacePin("WorkspaceFavourites", false); };
            Get<FrameworkElement>("WorkspacesPage").IsVisibleChanged += delegate
            {
                if (!WorkspacePageVisible()) CancelWorkspaceRefresh();
                else StartWorkspaceRefresh();
            };
            Window.StateChanged += delegate
            {
                if (!WorkspacePageVisible()) CancelWorkspaceRefresh();
                else if (workspaceSnapshot == null) StartWorkspaceRefresh();
            };
            Window.Deactivated += delegate
            {
                if (workspaceRefresh == null) return;
                Window.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (!Exiting && workspaceRefresh != null && new WallpaperForeground(null).Fullscreen)
                    {
                        CancelWorkspaceRefresh();
                        WorkspaceMessage("Refresh paused while a fullscreen app is active. Choose Refresh when you return.");
                    }
                }));
            };
        }

        private void ShowWorkspaces()
        {
            if (Get<RadioButton>("WorkspacesTab").IsChecked != true)
            {
                Get<RadioButton>("WorkspacesTab").IsChecked = true;
                return;
            }
            Show("DeskPage", false);
            Show("TaskbarPage", false);
            Show("WallpaperPage", false);
            Show("BarDockPage", false);
            CloseWallpaperPreview();
            EnsureWorkspacePins();
            RenderWorkspaceRows();
            Show("WorkspacesPage", true);
        }

        private bool WorkspacePageVisible()
        {
            return ready && !Exiting && Window.WindowState != WindowState.Minimized &&
                Get<FrameworkElement>("WorkspacesPage").IsVisible;
        }

        private void EnsureWorkspacePins()
        {
            if (workspacePins != null) return;
            workspaceStore = new WorkspacePins(Path.Combine(Files.Folder, "workspaces.xml"));
            workspacePins = new List<string>(workspaceStore.Load());
        }

        private Forms.ToolStripMenuItem WorkspaceTray()
        {
            workspaceTray = new Forms.ToolStripMenuItem("Workspaces");
            workspaceTray.DropDownItems.Add("Open Workspaces");
            workspaceTray.DropDownOpening += delegate
            {
                EnsureWorkspacePins();
                workspaceTray.DropDownItems.Clear();
                workspaceTray.DropDownItems.Add("Open Workspaces", null, delegate { Open(); ShowWorkspaces(); });
                if (!String.IsNullOrEmpty(workspaceTrayStatus))
                {
                    workspaceTray.DropDownItems.Add(workspaceTrayStatus).Enabled = false;
                }
                if (workspacePins.Count == 0)
                {
                    workspaceTray.DropDownItems.Add("No favourites pinned").Enabled = false;
                    return;
                }
                workspaceTray.DropDownItems.Add(new Forms.ToolStripSeparator());
                foreach (var pin in workspacePins)
                {
                    string name = pin;
                    var entry = workspaceTray.DropDownItems.Add(name.Replace("&", "&&"), null, async delegate
                    {
                        await LaunchWorkspace(name, true);
                    });
                    entry.Enabled = !workspaceLaunching;
                    entry.AccessibleName = "Open WSL terminal for " + name;
                }
            };
            return workspaceTray;
        }

        private void CancelWorkspaceRefresh()
        {
            var active = workspaceRefresh;
            workspaceRefresh = null;
            if (active != null)
            {
                active.Cancel();
                if (!Exiting) WorkspaceButtons();
            }
        }

        private async void StartWorkspaceRefresh()
        {
            if (!WorkspacePageVisible() || workspaceRefresh != null || workspaceLaunching) return;
            if (new WallpaperForeground(null).Fullscreen)
            {
                WorkspaceMessage("Refresh is paused while a fullscreen app is active.");
                return;
            }
            EnsureWorkspacePins();
            var current = CancellationTokenSource.CreateLinkedTokenSource(workspaceLifetime.Token);
            workspaceRefresh = current;
            WorkspaceMessage("Refreshing installed Linux distributions…");
            WorkspaceButtons();
            try
            {
                var host = Task.Run(new Func<string>(WorkspaceHostInfo), current.Token);
                Get<TextBlock>("WorkspaceHost").Text = "Reading local host information…";
                string information = await host;
                if (workspaceRefresh == current && WorkspacePageVisible())
                    Get<TextBlock>("WorkspaceHost").Text = information;
                current.Token.ThrowIfCancellationRequested();
                var latest = await workspaceService.RefreshAsync(current.Token);
                if (workspaceRefresh != current || !WorkspacePageVisible() || current.IsCancellationRequested) return;
                workspaceAttempted = true;
                workspaceSnapshot = latest;
                Get<TextBlock>("WorkspaceHost").Text = information + "\nWSL: " + WorkspaceProviderText(latest.Status) + "   |   Virtualization: Unknown";
                Get<TextBlock>("WorkspaceRefreshText").Text = "Last refresh attempt: " +
                    latest.RefreshedUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
                WorkspaceMessage(WorkspaceStatusText(latest.Status));
                RenderWorkspaceRows();
            }
            catch (OperationCanceledException) { }
            catch (Exception)
            {
                if (workspaceRefresh == current && WorkspacePageVisible())
                {
                    workspaceAttempted = true;
                    workspaceSnapshot = null;
                    RenderWorkspaceRows();
                    WorkspaceMessage("Could not refresh Workspaces. Choose Retry.");
                }
            }
            finally
            {
                if (workspaceRefresh == current)
                {
                    workspaceRefresh = null;
                    if (!Exiting) WorkspaceButtons();
                }
                current.Dispose();
            }
        }

        private static string WorkspaceProviderText(WorkspaceStatus status)
        {
            switch (status)
            {
                case WorkspaceStatus.Ready:
                case WorkspaceStatus.Partial:
                case WorkspaceStatus.Empty: return "Available";
                case WorkspaceStatus.Unavailable: return "Unavailable";
                default: return "Unknown";
            }
        }

        private static string WorkspaceStatusText(WorkspaceStatus status)
        {
            switch (status)
            {
                case WorkspaceStatus.Ready: return "Installed distributions are up to date.";
                case WorkspaceStatus.Partial: return "Some metadata is unknown. The installed names are available.";
                case WorkspaceStatus.Empty: return "No Linux distributions are installed. GhostD does not install them.";
                case WorkspaceStatus.Unavailable: return "WSL is not available. GhostD’s other features still work.";
                case WorkspaceStatus.AccessDenied: return "Windows denied access to WSL. GhostD did not request elevation.";
                case WorkspaceStatus.TimedOut: return "WSL did not respond in time. Choose Retry.";
                case WorkspaceStatus.Unsupported: return "WSL returned output GhostD could not read. Choose Retry or see setup help.";
                case WorkspaceStatus.Missing: return "This distribution is no longer installed. Refresh or remove the pin.";
                default: return "Could not read WSL. Choose Retry.";
            }
        }

        private void WorkspaceMessage(string text)
        {
            Get<TextBlock>("WorkspaceStatusText").Text = text;
        }

        private bool WorkspaceHasInventory()
        {
            return workspaceSnapshot != null && (workspaceSnapshot.Status == WorkspaceStatus.Ready ||
                workspaceSnapshot.Status == WorkspaceStatus.Partial || workspaceSnapshot.Status == WorkspaceStatus.Empty);
        }

        private void RenderWorkspaceRows()
        {
            var installed = Get<ListBox>("WorkspaceInstalled");
            var favourites = Get<ListBox>("WorkspaceFavourites");
            var previous = installed.SelectedItem as WorkspaceRow;
            var oldPin = favourites.SelectedItem as WorkspaceRow;
            bool known = WorkspaceHasInventory();
            var items = (known ? workspaceSnapshot.Distributions : new WorkspaceDistribution[0]).ToList();
            var pinned = new HashSet<string>(workspacePins, StringComparer.Ordinal);
            var found = new HashSet<string>(items.Select(item => item.Name), StringComparer.Ordinal);
            var rows = items.Select(item => new WorkspaceRow(item.Name,
                (item.State ?? "Unknown") + "  ·  " + (item.Version.HasValue ? "WSL " + item.Version.Value : "Generation unknown") +
                (item.IsDefault == true ? "  ·  Default" : "") + (pinned.Contains(item.Name) ? "  ·  Pinned" : ""))).ToList();
            var pins = workspacePins.Select(name => new WorkspaceRow(name,
                !known ? "Not checked" : found.Contains(name) ? "Ready to open" : "Not installed",
                known && !found.Contains(name))).ToList();
            installed.ItemsSource = rows;
            favourites.ItemsSource = pins;
            if (previous != null) installed.SelectedItem = rows.FirstOrDefault(row => row.Name == previous.Name);
            if (oldPin != null) favourites.SelectedItem = pins.FirstOrDefault(row => row.Name == oldPin.Name);
            WorkspaceButtons();
        }

        private void WorkspaceButtons()
        {
            var selected = Get<ListBox>("WorkspaceInstalled").SelectedItem as WorkspaceRow;
            var pin = Get<ListBox>("WorkspaceFavourites").SelectedItem as WorkspaceRow;
            var refresh = Get<Button>("WorkspaceRefresh");
            refresh.Content = workspaceAttempted && !WorkspaceHasInventory() ? "Retry" : "Refresh";
            bool free = !workspaceLaunching && workspaceRefresh == null;
            refresh.IsEnabled = free;
            Get<Button>("WorkspaceLaunch").IsEnabled = free && selected != null;
            Get<Button>("WorkspaceLaunchFavourite").IsEnabled = !workspaceLaunching && pin != null && !pin.Missing;
            Get<Button>("WorkspacePin").IsEnabled = selected != null && workspacePins != null &&
                workspacePins.Count < WorkspacePinLimit && !workspacePins.Contains(selected.Name);
            Get<Button>("WorkspaceRemove").IsEnabled = pin != null;
        }

        private void ChangeWorkspacePin(string list, bool pin)
        {
            var item = Get<ListBox>(list).SelectedItem as WorkspaceRow;
            if (item == null) return;
            var change = new List<string>(workspacePins);
            if (pin)
            {
                if (change.Contains(item.Name) || change.Count >= WorkspacePinLimit) return;
                change.Add(item.Name);
            }
            else if (!change.Remove(item.Name)) return;
            try
            {
                workspaceStore.Save(change);
                workspacePins = change;
                RenderWorkspaceRows();
                WorkspaceMessage(pin ? "Pinned to the Workspaces tray menu." : "Removed the favourite.");
            }
            catch (Exception) { WorkspaceMessage("Could not save favourites; no changes were applied."); }
        }

        private async Task OpenSelectedWorkspace(string list)
        {
            var item = Get<ListBox>(list).SelectedItem as WorkspaceRow;
            if (item != null && !item.Missing) await LaunchWorkspace(item.Name, false);
        }

        private async Task LaunchWorkspace(string name, bool fromTray)
        {
            if (workspaceLaunching || Exiting) return;
            CancelWorkspaceRefresh();
            workspaceLaunching = true;
            workspaceTrayStatus = "Checking installed distributions…";
            WorkspaceMessage(workspaceTrayStatus);
            WorkspaceButtons();
            try
            {
                await workspaceService.OpenTerminalAsync(name, workspaceLifetime.Token);
                workspaceTrayStatus = "Terminal launch requested";
                if (!Exiting) WorkspaceMessage("Terminal launch requested. Refresh to check whether the distribution is running.");
            }
            catch (WorkspaceLaunchException error)
            {
                workspaceTrayStatus = error.Status == WorkspaceStatus.Missing ? "Favourite not installed" : "Could not open terminal";
                if (!Exiting) WorkspaceMessage(WorkspaceStatusText(error.Status));
            }
            catch (OperationCanceledException) { }
            catch (Exception)
            {
                workspaceTrayStatus = "Could not open terminal";
                if (!Exiting) WorkspaceMessage("Windows could not open the terminal.");
            }
            finally
            {
                workspaceLaunching = false;
                if (!Exiting)
                {
                    if (!fromTray) workspaceTrayStatus = null;
                    WorkspaceButtons();
                }
            }
        }

        private void CloseWorkspaceControls()
        {
            CancelWorkspaceRefresh();
            workspaceLifetime.Cancel();
            workspaceLifetime.Dispose();
        }

        private static string WorkspaceHostInfo()
        {
            string cpu = "Unknown", memory = "Unknown", storage = "Unknown";
            try
            {
                using (var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                {
                    var value = key == null ? null : key.GetValue("ProcessorNameString") as string;
                    if (!String.IsNullOrWhiteSpace(value)) cpu = value.Trim();
                }
            }
            catch (Exception) { }
            try
            {
                ulong kib;
                if (GetPhysicallyInstalledSystemMemory(out kib))
                    memory = String.Format(CultureInfo.CurrentCulture, "{0:0.0} GiB", kib / 1048576.0);
            }
            catch (Exception) { }
            try
            {
                var volume = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory));
                if (volume.IsReady) storage = String.Format(CultureInfo.CurrentCulture, "{0} {1:0.0} GiB free",
                    volume.Name, volume.AvailableFreeSpace / 1073741824.0);
            }
            catch (Exception) { }
            return "CPU: " + cpu + "\nInstalled memory: " + memory + "   |   Windows volume: " + storage;
        }

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetPhysicallyInstalledSystemMemory(out ulong totalMemoryInKilobytes);
    }
}
