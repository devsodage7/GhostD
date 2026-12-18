using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Serialization;

namespace GhostD
{
    internal static class WallpaperTests
    {
        private static string root;

        private static void Check(bool condition, string requirement)
        {
            if (!condition) throw new InvalidOperationException(requirement);
            Console.WriteLine("PASS: " + requirement);
        }

        private static string NewId() { return Guid.NewGuid().ToString("N"); }

        private static string NewFile(string name)
        {
            string path = Path.Combine(root, Guid.NewGuid().ToString("N") + "-" + name);
            File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
            return path;
        }

        private static WallpaperItem Picture(string name, bool exists)
        {
            string path = Path.Combine(root, Guid.NewGuid().ToString("N") + "-" + name + ".png");
            if (exists) File.WriteAllBytes(path, new byte[] { 1 });
            return new WallpaperItem { Id = NewId(), Name = name, Source = path, Kind = WallpaperKind.Picture };
        }

        private static bool Available(WallpaperItem item)
        {
            return item != null && item.Kind != WallpaperKind.Program &&
                (item.Kind == WallpaperKind.Link || File.Exists(item.Source));
        }

        private static WallpaperOptions Reload(WallpaperOptions options)
        {
            string path = Path.Combine(root, Guid.NewGuid().ToString("N") + ".xml");
            options.Save(path);
            return WallpaperOptions.Load(path);
        }

        private static WallpaperItem Find(WallpaperOptions options, string id)
        {
            return options.Find(id);
        }

        private static string RotateOnce(WallpaperOptions options, WallpaperRotationClock clock, string slot, DateTime now, bool paused)
        {
            var playlist = options.PlaylistFor(slot);
            if (playlist == null || playlist.Minutes <= 0 || playlist.Items == null || playlist.Items.Count == 0)
            {
                clock.Forget(slot);
                return null;
            }
            if (!clock.Due(slot, now, playlist.Minutes, paused)) return null;
            var assignment = options.Displays.Find(x => String.Equals(x.Display, slot, StringComparison.OrdinalIgnoreCase));
            string current = options.Layout == WallpaperLayout.PerDisplay ? (assignment == null ? null : assignment.Item) : options.SharedItem;
            string next = WallpaperPlaylists.Next(playlist, current, delegate(string id) { return Available(Find(options, id)); });
            if (String.IsNullOrEmpty(next) || String.Equals(next, current, StringComparison.Ordinal)) return null;
            var item = Find(options, next);
            if (!Available(item)) return null;
            options.Assign(slot, item);
            return next;
        }

        private static void PlaylistOrderAndWrap()
        {
            var playlist = new WallpaperPlaylist
            {
                Display = "slot", Minutes = 5,
                Items = new List<string> { "a", "b", "c", "b", null, "d" }
            };
            var order = WallpaperPlaylists.Order(playlist);
            Check(order.Count == 4 && order[0] == "a" && order[1] == "b" && order[2] == "c" && order[3] == "d",
                "playlist order keeps insertion order and drops null and duplicate ids");
            Func<string, bool> all = delegate(string id) { return true; };
            Check(WallpaperPlaylists.Next(playlist, "a", all) == "b", "playlist advances to the next item");
            Check(WallpaperPlaylists.Next(playlist, "c", all) == "d", "playlist walks the full queue");
            Check(WallpaperPlaylists.Next(playlist, "d", all) == "a", "playlist wraps from the last item to the first");
            Check(WallpaperPlaylists.Next(playlist, null, all) == "a", "an unassigned slot starts at the first item");
            Check(WallpaperPlaylists.Next(playlist, "missing", all) == "a", "an unknown current item starts at the first item");
            Check(WallpaperPlaylists.Next(new WallpaperPlaylist(), "a", all) == null, "an empty playlist yields no next item");
            Check(WallpaperPlaylists.Order(null).Count == 0 && WallpaperPlaylists.Next(null, "a", all) == null,
                "missing playlist helpers return safely");
        }

        private static void DeterministicShuffle()
        {
            var playlist = new WallpaperPlaylist
            {
                Display = "slot", Minutes = 5, Shuffle = true, Seed = 20261218,
                Items = new List<string> { "a", "b", "c", "d", "e", "f", "g", "h" }
            };
            var first = WallpaperPlaylists.Order(playlist);
            var second = WallpaperPlaylists.Order(playlist);
            Check(first.SequenceEqual(second), "seeded shuffle repeats the same order");
            Check(first.Count == playlist.Items.Count && playlist.Items.All(first.Contains),
                "shuffle keeps every item once");
            Check(!first.SequenceEqual(playlist.Items), "shuffle changes the insertion order for this seed");

            playlist.Seed = 777;
            var other = WallpaperPlaylists.Order(playlist);
            Check(other.Count == first.Count && !other.SequenceEqual(first), "a different seed changes the shuffled order");

            playlist.Shuffle = false;
            Check(WallpaperPlaylists.Order(playlist).SequenceEqual(playlist.Items),
                "shuffle off ignores the seed and keeps insertion order");
        }

