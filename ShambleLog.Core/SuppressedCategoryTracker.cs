using Microsoft.Extensions.Logging;

namespace ShambleLog.Core;

public sealed class SuppressedCategoryTracker
{
    private readonly Lock _lock = new();
    private readonly Dictionary<(string Category, LogLevel SuppressedLevel), DateTime> _entries = [];

    public (string Category, LogLevel SuppressedLevel, DateTime BlockedAt)[] Snapshot
    {
        get
        {
            lock (_lock)
                return _entries
                    .Select(kvp => (kvp.Key.Category, kvp.Key.SuppressedLevel, kvp.Value))
                    .ToArray();
        }
    }

    internal void Record(string category, LogLevel suppressedLevel)
    {
        lock (_lock)
        {
            var key = (category, suppressedLevel);
            if (!_entries.ContainsKey(key))
                _entries[key] = DateTime.UtcNow;
        }
    }
}
