using Microsoft.Extensions.Logging;

namespace ShambleLog.Core.Entities;

public class LogEntry
{
    public long Id { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public LogLevel Level { get; set; }
    public string Category { get; set; } = string.Empty;
    public string Template { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? Exception { get; set; }
    public Dictionary<string, object?> Properties { get; set; } = [];
    /// <summary>
    /// if null, retention service deletes this according to defined rule,
    /// otherwise it's deleted according to the value
    /// </summary>
    public int? RetentionDays { get; set; }

    public EFCoreEntry? EFCoreEntry { get; set; }
}