        private static void RotationClockAndPause()
        {
            var clock = new WallpaperRotationClock();
            var start = new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc);
            Check(!clock.Due("A", start, 5, false), "first look at a slot schedules its interval without advancing");
            Check(!clock.Due("A", start.AddMinutes(4).AddSeconds(59), 5, false), "slot is not due before its interval");
            Check(clock.Due("A", start.AddMinutes(5), 5, false), "slot is due after five minutes");
            Check(!clock.Due("A", start.AddMinutes(5).AddSeconds(1), 5, false), "slot reschedules after advancing");
            Check(clock.Due("A", start.AddMinutes(10), 5, false), "slot advances again on the next interval");

            var pausedClock = new WallpaperRotationClock();
            Check(!pausedClock.Due("B", start, 5, true), "paused slot does not advance");
            Check(!pausedClock.Due("B", start.AddMinutes(5), 5, true), "due while paused does not rotate and skips ahead");
            Check(!pausedClock.Due("B", start.AddMinutes(6), 5, false), "resuming before the next interval stays put");
            Check(pausedClock.Due("B", start.AddMinutes(10), 5, false), "paused slot resumes on a full interval");

            var independent = new WallpaperRotationClock();
            Check(!independent.Due("A", start, 5, false) && !independent.Due("B", start, 10, false),
                "two slots schedule independently");
            Check(independent.Due("A", start.AddMinutes(5), 5, false) &&
                !independent.Due("B", start.AddMinutes(5), 10, false),
                "one due slot advances without moving its neighbour");
            Check(independent.Due("B", start.AddMinutes(10), 10, false),
                "the neighbouring slot keeps its own due time");
            independent.Forget("A");
            Check(!independent.Due("A", start.AddMinutes(30), 5, false), "forget restarts a slot clock without advancing");
            independent.Reset();
            Check(!independent.Due("B", start.AddMinutes(2), 5, false), "reset restarts an existing slot clock");
            Check(independent.Due("B", start.AddMinutes(7), 5, false), "a forgotten slot becomes due on its new schedule");
            Check(!independent.Due("A", start, 0, false) && !independent.Due(null, start, 5, false),
                "disabled intervals and empty slots never advance");
        }

        private static void PerDisplayIndependence()
        {
            var a = Picture("A", true);
            var b = Picture("B", true);
            var c = Picture("C", true);
            var d = Picture("D", true);
            var options = new WallpaperOptions
            {
                Enabled = true, SharedItem = a.Id, Layout = WallpaperLayout.PerDisplay, RotateMinutes = 15
            };
            options.Library.AddRange(new[] { a, b, c, d });
            options.Displays.Add(new WallpaperAssignment { Display = "\\\\.\\DISPLAY1", Item = a.Id });
            options.Displays.Add(new WallpaperAssignment { Display = "\\\\.\\DISPLAY2", Item = b.Id });
            options.Playlists.Add(new WallpaperPlaylist
            {
                Display = "\\\\.\\DISPLAY1", Minutes = 5, Seed = 11,
                Items = new List<string> { a.Id, b.Id, c.Id }
            });
            options.Playlists.Add(new WallpaperPlaylist
            {
                Display = "\\\\.\\DISPLAY2", Minutes = 10, Seed = 11,
                Items = new List<string> { b.Id, d.Id, c.Id }
            });
            var loaded = Reload(options);
            Check(loaded.PlaylistFor("\\\\.\\DISPLAY1").Minutes == 5 && loaded.PlaylistFor("\\\\.\\DISPLAY2").Minutes == 10 &&
                loaded.Find(loaded.ForDisplay("\\\\.\\DISPLAY1").Id).Name == "A" &&
                loaded.Find(loaded.ForDisplay("\\\\.\\DISPLAY2").Id).Name == "B",
                "per-display playlists and assignments survive XML round-trip");

            var clock = new WallpaperRotationClock();
            var t0 = new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc);
            Check(RotateOnce(loaded, clock, "\\\\.\\DISPLAY1", t0, false) == null &&
                RotateOnce(loaded, clock, "\\\\.\\DISPLAY2", t0, false) == null,
                "both displays schedule their own interval without changing the current wallpaper");
            string first = RotateOnce(loaded, clock, "\\\\.\\DISPLAY1", t0.AddMinutes(5), false);
            Check(first == b.Id, "display 1 advances after its five minute interval");
            Check(loaded.ForDisplay("\\\\.\\DISPLAY2").Id == b.Id, "display 2 is unchanged while its interval is still running");
            string second = RotateOnce(loaded, clock, "\\\\.\\DISPLAY2", t0.AddMinutes(6), false);
            Check(second == null && loaded.ForDisplay("\\\\.\\DISPLAY2").Id == b.Id, "display 2 does not advance early");
            Check(RotateOnce(loaded, clock, "\\\\.\\DISPLAY1", t0.AddMinutes(10), false) == c.Id &&
                loaded.ForDisplay("\\\\.\\DISPLAY1").Id == c.Id, "display 1 advances again independently");
            Check(RotateOnce(loaded, clock, "\\\\.\\DISPLAY2", t0.AddMinutes(10), false) == d.Id &&
                loaded.ForDisplay("\\\\.\\DISPLAY2").Id == d.Id, "display 2 advances at its own ten minute boundary");
            Check(loaded.ForDisplay("\\\\.\\DISPLAY1").Id == c.Id, "display 1 stays on its pick when display 2 advances");

