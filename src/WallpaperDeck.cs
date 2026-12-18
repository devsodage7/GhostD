using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Win32;
using Forms = System.Windows.Forms;
using System.Windows.Threading;

namespace GhostD
{
    internal sealed class WallpaperDeck : IDisposable
    {
        private sealed class Slot : IDisposable
        {
            internal DesktopSurface Player, Incoming;
            internal string Requested, Failure, WatchKey;
            internal long Started;

            public void Dispose()
            {
                if (Incoming != null) Incoming.Dispose();
                if (Player != null) Player.Dispose();
            }
        }

        internal readonly WallpaperOptions Options;
        private readonly Dictionary<string, Slot> slots = new Dictionary<string, Slot>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> pauses = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly WallpaperWatchdog watchdog = new WallpaperWatchdog();
        private readonly Dictionary<string, string> approvedPrograms = new Dictionary<string, string>();
        private readonly Dispatcher dispatcher;
        private readonly Stopwatch watch = Stopwatch.StartNew();
        private readonly DispatcherTimer pointer;
        private readonly Readout data;
        private readonly AudioLevel audio = new AudioLevel();
        private DesktopLayer layer;
        private Forms.Screen[] screens;
        private WallpaperForeground foreground;
        private long nextLayer;
        private bool locked, disposed;
        internal bool Paused;
        internal string Status { get; private set; }

        internal WallpaperDeck(WallpaperOptions options, Readout data, Dispatcher dispatcher)
        {
            Options = options;
            this.data = data;
            this.dispatcher = dispatcher;
            pointer = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = TimeSpan.FromMilliseconds(50) };
            pointer.Tick += Pointer;
            SystemEvents.SessionSwitch += SessionChanged;
            RefreshDisplays();
            Status = "Windows background";
        }

        internal Forms.Screen[] Screens { get { return screens; } }
        internal bool Locked { get { return locked; } }
        internal int Surfaces { get { return slots.Values.Count(x => x.Player != null); } }

        // Last Tick's pause reason for a display slot, including session lock,
        // user pause, battery/remote rules and foreground application rules.
        internal string PauseReason(string display)
        {
            string reason;
            return display != null && pauses.TryGetValue(display, out reason) ? reason : null;
        }

        internal void RefreshDisplays()
        {
            screens = Forms.Screen.AllScreens.OrderByDescending(screen => screen.Primary)
                .ThenBy(screen => screen.Bounds.Left).ThenBy(screen => screen.Bounds.Top).ToArray();
        }

        internal IEnumerable<WallpaperTarget> Targets(bool saver)
        {
            if (screens.Length == 0) yield break;
            var shared = Options.Find(Options.SharedItem) ?? WallpaperLibrary.Ridge;
            if (Options.Layout == WallpaperLayout.Span)
            {
                yield return new WallpaperTarget("span", Forms.SystemInformation.VirtualScreen, shared, true);
                yield break;
            }
            bool audioDisplay = true;
            foreach (var screen in screens)
            {
                var item = Options.Layout == WallpaperLayout.PerDisplay ? Options.ForDisplay(screen.DeviceName) : shared;
                // A newly connected display keeps its Windows wallpaper until it is assigned.
                if (saver && item == null) item = shared;
                if (Options.Layout == WallpaperLayout.Duplicate && item != null && item.Kind == WallpaperKind.Program && !audioDisplay)
                    continue;
                if (item == null) continue;
                yield return new WallpaperTarget(screen.DeviceName, screen.Bounds, item, audioDisplay);
                audioDisplay = false;
            }
        }

        internal void Retry()
        {
            foreach (var slot in slots.Values)
            {
                if (slot.Failure == null) continue;
                slot.Requested = null;
                slot.Failure = null;
                if (slot.WatchKey != null) watchdog.Reset(slot.WatchKey);
            }
            nextLayer = 0;
        }

        internal void Approve(WallpaperItem item, string fingerprint) { approvedPrograms[item.Id] = fingerprint; }
        internal void Forget(WallpaperItem item) { approvedPrograms.Remove(item.Id); }

