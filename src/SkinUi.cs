using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace GhostD
{
    internal sealed partial class Studio
    {
        private string selectedSkin;
        private readonly DispatcherTimer skinPulse = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        private readonly AudioLevel skinAudio = new AudioLevel();
        private readonly List<SkinView> activeSkins = new List<SkinView>();
        private Tile SelectedTile { get { return Current.Get(Selected, Selected == Kind.Skin ? selectedSkin : null); } }

        internal bool IsSelected(Tile tile)
        {
            return tile.Id == Selected && (Selected != Kind.Skin || tile.SkinId == selectedSkin);
        }

        internal SkinItem Skin(string id)
        {
            return id == null ? null : profile.Skins.Find(s => s.Id == id);
        }

        internal string Label(Tile tile)
        {
            if (tile.Id != Kind.Skin) return Desk.Labels[(int)tile.Id];
            var skin = Skin(tile.SkinId);
            return skin == null ? "Missing skin" : skin.Name;
        }

        private void SelectFirst()
        {
            var tile = Current.Tiles.FirstOrDefault(t => t.Visible) ?? Current.Get(Kind.ScreenStats);
            Selected = tile.Id;
            selectedSkin = tile.SkinId;
        }

        private void SetupSkins()
        {
            SyncSkinTiles();
            Get<Button>("AddSkin").Click += delegate
            {
                var dialog = new OpenFileDialog
                {
                    Title = "Add Rainmeter skins",
                    Filter = "Rainmeter skins|*.rmskin;*.zip;*.ini|Skin packages|*.rmskin;*.zip|Skin configuration|*.ini",
                    Multiselect = true, CheckFileExists = true
                };
                if (dialog.ShowDialog(Window) == true) ImportSkins(dialog.FileNames);
            };
            var page = Get<Grid>("DeskPage");
            page.DragOver += delegate(object sender, DragEventArgs e)
            {
                e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            page.Drop += delegate(object sender, DragEventArgs e)
            {
                var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (paths != null) ImportSkins(paths);
                e.Handled = true;
            };
            skinPulse.Tick += delegate
            {
                float level = skinAudio.Peak();
                foreach (var view in activeSkins) if (view.Audio) view.Pulse(level);
            };
        }

        private void SyncSkinTiles()
        {
            var list = Current.Tiles.Where(t => t.Id != Kind.Skin).ToList();
            foreach (var item in profile.Skins)
            {
                var tile = Current.Tiles.FirstOrDefault(t => t.SkinId == item.Id) ?? item.Placement(list.Count - Desk.Labels.Length);
                if (tile.Visible && !LoadSkin(item)) tile.Visible = false;
                list.Add(tile);
            }
            Current.Tiles = list.ToArray();
        }

        private bool LoadSkin(SkinItem item, bool reload = false)
        {
            if (item.View != null && !reload) return true;
            try
            {
                SkinConfig config;
                using (var file = new SkinSource(item.Source)) config = file.Load(item);
                var next = new SkinView(config, Data);
                if (item.View != null) item.View.Dispose();
                item.View = next;
                item.Error = null;
                return true;
            }
            catch (Exception e)
            {
                item.Error = e.GetBaseException().Message;
                return false;
            }
        }

        private sealed class SkinImport
        {
            internal readonly List<SkinItem> Items = new List<SkinItem>();
            internal readonly List<string> Skipped = new List<string>();
            internal const string Full = "Limit: 24 skins. Remove a skin to make room.";
        }

        private static SkinImport ScanSkins(string[] paths)
        {
            var result = new SkinImport();
            if (paths.Length > SkinItem.Limit) result.Skipped.Add("Only the first 24 files were checked.");
            foreach (var path in paths.Take(SkinItem.Limit))
            {
                try
                {
                    using (var source = new SkinSource(path))
                    {
                        foreach (var item in source.Candidates().Take(64))
                        {
                            if (result.Items.Count == SkinItem.Limit) { result.Skipped.Add(SkinImport.Full); return result; }
                            var name = Path.GetFileNameWithoutExtension(item.Entry);
                            if (String.Equals(name, "Settings", StringComparison.OrdinalIgnoreCase) ||
                                String.Equals(name, "Options", StringComparison.OrdinalIgnoreCase))
                            {
                                result.Skipped.Add(item.Name + ": Rainmeter settings panel.");
                                continue;
                            }
                            try
                            {
                                source.Load(item);
                                result.Items.Add(item);
                            }
                            catch (Exception e) { result.Skipped.Add(item.Name + ": " + e.GetBaseException().Message); }
                        }
                    }
                }
                catch (Exception e) { result.Skipped.Add(e.GetBaseException().Message); }
            }
            return result;
        }

        private async void ImportSkins(string[] paths)
        {
            var button = Get<Button>("AddSkin");
            if (!button.IsEnabled) return;
            button.IsEnabled = false;
            Status("Checking Rainmeter skins…");
            try
            {
                var result = await Task.Run(() => ScanSkins(paths));
                if (Exiting) return;
                AddSkins(result);
            }
            catch (Exception e) { Status("Could not add skin: " + e.GetBaseException().Message); }
            finally { button.IsEnabled = true; }
        }

        private void AddSkins(SkinImport result)
        {
            int added = 0;
            SkinItem first = null;
            foreach (var candidate in result.Items)
            {
                var item = profile.Skins.Find(s => String.Equals(s.Source, candidate.Source, StringComparison.OrdinalIgnoreCase) &&
                    String.Equals(s.Entry, candidate.Entry, StringComparison.OrdinalIgnoreCase));
                bool fresh = item == null;
                if (fresh)
                {
                    if (profile.Skins.Count >= SkinItem.Limit) { result.Skipped.Add(SkinImport.Full); break; }
                    item = candidate;
                }
                if (first == null && !LoadSkin(item))
                {
                    result.Skipped.Add(item.Name + ": " + item.Error);
                    continue;
                }
                if (fresh)
                {
                    var tile = item.Placement(profile.Skins.Count);
                    profile.Skins.Add(item);
                    Current.Tiles = Current.Tiles.Concat(new[] { tile }).ToArray();
                    windows.Add(new WidgetWindow(this, tile, Get<Canvas>("Miniatures")));
                    added++;
                }
                if (first == null) first = item;
            }
            if (first == null)
            {
                Status(result.Skipped.LastOrDefault() ?? "No compatible skin found. Choose a .rmskin, skin ZIP or .ini file.");
                return;
            }
            ShowLayouts(false);
            Current.Get(Kind.Skin, first.Id).Visible = true;
            Hidden = false;
            Selected = Kind.Skin;
            selectedSkin = first.Id;
            BuildRows();
            Commit();
            Save();
            Get<Panel>("Rows").UpdateLayout();
            if (added > 1) rows[profile.Skins.Last().Id].BringIntoView();
            rows[first.Id].BringIntoView();
            if (dirty) return; // Keep a save failure visible.
            Status((added == 0 ? "Already added. " : "Added " + added + (added == 1 ? " skin. " : " skins. ")) +
                "Showing " + first.Name + "." + (result.Skipped.Count > 0 ? " Skipped " + result.Skipped.Count + ". Hover for details." : ""));
            if (result.Skipped.Count > 0) Get<TextBlock>("Status").ToolTip = String.Join("\n", result.Skipped.Take(12));
        }

        private void ReloadSkin()
        {
            if (Selected != Kind.Skin) return;
            var item = Skin(selectedSkin);
            bool loaded = LoadSkin(item, true);
            Render();
            Status(loaded ? "Reloaded " + item.Name + "." : item.Error);
        }

        private void RemoveSkin()
        {
            if (Selected != Kind.Skin) return;
            var item = Skin(selectedSkin);
            if (MessageBox.Show(Window, "Remove " + item.Name + " from GhostD and its saved layouts?\nThe original file stays on disk.",
                "Remove skin", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            var widget = windows.First(w => w.Key == item.Id);
            widget.Remove();
            windows.Remove(widget);
            if (item.View != null) item.View.Dispose();
            profile.Skins.Remove(item);
            foreach (var desk in profile.Saved.Concat(new[] { Current, lastLayout }).Where(d => d != null))
                desk.Tiles = desk.Tiles.Where(t => t.SkinId != item.Id).ToArray();
            SelectFirst();
            BuildRows();
            LayoutList();
            Commit();
        }

        private void ConfigureSkins()
        {
            activeSkins.Clear();
            if (!Hidden)
                foreach (var tile in Current.Tiles.Where(t => t.Id == Kind.Skin && t.Visible))
                {
                    var item = Skin(tile.SkinId);
                    if (item.View != null) activeSkins.Add(item.View);
                }
            barMusicActive = BarUsesMusic;
            Data.Configure(Current, Hidden, activeSkins.Any(v => v.Hardware), activeSkins.Any(v => v.Music), barMusicActive);
            skinPulse.IsEnabled = activeSkins.Any(v => v.Audio);
            if (!skinPulse.IsEnabled) skinAudio.Dispose();
            TickSkins();
        }

        private void TickSkins()
        {
            foreach (var view in activeSkins) view.Tick();
        }

        private void CloseSkins()
        {
            skinPulse.Stop();
            skinAudio.Dispose();
            foreach (var skin in profile.Skins) if (skin.View != null) skin.View.Dispose();
        }
    }
}
