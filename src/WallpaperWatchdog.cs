using System;
using System.Collections.Generic;

namespace GhostD
{
    // Bounded retry state for wallpaper players: one retry after RetryDelayMs,
    // then stop and keep the failure message. All times come from the caller so
    // tests can drive it with a fake clock.
    internal sealed class WallpaperWatchdog
    {
        internal const int RetryDelayMs = 2000;

        private sealed class Entry
        {
            internal int Failures;
            internal long RetryAt = -1;
            internal string Message;
        }

        private readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);

        internal bool Fail(string key, string message, long nowMs)
        {
            Entry entry;
            if (!entries.TryGetValue(key, out entry))
            {
                entry = new Entry();
                entries.Add(key, entry);
            }
            entry.Message = String.IsNullOrEmpty(message) ? "The wallpaper stopped playing." : message;
            entry.Failures++;
            if (entry.Failures == 1)
            {
                entry.RetryAt = nowMs + RetryDelayMs;
                return true;
            }
            entry.RetryAt = -1;
            return false;
        }

        internal bool CanRetry(string key, long nowMs, bool paused)
        {
            return !paused && Due(key, nowMs);
        }

        internal bool Failed(string key)
        {
            return entries.ContainsKey(key);
        }

        internal bool Pending(string key)
        {
            Entry entry;
            return entries.TryGetValue(key, out entry) && entry.RetryAt >= 0;
        }

        internal bool Due(string key, long nowMs)
        {
            Entry entry;
            return entries.TryGetValue(key, out entry) && entry.RetryAt >= 0 && nowMs >= entry.RetryAt;
        }

        internal string Message(string key)
        {
            Entry entry;
            return entries.TryGetValue(key, out entry) ? entry.Message : null;
        }

        internal void ConsumeRetry(string key)
        {
            Entry entry;
            if (entries.TryGetValue(key, out entry)) entry.RetryAt = -1;
        }

        internal void Reset(string key)
        {
            entries.Remove(key);
        }

        internal void Clear()
        {
            entries.Clear();
        }
    }
}
