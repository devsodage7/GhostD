using System;
using System.Collections.Generic;
using System.Xml.Serialization;

namespace GhostD
{
    // One rotation queue for a display slot. The current wallpaper stays in the
    // assignment (or SharedItem); this list only orders the next picks.
    public sealed class WallpaperPlaylist
    {
        [XmlAttribute] public string Display;
        [XmlAttribute] public int Minutes;
        [XmlAttribute] public bool Shuffle;
        [XmlAttribute] public int Seed;
        [XmlElement("Item")] public List<string> Items = new List<string>();

        internal void Check(HashSet<string> ids)
        {
            if (Items == null) Items = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var clean = new List<string>();
            foreach (string id in Items)
            {
                if (clean.Count >= WallpaperPlaylists.MaxItems) break;
                if (String.IsNullOrEmpty(id) || !ids.Contains(id) || !seen.Add(id)) continue;
                clean.Add(id);
            }
            Items = clean;
            if (Minutes < 0) Minutes = 0;
            else if (Minutes > 1440) Minutes = 1440;
        }
    }

    internal static class WallpaperPlaylists
    {
        internal const int MaxItems = 32;
        internal const int MaxPlaylists = 16;
        internal const string SpanSlot = "span";

        internal static List<string> Order(WallpaperPlaylist playlist)
        {
            var order = new List<string>();
            if (playlist == null || playlist.Items == null) return order;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in playlist.Items)
                if (!String.IsNullOrEmpty(id) && seen.Add(id)) order.Add(id);
            if (playlist.Shuffle && order.Count > 1)
            {
                var random = new Random(playlist.Seed);
                for (int i = order.Count - 1; i > 0; --i)
                {
                    int j = random.Next(i + 1);
                    string swap = order[i];
                    order[i] = order[j];
                    order[j] = swap;
                }
            }
            return order;
        }

        // Next available id after currentId, wrapping once. Returns the current id
        // when it is the only available entry, and null when nothing is available.
        internal static string Next(WallpaperPlaylist playlist, string currentId, Func<string, bool> available)
        {
            var order = Order(playlist);
            if (order.Count == 0) return null;
            int start = currentId == null ? -1 : order.IndexOf(currentId);
            for (int step = 1; step <= order.Count; ++step)
            {
                string id = order[(start + step + order.Count) % order.Count];
                if (available == null || available(id)) return id;
            }
            return null;
        }
    }

    // Per-slot schedule with an injected clock. When a slot is due while paused,
    // the timer moves on by one interval without rotating.
    internal sealed class WallpaperRotationClock
    {
        private readonly Dictionary<string, DateTime> next = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        internal void Reset()
        {
            next.Clear();
        }

        internal void Forget(string slot)
        {
            if (slot != null) next.Remove(slot);
        }

        internal bool Due(string slot, DateTime now, int minutes, bool paused)
        {
            if (minutes <= 0 || String.IsNullOrEmpty(slot)) return false;
            DateTime due;
            if (!next.TryGetValue(slot, out due))
            {
                next[slot] = now.AddMinutes(minutes);
                return false;
            }
            if (now < due) return false;
            next[slot] = now.AddMinutes(minutes);
            return !paused;
        }
    }
}