        internal void Tick()
        {
            if (disposed) return;
            if (!Options.Enabled)
            {
                Clear();
                Status = "Windows background";
                return;
            }
            var plan = Targets(false).ToList();
            if (plan.Count == 0)
            {
                Clear();
                Status = "Choose a wallpaper for a connected display.";
                return;
            }
            if (layer == null || !layer.Alive)
            {
                Clear();
                layer = null;
                if (watch.ElapsedMilliseconds >= nextLayer)
                {
                    nextLayer = watch.ElapsedMilliseconds + 2500;
                    layer = DesktopLayer.Find();
                }
                if (layer == null)
                {
                    Status = "Waiting for the Windows desktop.";
                    return;
                }
            }
            foreach (string key in slots.Keys.Where(id => !plan.Any(x => x.Display == id)).ToArray())
            {
                Slot removed = slots[key];
                if (removed.WatchKey != null) watchdog.Reset(removed.WatchKey);
                removed.Dispose();
                slots.Remove(key);
                pauses.Remove(key);
            }
            foreground = new WallpaperForeground(Options.PauseApps);
            string global = Paused ? "paused by you" : locked ? "Windows is locked" :
                WallpaperForeground.Remote ? "remote session" : Options.PauseOnBattery &&
                Forms.SystemInformation.PowerStatus.PowerLineStatus == Forms.PowerLineStatus.Offline ? "on battery power" : null;
            string reason = null, failure = null;
            int playing = 0, waiting = 0, pausedSurfaces = 0;
            foreach (var part in plan)
            {
                Slot slot;
                if (!slots.TryGetValue(part.Display, out slot))
                    slots.Add(part.Display, slot = new Slot());
                string pause = global ?? PauseFor(part);
                if (pause == null) pauses.Remove(part.Display);
                else pauses[part.Display] = pause;
                try
                {
                    UpdateSlot(slot, part, pause != null, part.Audio && (!Options.MuteWhileWorking || !foreground.OtherApp) ? Options.Volume : 0);
                }
                catch (System.ComponentModel.Win32Exception error)
                {
                    FailSlot(slot, slot.WatchKey ?? WatchKey(part), error.Message);
                }
                catch (InvalidOperationException error)
                {
                    FailSlot(slot, slot.WatchKey ?? WatchKey(part), error.Message);
                }
                if (slot.Player != null)
                {
                    if (pause == null || slot.Player.View.Item.Kind == WallpaperKind.Picture) playing++;
                    else
                    {
                        pausedSurfaces++;
                        if (reason == null) reason = pause;
                    }
                }
                if (slot.Incoming != null) waiting++;
                if (failure == null && slot.Failure != null) failure = part.Item.Name + ": " + slot.Failure;
            }
            pointer.IsEnabled = playing > 0 && slots.Values.Any(x => x.Player != null &&
                (x.Player.View.Item.Interactive || x.Player.View.Item.ShareReadings));
            Status = failure ?? (waiting != 0 ? "Applying wallpaper…" :
                playing > 0 ? "Playing on " + playing + (playing == 1 ? " surface" : " surfaces") +
                    (pausedSurfaces != 0 ? " · " + pausedSurfaces + " paused" : "") :
                reason != null ? "Applied · paused: " + reason : "Waiting for the wallpaper surface.");
        }

        private string PauseFor(WallpaperTarget target)
        {
            if (!target.Bounds.IntersectsWith(foreground.DisplayBounds)) return null;
            if (foreground.ListedApp) return "application rule";
            if (Options.PauseFullscreen && foreground.Fullscreen) return "fullscreen app";
            if (Options.PauseMaximized && foreground.Maximized) return "maximized app";
            return null;
        }

        private void UpdateSlot(Slot slot, WallpaperTarget target, bool paused, int volume)
        {
            string key = WatchKey(target);
            if (!String.Equals(slot.WatchKey, key, StringComparison.OrdinalIgnoreCase))
            {
                if (slot.WatchKey != null) watchdog.Reset(slot.WatchKey);
                slot.WatchKey = key;
                slot.Failure = null;
            }

            bool attempt = true;
            if (slot.Player != null && (!slot.Player.Alive || slot.Player.View.Error != null))
            {
                string message = slot.Player.View.Error ?? "The wallpaper stopped playing.";
                slot.Player.Dispose();
                slot.Player = null;
                FailSlot(slot, key, message);
                attempt = false;
            }

            if (attempt && watchdog.Failed(key) && slot.Requested == null)
            {
                if (watchdog.CanRetry(key, watch.ElapsedMilliseconds, paused))
                {
                    watchdog.ConsumeRetry(key);
                    slot.Failure = null;
                }
                else attempt = false;
            }

            if (attempt)
            {
                if (slot.Incoming != null && !slot.Incoming.Alive)
                {
                    string message = slot.Incoming.View.Error ?? "The wallpaper stopped playing.";
                    FailSlot(slot, key, message);
                }
                if (slot.Failure == null)
                {
                    if (slot.Requested != target.Item.Id)
                    {
                        CloseIncoming(slot);
                        slot.Failure = null;
                        if (slot.Player == null || slot.Player.View.Item.Id != target.Item.Id)
                        {
                            slot.Requested = target.Item.Id;
                            string approval;
                            approvedPrograms.TryGetValue(target.Item.Id, out approval);
                            var view = new WallpaperView(target.Item, Options.Fit, target.Bounds.Width, approval);
                            try { slot.Incoming = new DesktopSurface(layer, view, target.Bounds); }
                            catch { view.Dispose(); throw; }
                            slot.Started = watch.ElapsedMilliseconds;
                            view.Open();
                        }
                        slot.Requested = target.Item.Id;
                    }
                    if (slot.Incoming != null)
                    {
                        var view = slot.Incoming.View;
                        if (view.Error != null || (!view.Ready && watch.ElapsedMilliseconds - slot.Started >= 20000))
                        {
                            string message = view.Error ?? "This wallpaper took too long to load.";
                            FailSlot(slot, key, message);
                        }
                        else if (view.Ready)
                        {
                            slot.Incoming.Show(target.Bounds);
                            if (slot.Player != null) slot.Player.Dispose();
                            slot.Player = slot.Incoming;
                            slot.Incoming = null;
                            watchdog.Reset(key);
                        }
                    }
                }
            }
            if (slot.Player == null) return;
            slot.Player.Resize(target.Bounds);
            slot.Player.View.SetFit(Options.Fit);
            slot.Player.View.Playback(paused, volume);
        }

