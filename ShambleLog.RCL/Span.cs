using ShambleLog.Core.Entities;
using System.Globalization;
using System.Text.Json;

namespace ShambleLog.RCL;

/// <summary>
/// UI model for presenting span graph in LogView.razor
/// </summary>
internal record Span(
    long LogId, // LogViewEntry.Id
    int Index, // incremented 0-based index
    decimal Indent, // percentage of indent within viewport (based on width of spans before this)
    decimal Width, // percentage of width within viewport (based on ScopeElapsedMs or Elapsed or ElapsedMs of LogViewEntry)
    string DurationWithUnits); // appropriate for absolute duration (will show seconds, ms, or minutes)

internal static class SpanHelper
{
    /// <summary>
    /// entries are assumed to be result of search of TraceId or RequestId
    /// </summary>
    internal static Span[] FromLogEntries(IEnumerable<LogEntry> entries)
    {
        LogEntry[] items = [.. entries];

        if (items.Length == 0) return [];

        // Determine durations for each item.
        // When ScopeElapsedMs is present, it represents cumulative elapsed time from trace start (used with TraceId).
        // Otherwise fall back to per-entry Elapsed or ElapsedMs values (used with RequestId or other loggers).
        bool hasScopeElapsedMs = items.Any(x => x.Properties.ContainsKey("ScopeElapsedMs"));

        var durations = new long[items.Length];

        if (hasScopeElapsedMs)
        {
            // Cumulative approach: each entry's duration = currentScopeElapsedMs - previousScopeElapsedMs
            for (int i = 0; i < items.Length; i++)
            {
                long current = long.TryParse(GetPropertyString(items[i], "ScopeElapsedMs"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
                long prior = i > 0 && long.TryParse(GetPropertyString(items[i - 1], "ScopeElapsedMs"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var p) ? p : 0;
                durations[i] = Math.Max(0, current - prior);
            }
        }
        else
        {
            // Per-entry approach: read Elapsed (ms value) or ElapsedMs directly
            for (int i = 0; i < items.Length; i++)
            {
                string? raw = GetPropertyString(items[i], "Elapsed") ?? GetPropertyString(items[i], "ElapsedMs");
                durations[i] = ParseElapsedMs(raw);
            }
        }

        long totalMs = durations.Sum();
        if (totalMs == 0) return [];

        var result = new Span[items.Length];
        long cumulativeMs = 0;

        for (int i = 0; i < items.Length; i++)
        {
            decimal indent = Math.Round((decimal)cumulativeMs / totalMs * 100m, 2);
            decimal width = Math.Round((decimal)durations[i] / totalMs * 100m, 2);
            result[i] = new Span(items[i].Id, i, indent, width, FormatDuration(durations[i]));
            cumulativeMs += durations[i];
        }

        return result;
    }

    /// <summary>
    /// Parses an elapsed value string into milliseconds.
    /// Supports plain numbers (ms), numbers with "ms" suffix, "s" suffix (seconds), and "m" suffix (minutes).
    /// </summary>
    internal static long ParseElapsedMs(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return 0;

        raw = raw.Trim();

        if (raw.EndsWith("ms", StringComparison.OrdinalIgnoreCase))
        {
            return double.TryParse(raw[..^2].Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out var ms) ? (long)ms : 0;
        }

        if (raw.EndsWith('s') && raw.Length > 1)
        {
            return double.TryParse(raw[..^1].Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out var sec) ? (long)(sec * 1000) : 0;
        }

        if (raw.EndsWith('m') && raw.Length > 1)
        {
            return double.TryParse(raw[..^1].Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out var min) ? (long)(min * 60000) : 0;
        }

        // Plain number: treat as milliseconds
        return double.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out var plain) ? (long)plain : 0;
    }

    /// <summary>
    /// Returns a human-readable duration string with appropriate units.
    /// </summary>
    internal static string FormatDuration(long ms)
    {
        if (ms < 1000) return $"{ms}ms";
        if (ms < 60_000) return $"{ms / 1000.0:F1}s";
        return $"{ms / 60_000.0:F1}m";
    }

    private static string? GetPropertyString(LogEntry entry, string property)
    {
        if (!entry.Properties.TryGetValue(property, out var value) || value is null) return null;

        return value switch
        {
            JsonElement element => element.ToString(),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString()
        };
    }
}