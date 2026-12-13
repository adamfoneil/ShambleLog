using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ShambleLog.Core.Logger;

/// <summary>
/// in-memory log category level filter, initialized from the database
/// </summary>
public class CategoryGate(IDbFactory dbFactory)
{
    private Dictionary<string, LogLevel> _categoryLevels = [];
    private readonly Dictionary<(string, LogLevel), DateTime> _suppressions = [];
    private readonly Lock _lock = new();

    private readonly IDbFactory _dbFactory = dbFactory;

    public async Task SetAsync(string category, LogLevel level)
    {
        using var db = _dbFactory.CreateDbContext();

        var entry = await db.LogCategoryLevels.SingleOrDefaultAsync(row => row.Category == category) ?? new() { Category = category };

        entry.Level = level;
        db.LogCategoryLevels.Update(entry);
        await db.SaveChangesAsync();

        // todo: broadcast level change event (so scaled out app instances know to reload categories from database)

        await LoadCategoriesAsync(db);
    }

    /// <summary>
    /// called at startup
    /// </summary>    
    public async Task InitializeAsync()
    {
        using var db = _dbFactory.CreateDbContext();
        await LoadCategoriesAsync(db);
    }

    public async Task LoadCategoriesAsync(ILoggingDbContext db)
    {        
        var newLevels = await db.LogCategoryLevels.ToDictionaryAsync(row => row.Category, row => row.Level, StringComparer.OrdinalIgnoreCase);

        lock (_lock)
        {
            _categoryLevels = newLevels;
        }
    }

    public Dictionary<(string, LogLevel), DateTime> SuppressionSnapshot
    {
        get
        {
            lock (_lock)
            {
                return [with(_suppressions)];
            }
        }
    }

    /// <summary>
    /// Returns suppressed categories as a list of SuppressedCategory DTOs.
    /// </summary>
    public IReadOnlyList<SuppressedCategory> GetSuppressedCategories()
    {
        lock (_lock)
        {
            return [.. _suppressions.Select(item => new SuppressedCategory(item.Key.Item1, item.Key.Item2, item.Value))];
        }
    }

    /// <summary>
    /// Gets the effective minimum log level for a category, considering hierarchical category matching.
    /// Matches the most specific category first (longest prefix), falls back to "Default".
    /// </summary>
    public LogLevel? GetEffectiveLevel(string category)
    {
        lock (_lock)
        {
            if (_categoryLevels.TryGetValue(category, out var exactMatch))
                return exactMatch;

            var prefixMatches = _categoryLevels
                .Where(kvp => !string.Equals(kvp.Key, "Default", StringComparison.OrdinalIgnoreCase)
                    && category.StartsWith(kvp.Key, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(kvp => kvp.Key.Length)
                .ThenBy(kvp => kvp.Key, StringComparer.Ordinal)
                .FirstOrDefault();

            if (!string.IsNullOrEmpty(prefixMatches.Key))
                return prefixMatches.Value;

            return _categoryLevels.TryGetValue("Default", out var defaultLevel) ? defaultLevel : null;
        }
    }

    internal bool IsSuppressed(string category, LogLevel logEntryLevel)
    {
        var effectiveLevel = GetEffectiveLevel(category);
        return effectiveLevel is not null && logEntryLevel < effectiveLevel;
    }

    internal void TrackSuppression(string category, LogLevel level)
    {
        lock (_lock)
        {
            _suppressions[(category, level)] = DateTime.UtcNow;
        }
    }
}