        private static string WatchKey(WallpaperTarget target)
        {
            return target.Display + "|" + target.Item.Id;
        }

        // One failure schedules a single retry after WallpaperWatchdog.RetryDelayMs;
        // a second failure for the same target stops there and keeps the message.
        private void FailSlot(Slot slot, string key, string message)
        {
            CloseIncoming(slot);
            slot.Failure = message;
            slot.Requested = null;
            watchdog.Fail(key, message, watch.ElapsedMilliseconds);
        }

        private static void CloseIncoming(Slot slot)
        {
            if (slot.Incoming == null) return;
            slot.Incoming.Dispose();
            slot.Incoming = null;
        }

        private void Pointer(object sender, EventArgs e)
        {
            var point = Forms.Cursor.Position;
            bool desktop = DesktopLayer.GetShellWindow() == CurrentForeground();
            bool down = (Forms.Control.MouseButtons & Forms.MouseButtons.Left) != 0;
            float level = slots.Values.Any(x => x.Player != null && x.Player.View.Item.ShareReadings) ? audio.Peak() : 0;
            foreach (var target in Targets(false))
            {
                Slot slot;
                if (!slots.TryGetValue(target.Display, out slot) || slot.Player == null) continue;
                var view = slot.Player.View;
                if (view.Item.ShareReadings) view.Readings(data, level);
                if (!desktop || !view.Item.Interactive || !target.Bounds.Contains(point)) continue;
                view.Pointer((point.X - target.Bounds.Left) / (double)target.Bounds.Width,
                    (point.Y - target.Bounds.Top) / (double)target.Bounds.Height, down);
            }
        }

        internal bool Seek(int percent)
        {
            bool changed = false;
            foreach (var slot in slots.Values) if (slot.Player != null) changed |= slot.Player.View.Seek(percent);
            return changed;
        }

        internal Task Capture(string display, string path)
        {
            Slot slot;
            if (!slots.TryGetValue(display, out slot) || slot.Player == null)
                slot = slots.Values.FirstOrDefault(x => x.Player != null);
            if (slot == null) throw new InvalidOperationException("There is no wallpaper to capture.");
            return slot.Player.View.Capture(path);
        }

        private void SessionChanged(object sender, SessionSwitchEventArgs e)
        {
            if (disposed || dispatcher.HasShutdownStarted) return;
            if (e.Reason == SessionSwitchReason.SessionLock || e.Reason == SessionSwitchReason.SessionUnlock)
                dispatcher.BeginInvoke(new Action(delegate { locked = e.Reason == SessionSwitchReason.SessionLock; Tick(); }));
        }

        private void Clear()
        {
            pointer.Stop();
            foreach (var slot in slots.Values) slot.Dispose();
            slots.Clear();
            pauses.Clear();
            watchdog.Clear();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            SystemEvents.SessionSwitch -= SessionChanged;
            Clear();
            audio.Dispose();
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetForegroundWindow")]
        private static extern IntPtr CurrentForeground();
    }

    internal sealed class WallpaperTarget
    {
        internal readonly string Display;
        internal readonly Rectangle Bounds;
        internal readonly WallpaperItem Item;
        internal readonly bool Audio;

        internal WallpaperTarget(string display, Rectangle bounds, WallpaperItem item, bool audio)
        {
            Display = display;
            Bounds = bounds;
            Item = item;
            Audio = audio;
        }
    }
}