            var shared = new WallpaperOptions
            {
                Enabled = true, SharedItem = a.Id, Layout = WallpaperLayout.Duplicate
            };
            shared.Library.AddRange(new[] { a, b });
            shared.Playlists.Add(new WallpaperPlaylist { Display = "shared", Minutes = 5, Items = new List<string> { a.Id, b.Id } });
            var sharedLoaded = Reload(shared);
            var sharedClock = new WallpaperRotationClock();
            Check(RotateOnce(sharedLoaded, sharedClock, "shared", t0, false) == null &&
                RotateOnce(sharedLoaded, sharedClock, "shared", t0.AddMinutes(5), false) == b.Id &&
                sharedLoaded.SharedItem == b.Id,
                "duplicate layout advances one shared assignment across displays");

            var span = new WallpaperOptions { Enabled = true, SharedItem = a.Id, Layout = WallpaperLayout.Span };
            span.Library.AddRange(new[] { a, b });
            span.Playlists.Add(new WallpaperPlaylist { Display = WallpaperPlaylists.SpanSlot, Minutes = 5, Items = new List<string> { a.Id, b.Id } });
            var spanLoaded = Reload(span);
            var spanClock = new WallpaperRotationClock();
            Check(RotateOnce(spanLoaded, spanClock, WallpaperPlaylists.SpanSlot, t0, false) == null &&
                RotateOnce(spanLoaded, spanClock, WallpaperPlaylists.SpanSlot, t0.AddMinutes(5), false) == b.Id,
                "span layout keeps a single playlist that advances the shared item");
        }

        private static void MissingFileSkipAndPause()
        {
            var one = Picture("One", true);
            var gone = Picture("Gone", false);
            var three = Picture("Three", true);
            var four = Picture("Four", true);
            var options = new WallpaperOptions
            {
                Enabled = true, SharedItem = one.Id, Layout = WallpaperLayout.PerDisplay
            };
            options.Library.AddRange(new[] { one, gone, three, four });
            options.Displays.Add(new WallpaperAssignment { Display = "D1", Item = one.Id });
            options.Playlists.Add(new WallpaperPlaylist
            {
                Display = "D1", Minutes = 5,
                Items = new List<string> { one.Id, gone.Id, three.Id }
            });
            var loaded = Reload(options);
            var clock = new WallpaperRotationClock();
            var t0 = new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc);
            Check(Available(Find(loaded, one.Id)) && !Available(Find(loaded, gone.Id)) && Available(Find(loaded, three.Id)),
                "missing wallpaper files are detected while the library entry stays");
            RotateOnce(loaded, clock, "D1", t0, false);
            Check(RotateOnce(loaded, clock, "D1", t0.AddMinutes(5), false) == three.Id,
                "rotation skips a playlist item whose file is missing");
            Check(loaded.ForDisplay("D1").Id == three.Id, "the skipped slot lands on the next available item");
            Check(RotateOnce(loaded, clock, "D1", t0.AddMinutes(10), false) == one.Id,
                "rotation wraps past the end of the available items");

            var onlyOne = new WallpaperOptions
            {
                Enabled = true, SharedItem = one.Id, Layout = WallpaperLayout.PerDisplay
            };
            onlyOne.Library.Add(one);
            onlyOne.Library.Add(gone);
            onlyOne.Displays.Add(new WallpaperAssignment { Display = "D1", Item = one.Id });
            onlyOne.Playlists.Add(new WallpaperPlaylist
            {
                Display = "D1", Minutes = 5,
                Items = new List<string> { one.Id, gone.Id }
            });
            var onlyLoaded = Reload(onlyOne);
            var onlyClock = new WallpaperRotationClock();
            RotateOnce(onlyLoaded, onlyClock, "D1", t0, false);
            Check(RotateOnce(onlyLoaded, onlyClock, "D1", t0.AddMinutes(5), false) == null &&
                onlyLoaded.ForDisplay("D1").Id == one.Id,
                "a slot whose only remaining item is playing stays put instead of reloading itself");

            var allGone = new WallpaperOptions { Enabled = true, SharedItem = gone.Id, Layout = WallpaperLayout.PerDisplay };
            allGone.Library.Add(gone);
            allGone.Displays.Add(new WallpaperAssignment { Display = "D1", Item = gone.Id });
            allGone.Playlists.Add(new WallpaperPlaylist { Display = "D1", Minutes = 5, Items = new List<string> { gone.Id } });
            var allLoaded = Reload(allGone);
            var allClock = new WallpaperRotationClock();
            RotateOnce(allLoaded, allClock, "D1", t0, false);
            Check(RotateOnce(allLoaded, allClock, "D1", t0.AddMinutes(5), false) == null &&
                allLoaded.ForDisplay("D1").Id == gone.Id,
                "no available item leaves the slot assignment untouched");

            var pausedOptions = new WallpaperOptions { Enabled = true, SharedItem = one.Id, Layout = WallpaperLayout.PerDisplay };
            pausedOptions.Library.AddRange(new[] { one, three, four });
            pausedOptions.Displays.Add(new WallpaperAssignment { Display = "D1", Item = one.Id });
            pausedOptions.Playlists.Add(new WallpaperPlaylist
            {
                Display = "D1", Minutes = 5,
                Items = new List<string> { one.Id, three.Id, four.Id }
            });
            var pausedLoaded = Reload(pausedOptions);
            var pausedClock = new WallpaperRotationClock();
            Check(RotateOnce(pausedLoaded, pausedClock, "D1", t0, false) == null, "slot starts its schedule");
            Check(RotateOnce(pausedLoaded, pausedClock, "D1", t0.AddMinutes(5), true) == null &&
                pausedLoaded.ForDisplay("D1").Id == one.Id,
                "paused rotation does not change the wallpaper");
            Check(RotateOnce(pausedLoaded, pausedClock, "D1", t0.AddMinutes(8), false) == null &&
                pausedLoaded.ForDisplay("D1").Id == one.Id,
                "unpausing mid-interval does not immediately advance");
            Check(RotateOnce(pausedLoaded, pausedClock, "D1", t0.AddMinutes(10), false) == three.Id,
                "rotation resumes on the next full interval after unpausing");
        }

        private static void LegacyAndKinds()
        {
            string image = NewFile("legacy.png");
            string gif = NewFile("anim.gif");
            string video = NewFile("clip.mp4");
            string web = NewFile("page.html");
            string frag = NewFile("shader.frag");
            string exe = NewFile("app.exe");
            string idImage = NewId();
            string idGif = NewId();
            string idVideo = NewId();
            string idWeb = NewId();
            string idFrag = NewId();
            string idExe = NewId();
            string legacy =
                "<?xml version=\"1.0\"?>\r\n" +
                "<WallpaperOptions xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\" " +
                "Enabled=\"true\" SharedItem=\"" + idImage + "\" Layout=\"PerDisplay\" Fit=\"Fit\" Volume=\"42\" " +
                "PauseFullscreen=\"true\" PauseMaximized=\"true\" PauseOnBattery=\"false\" MuteWhileWorking=\"true\" " +
                "RotateMinutes=\"15\" SaverMinutes=\"5\" PauseApps=\"code.exe\">" +
                "<Library>" +
                "<Wallpaper Id=\"" + idImage + "\" Name=\"Still\" Source=\"" + Escape(image) + "\" Kind=\"Picture\" Favourite=\"true\" ShareReadings=\"false\" Interactive=\"false\" />" +
                "<Wallpaper Id=\"" + idGif + "\" Name=\"Loop\" Source=\"" + Escape(gif) + "\" Kind=\"Gif\" Favourite=\"false\" ShareReadings=\"false\" Interactive=\"false\" />" +
                "<Wallpaper Id=\"" + idVideo + "\" Name=\"Clip\" Source=\"" + Escape(video) + "\" Kind=\"Video\" Favourite=\"false\" ShareReadings=\"false\" Interactive=\"false\" />" +
                "<Wallpaper Id=\"" + idWeb + "\" Name=\"Site\" Source=\"" + Escape(web) + "\" Kind=\"Web\" Favourite=\"false\" ShareReadings=\"false\" Interactive=\"true\" />" +
                "<Wallpaper Id=\"" + idFrag + "\" Name=\"Shader\" Source=\"" + Escape(frag) + "\" Kind=\"Shader\" Favourite=\"false\" ShareReadings=\"false\" Interactive=\"false\" />" +
                "<Wallpaper Id=\"" + idExe + "\" Name=\"App\" Source=\"" + Escape(exe) + "\" Kind=\"Program\" Favourite=\"false\" ShareReadings=\"false\" Interactive=\"false\" />" +
                "</Library>" +
                "<Displays><Display Display=\"\\\\.\\DISPLAY1\" Item=\"" + idImage + "\" /></Displays>" +
                "</WallpaperOptions>";
            string path = Path.Combine(root, "legacy-wallpapers.xml");
            File.WriteAllText(path, legacy);
            var loaded = WallpaperOptions.Load(path);
            Check(loaded.Enabled && loaded.Layout == WallpaperLayout.PerDisplay && loaded.Fit == WallpaperFit.Fit &&
                loaded.Volume == 42 && loaded.PauseFullscreen && loaded.PauseMaximized && !loaded.PauseOnBattery &&
                loaded.MuteWhileWorking && loaded.RotateMinutes == 15 && loaded.SaverMinutes == 5 && loaded.PauseApps == "code.exe",
                "old wallpapers.xml loads all existing option fields unchanged");
            Check(loaded.SharedItem == idImage && loaded.ForDisplay("\\\\.\\DISPLAY1").Id == idImage &&
                loaded.Library.Count == 6 && loaded.Playlists.Count == 0 && !loaded.HasPlaylistRotation(),
                "old wallpapers.xml keeps its library, per-display pick, global rotation and no playlists");
            Check(loaded.Find(idImage).Kind == WallpaperKind.Picture && loaded.Find(idGif).Kind == WallpaperKind.Gif &&
                loaded.Find(idVideo).Kind == WallpaperKind.Video && loaded.Find(idWeb).Kind == WallpaperKind.Web &&
                loaded.Find(idFrag).Kind == WallpaperKind.Shader && loaded.Find(idExe).Kind == WallpaperKind.Program,
                "existing wallpaper kinds are preserved without new kinds");
            var saved = Reload(loaded);
            Check(saved.RotateMinutes == 15 && saved.SaverMinutes == 5 && saved.Library.Count == 6 &&
                saved.Playlists.Count == 0 && saved.Find(idWeb).Interactive && saved.Find(idImage).Favourite,
                "legacy profile round-trips through the new schema without losing settings");

            var link = new WallpaperItem { Id = NewId(), Name = "Example", Source = "https://example.com/wall", Kind = WallpaperKind.Link };
            Check(WallpaperLibrary.ValidItem(link), "HTTPS link wallpaper stays a valid existing kind");
            var http = new WallpaperItem { Id = NewId(), Name = "Bad", Source = "http://example.com/wall", Kind = WallpaperKind.Link };
            Check(!WallpaperLibrary.ValidItem(http), "non-HTTPS link wallpapers remain rejected");
            Check(WallpaperLibrary.Ridge.Kind == WallpaperKind.Scene &&
                new WallpaperOptions().Find(WallpaperLibrary.Ridge.Id).Kind == WallpaperKind.Scene &&
                !WallpaperLibrary.ValidItem(WallpaperLibrary.Ridge),
                "built-in scene stays virtual and available without becoming a library entry");

            var playlist = new WallpaperPlaylist { Display = "D1", Minutes = 5, Items = new List<string> { idImage } };
            var withPlaylist = new WallpaperOptions { SharedItem = idImage, Layout = WallpaperLayout.PerDisplay };
            withPlaylist.Library.Add(loaded.Find(idImage));
            withPlaylist.Playlists.Add(playlist);
            Check(Reload(withPlaylist).HasPlaylistRotation(), "a timed playlist reports playlist rotation enabled");
            playlist.Minutes = 0;
            Check(!Reload(withPlaylist).HasPlaylistRotation(), "a paused playlist is not reported as rotating");
        }

        private static string Escape(string value)
        {
            return value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        }

        private static void MalformedXmlAndLimits()
        {
            ExpectFailure("<!DOCTYPE WallpaperOptions [<!ENTITY x SYSTEM \"file:///blocked\">]><WallpaperOptions />",
                "XML DTD and external entities are rejected");
            ExpectFailure("<WallpaperOptions><Library>", "broken XML fails safely as a catchable error");
            ExpectFailure("<WallpaperOptions><Library><Wallpaper></Library></WallpaperOptions>",
                "misnested XML fails safely as a catchable error");

            var tooManyItems = new WallpaperOptions();
            for (int i = 0; i < 121; ++i)
            {
                string path = NewFile("many" + i + ".png");
                tooManyItems.Library.Add(new WallpaperItem { Id = NewId(), Name = "Item " + i, Source = path, Kind = WallpaperKind.Picture });
            }
            ExpectInvalid("more than 120 wallpapers", tooManyItems, "library limit of 120 items is enforced on load");

            var tooManyDisplays = new WallpaperOptions();
            var item = Picture("One", true);
            tooManyDisplays.Library.Add(item);
            for (int i = 0; i < 33; ++i)
                tooManyDisplays.Displays.Add(new WallpaperAssignment { Display = "DISPLAY" + i, Item = item.Id });
            ExpectInvalid("more than 32 displays", tooManyDisplays, "display assignment limit of 32 is enforced on load");

            var tooManyPlaylists = new WallpaperOptions();
            tooManyPlaylists.Library.Add(item);
            for (int i = 0; i < 17; ++i)
                tooManyPlaylists.Playlists.Add(new WallpaperPlaylist { Display = "D" + i, Minutes = 5, Items = new List<string> { item.Id } });
            ExpectInvalid("more than 16 playlists", tooManyPlaylists, "playlist limit of 16 displays is enforced on load");

            var ids = new List<string>();
            var extra = new List<WallpaperItem>();
            for (int i = 0; i < 40; ++i)
            {
                var extraItem = Picture("Extra " + i, true);
                extra.Add(extraItem);
                ids.Add(extraItem.Id);
            }
            var messy = new WallpaperOptions
            {
                Enabled = true, SharedItem = "missing-id", Layout = WallpaperLayout.PerDisplay, Fit = WallpaperFit.Fill,
                Volume = 500, RotateMinutes = -20, SaverMinutes = 999, PauseApps = "ok.exe; bad|name; ok.exe; " + new string('x', 90)
            };
            messy.Library.Add(null);
            messy.Library.Add(new WallpaperItem { Id = "bad", Name = "Bad", Source = "relative.png", Kind = WallpaperKind.Picture });
            messy.Library.Add(extra[0]);
            messy.Library.AddRange(extra);
            messy.Library.Add(WallpaperLibrary.Ridge);
            messy.Displays.Add(null);
            messy.Displays.Add(new WallpaperAssignment { Display = "", Item = extra[0].Id });
            messy.Displays.Add(new WallpaperAssignment { Display = "D1", Item = extra[0].Id });
            messy.Displays.Add(new WallpaperAssignment { Display = "d1", Item = extra[1].Id });
            messy.Displays.Add(new WallpaperAssignment { Display = "D2", Item = "unknown" });
            messy.Playlists.Add(null);
            messy.Playlists.Add(new WallpaperPlaylist { Display = "", Minutes = 5, Items = new List<string> { extra[0].Id } });
            messy.Playlists.Add(new WallpaperPlaylist
            {
                Display = "D1", Minutes = -50, Shuffle = true, Seed = 9,
                Items = new List<string> { null, "unknown", WallpaperLibrary.Ridge.Id, extra[0].Id, extra[0].Id }
            });
            messy.Playlists.Add(new WallpaperPlaylist
            {
                Display = "d1", Minutes = 5000, Items = new List<string> { extra[1].Id }
            });
            messy.Playlists.Add(new WallpaperPlaylist
            {
                Display = "D3", Minutes = 5000, Items = new List<string> { extra[1].Id }
            });
            messy.Playlists.Add(messy.Playlists[messy.Playlists.Count - 1]);
            var bigPlaylist = new WallpaperPlaylist { Display = "D4", Minutes = 5 };
            bigPlaylist.Items.AddRange(ids);
            messy.Playlists.Add(bigPlaylist);

            var cleaned = Reload(messy);
            Check(cleaned.SharedItem == WallpaperLibrary.Ridge.Id && cleaned.Layout == WallpaperLayout.PerDisplay &&
                cleaned.Fit == WallpaperFit.Fill && cleaned.Volume == 100 && cleaned.RotateMinutes == 0 &&
                cleaned.SaverMinutes == 120 && cleaned.PauseApps == "ok.exe",
                "corrupt option fields clamp or fall back without throwing");
            Check(cleaned.Library.Count == 40 && cleaned.Library.All(x => x != null && x.Id != "bad" && x.Name != "Ridge"),
                "invalid, duplicate and built-in library entries are dropped");
            Check(cleaned.Displays.Count == 1 && cleaned.Displays[0].Display == "D1" && cleaned.Displays[0].Item == extra[0].Id,
                "duplicate, empty and unknown display assignments are dropped");
            Check(cleaned.Playlists.Count == 3 && cleaned.PlaylistFor("D1") != null && cleaned.PlaylistFor("D2") == null &&
                cleaned.PlaylistFor("D3") != null && cleaned.PlaylistFor("D4") != null,
                "duplicate, null and empty-slot playlists are cleaned up");
            var d1 = cleaned.PlaylistFor("D1");
            Check(d1.Items.Count == 1 && d1.Items[0] == extra[0].Id && d1.Minutes == 0 && d1.Shuffle,
                "playlist keeps only valid library ids and clamps negative minutes");
            Check(cleaned.PlaylistFor("D3").Minutes == 1440, "playlist minutes clamp to one day");
            Check(cleaned.PlaylistFor("D4").Items.Count == WallpaperPlaylists.MaxItems,
                "playlist items are capped at 32 in order");
            Check(cleaned.PlaylistFor("D4").Items[0] == ids[0] && cleaned.PlaylistFor("D4").Items[31] == ids[31],
                "playlist cap keeps the first 32 ordered items");
        }

        private static void ExpectFailure(string xml, string requirement)
        {
            string path = Path.Combine(root, Guid.NewGuid().ToString("N") + ".xml");
            File.WriteAllText(path, xml);
            bool failed = false;
            try { WallpaperOptions.Load(path); }
            catch (Exception) { failed = true; }
            Check(failed, requirement);
        }

        private static void ExpectInvalid(string name, WallpaperOptions options, string requirement)
        {
            string path = Path.Combine(root, Guid.NewGuid().ToString("N") + ".xml");
            options.Save(path);
            bool failed = false;
            try { WallpaperOptions.Load(path); }
            catch (InvalidDataException) { failed = true; }
            Check(failed, requirement + " (" + name + ")");
        }

        private static void WatchdogBoundedRetry()
        {
            var watchdog = new WallpaperWatchdog();
            Check(!watchdog.Failed("D1|a") && !watchdog.Pending("D1|a") && !watchdog.Due("D1|a", 0) &&
                watchdog.Message("D1|a") == null && !watchdog.CanRetry("D1|a", 100000, false),
                "watchdog starts with no failures and never retries unknown keys");
            Check(watchdog.Fail("D1|a", "first failure", 1000), "first failure schedules one retry");
            Check(watchdog.Failed("D1|a") && watchdog.Pending("D1|a"), "failure remains recorded before retry");
            Check(watchdog.Message("D1|a") == "first failure", "watchdog keeps the first failure message");
            Check(!watchdog.Due("D1|a", 1000) && !watchdog.Due("D1|a", 2999) && watchdog.Due("D1|a", 3000),
                "retry becomes due only after the two second delay");
            Check(!watchdog.CanRetry("D1|a", 3000, true) && watchdog.CanRetry("D1|a", 3000, false),
                "retry is blocked while wallpaper playback is paused");

            watchdog.ConsumeRetry("D1|a");
            Check(watchdog.Failed("D1|a") && !watchdog.Pending("D1|a") && !watchdog.Due("D1|a", 999999) &&
                !watchdog.CanRetry("D1|a", 999999, false),
                "the scheduled retry is consumed exactly once");
            Check(!watchdog.Fail("D1|a", "second failure", 3000), "second failure stops retrying for that target");
            Check(watchdog.Failed("D1|a") && !watchdog.Pending("D1|a") && !watchdog.Due("D1|a", 5000000) &&
                !watchdog.CanRetry("D1|a", 5000000, false) && watchdog.Message("D1|a") == "second failure",
                "stopped target never retries again and keeps the latest failure");
            Check(!watchdog.Fail("D1|a", "third failure", 5000001) && watchdog.Message("D1|a") == "third failure",
                "repeated failures remain stopped without rearming");

            Check(watchdog.Fail("D1|b", "", 2000) && watchdog.Message("D1|b") == "The wallpaper stopped playing.",
                "empty failure messages get the standard text");
            Check(watchdog.Failed("D1|a") && watchdog.Pending("D1|b"), "watchdog state is independent per target");
            Check(watchdog.Fail("d1|B", "case-insensitive key", 2500) == false &&
                watchdog.Message("D1|b") == "case-insensitive key",
                "watchdog keys ignore case like display names");

            watchdog.Reset("D1|a");
            Check(!watchdog.Failed("D1|a") && watchdog.Message("D1|a") == null, "reset forgets one target after success or removal");
            Check(watchdog.Fail("D1|a", "fresh failure", 6000), "a reset target can schedule one retry again");
            watchdog.Clear();
            Check(!watchdog.Failed("D1|a") && !watchdog.Pending("D1|b") && !watchdog.Failed("D1|b"),
                "clear forgets every target when wallpapers stop");
        }

        private static byte[] Ascii(string value) { return Encoding.ASCII.GetBytes(value); }

        private static byte[] Join(params byte[][] parts)
        {
            int length = 0;
            foreach (var part in parts) length += part.Length;
            var bytes = new byte[length];
            int at = 0;
            foreach (var part in parts)
            {
                Buffer.BlockCopy(part, 0, bytes, at, part.Length);
                at += part.Length;
            }
            return bytes;
        }

        private static void WriteUInt32(byte[] bytes, int offset, uint value)
        {
            bytes[offset] = (byte)(value >> 24);
            bytes[offset + 1] = (byte)(value >> 16);
            bytes[offset + 2] = (byte)(value >> 8);
            bytes[offset + 3] = (byte)value;
        }

        private static byte[] Mp4Box(string type, params byte[][] parts)
        {
            int length = 8;
            foreach (var part in parts) length += part.Length;
            var bytes = new byte[length];
            WriteUInt32(bytes, 0, (uint)length);
            Buffer.BlockCopy(Ascii(type), 0, bytes, 4, 4);
            int at = 8;
            foreach (var part in parts)
            {
                Buffer.BlockCopy(part, 0, bytes, at, part.Length);
                at += part.Length;
            }
            return bytes;
        }

        private static byte[] Tkhd(int version, int width, int height)
        {
            var payload = new byte[version == 1 ? 96 : 84];
            payload[0] = (byte)version;
            int at = version == 1 ? 88 : 76;
            WriteUInt32(payload, at, (uint)width << 16);
            WriteUInt32(payload, at + 4, (uint)height << 16);
            return Mp4Box("tkhd", payload);
        }

        private static byte[] Mdat(int payload, bool extended)
        {
            byte[] box;
            if (extended)
            {
                box = new byte[16 + payload];
                WriteUInt32(box, 0, 1);
                Buffer.BlockCopy(Ascii("mdat"), 0, box, 4, 4);
                WriteUInt32(box, 8, 0);
                WriteUInt32(box, 12, (uint)box.Length);
            }
            else
            {
                box = new byte[8 + payload];
                WriteUInt32(box, 0, (uint)box.Length);
                Buffer.BlockCopy(Ascii("mdat"), 0, box, 4, 4);
            }
            return box;
        }

        private static string WriteBytes(string name, byte[] bytes)
        {
            string path = Path.Combine(root, Guid.NewGuid().ToString("N") + "-" + name);
            File.WriteAllBytes(path, bytes);
            return path;
        }

        private static void VideoChoiceSelection()
        {
            string fourK = WriteBytes("fourk.mp4", Join(
                Mp4Box("ftyp", Ascii("isom"), new byte[4], Ascii("isom")),
                Mp4Box("mdat", new byte[24]),
                Mp4Box("moov", Mp4Box("trak", Tkhd(0, 3840, 2160)))));
            int w, h;
            Check(VideoChoice.TryMp4Size(fourK, out w, out h) && w == 3840 && h == 2160,
                "MP4 size reader finds 4K dimensions with moov after mdat");
            Check(VideoChoice.PreferBrowser(fourK),
                "4K MP4 uses the lower-memory browser video path");

            string fhd = WriteBytes("fhd.mp4", Join(Mp4Box("ftyp", Ascii("mp42")),
                Mp4Box("moov", Mp4Box("trak", Tkhd(0, 1920, 1080))), Mp4Box("mdat", new byte[8])));
            Check(VideoChoice.TryMp4Size(fhd, out w, out h) && w == 1920 && h == 1080 && !VideoChoice.PreferBrowser(fhd),
                "1080p MP4 keeps the lighter native player");
            Check(VideoChoice.PreferBrowser(WriteBytes("qhd.m4v", Mp4Box("moov", Mp4Box("trak", Tkhd(0, 2560, 1440))))),
                "1440p video at the threshold uses the browser path");
            Check(!VideoChoice.PreferBrowser(WriteBytes("below.mp4", Mp4Box("moov", Mp4Box("trak", Tkhd(0, 2560, 1439))))),
                "video just below 1440p stays on the native player");
            Check(VideoChoice.PreferBrowser(WriteBytes("v1.mov", Mp4Box("moov", Mp4Box("trak", Tkhd(1, 3840, 2160))))),
                "version 1 tkhd boxes and .mov files are handled");
            Check(VideoChoice.PreferBrowser(WriteBytes("UPPER.MP4", Mp4Box("moov", Mp4Box("trak", Tkhd(0, 2560, 1440))))),
                "extension matching ignores case");
            string portrait = WriteBytes("portrait.mp4", Mp4Box("moov", Mp4Box("trak", Tkhd(0, 2160, 3840))));
            Check(VideoChoice.TryMp4Size(portrait, out w, out h) && w == 2160 && h == 3840 && VideoChoice.PreferBrowser(portrait),
                "portrait 4K video is measured by pixel count");
            string tracks = WriteBytes("tracks.mp4", Mp4Box("moov",
                Mp4Box("trak", Tkhd(0, 0, 0)), Mp4Box("trak", Tkhd(0, 3840, 2160)), Mp4Box("trak", Tkhd(0, 1920, 1080))));
            Check(VideoChoice.TryMp4Size(tracks, out w, out h) && w == 3840 && h == 2160 && VideoChoice.PreferBrowser(tracks),
                "size reader picks the largest video track and ignores audio tracks");
            string extended = WriteBytes("extended.mp4", Join(
                Mp4Box("ftyp", Ascii("isom")), Mdat(40, true), Mp4Box("moov", Mp4Box("trak", Tkhd(0, 3840, 2160)))));
            Check(VideoChoice.PreferBrowser(extended), "64-bit top-level box sizes are skipped safely");
            Check(!VideoChoice.PreferBrowser(WriteBytes("clip.webm", Mp4Box("moov", Mp4Box("trak", Tkhd(0, 3840, 2160))))),
                "WebM stays on the existing browser video route only");
            Check(!VideoChoice.PreferBrowser(WriteBytes("still.png", Mp4Box("moov", Mp4Box("trak", Tkhd(0, 3840, 2160))))),
                "non-video extensions never switch to the browser path");
            Check(!VideoChoice.PreferBrowser(WriteBytes("garbage.mp4", Ascii("not a real mp4 file"))),
                "unreadable MP4 files stay on the native player");
            Check(!VideoChoice.PreferBrowser(WriteBytes("empty.mp4", new byte[0])) &&
                !VideoChoice.PreferBrowser(Path.Combine(root, "missing.mp4")),
                "empty and missing files never switch to the browser path");
            Check(!VideoChoice.PreferBrowser(WriteBytes("short.mp4", Mp4Box("moov", Mp4Box("trak", Mp4Box("tkhd", new byte[20]))))),
                "truncated tkhd boxes fail safely");
            Check(!VideoChoice.TryMp4Size(WriteBytes("zero.mp4", Mp4Box("moov", Mp4Box("trak", Tkhd(0, 0, 0)))), out w, out h) &&
                w == 0 && h == 0, "tracks without dimensions report no size");
            Check(VideoChoice.PreferBrowser(fourK), "video choice is repeatable after earlier files were read");
        }

        private static int Main()
        {
            root = Path.Combine(Path.GetTempPath(), "GhostD-WallpaperTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                PlaylistOrderAndWrap();
                DeterministicShuffle();
                RotationClockAndPause();
                PerDisplayIndependence();
                MissingFileSkipAndPause();
                LegacyAndKinds();
                MalformedXmlAndLimits();
                WatchdogBoundedRetry();
                VideoChoiceSelection();
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("FAIL: " + error);
                return 1;
            }
            finally
            {
                try { Directory.Delete(root, true); }
                catch (IOException) { }
            }
        }
    }
}
