using Microsoft.Extensions.Logging;

namespace ShambleLog.Core;

/// <summary>
/// Represents a log category level that has been suppressed by category rules.
/// </summary>
public sealed record SuppressedCategory(string Category, LogLevel SuppressedLevel, DateTime BlockedAt);
