using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ShambleLog.Core.Entities;

namespace ShambleLog.Core.Logger;

/// <summary>
/// in-memory log category level filter, initialized from the database
/// </summary>
public class CategoryGate(IDbFactory dbFactory)
{
    private Dictionary<string, LogLevel> _categoryLevels = [];
    private Dictionary<string, CategoryLevel> _categoryRules = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string, LogLevel), DateTime> _suppressions = [];
    private readonly Lock _lock = new();

    private readonly IDbFactory _dbFactory = dbFactory;

    public async Task<CategoryLevel[]> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        using var db = _dbFactory.CreateDbContext();
        return await db.LogCategoryLevels.AsNoTracking().OrderBy(item => item.Category)
            .TagAsShambleLogInternal().ToArrayAsync(cancellationToken);
    }

    public async Task SaveAsync(CategoryLevel value, string? originalCategory = null, CancellationToken cancellationToken = default)
    {
        var category = value.Category?.Trim();
        if (string.IsNullOrEmpty(category) || !Enum.IsDefined(value.Level))
            throw new InvalidOperationException("Enter a category and a valid log level.");

        using var db = _dbFactory.CreateDbContext();
        var rules = await db.LogCategoryLevels.AsTracking().TagAsShambleLogInternal().ToListAsync(cancellationToken);
        var original = originalCategory is null ? null : rules.SingleOrDefault(item => item.Category == originalCategory)
            ?? throw new InvalidOperationException("The category level no longer exists. Refresh and try again.");
        if (original is not null && string.Equals(original.Category, "Default", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(original.Category, category, StringComparison.Ordinal))
            throw new InvalidOperationException("The Default category cannot be renamed.");
        if (rules.Any(item => item != original && string.Equals(item.Category, category, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("A category level with this name already exists.");

        if (original is not null && original.Category == category)
        {
            original.Level = value.Level;
            original.IsTemporary = value.IsTemporary;
            original.RetentionDays = value.RetentionDays;
        }
        else
        {
            if (original is not null)
                db.LogCategoryLevels.Remove(original);
            db.LogCategoryLevels.Add(new CategoryLevel { Category = category, Level = value.Level, IsTemporary = value.IsTemporary, RetentionDays = value.RetentionDays });
        }
        await db.SaveChangesAsync(cancellationToken);
        await LoadCategoriesAsync(db);
    }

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

    public async Task SetCategoryLevelAsync(string category, LogLevel level, CancellationToken cancellationToken = default)
    {
        using var db = _dbFactory.CreateDbContext();
        var rules = await db.LogCategoryLevels.AsTracking().TagAsShambleLogInternal().ToListAsync(cancellationToken);
        var existing = rules.FirstOrDefault(item => string.Equals(item.Category, category, StringComparison.OrdinalIgnoreCase));

        if (existing is not null)
        {
            existing.Level = level;
        }
        else
        {
            db.LogCategoryLevels.Add(new CategoryLevel { Category = category, Level = level, IsTemporary = true });
        }

        await db.SaveChangesAsync(cancellationToken);
        await LoadCategoriesAsync(db);
    }

    public async Task DeleteAsync(string category, CancellationToken cancellationToken = default)
    {
        if (string.Equals(category, "Default", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The Default category cannot be deleted.");

        using var db = _dbFactory.CreateDbContext();
        var rule = await db.LogCategoryLevels.TagAsShambleLogInternal()
            .SingleOrDefaultAsync(item => item.Category == category, cancellationToken)
            ?? throw new InvalidOperationException("The category level no longer exists. Refresh and try again.");
        db.LogCategoryLevels.Remove(rule);
        await db.SaveChangesAsync(cancellationToken);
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
        var rules = await db.LogCategoryLevels.AsNoTracking().TagAsShambleLogInternal().ToListAsync();
        var newRules = rules.ToDictionary(rule => rule.Category, StringComparer.OrdinalIgnoreCase);
        var newLevels = newRules.ToDictionary(rule => rule.Key, rule => rule.Value.Level, StringComparer.OrdinalIgnoreCase);

        lock (_lock)
        {
            _categoryRules = newRules;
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
    public LogLevel? GetEffectiveLevel(string category) => GetEffectiveRule(category)?.Level;

    internal (string Category, LogLevel Level, int? RetentionDays)? GetEffectiveRule(string category)
    {
        lock (_lock)
        {
            if (_categoryRules.TryGetValue(category, out var exactMatch))
                return (exactMatch.Category, exactMatch.Level, exactMatch.RetentionDays);

            var prefixMatch = _categoryRules
                .Where(rule => !string.Equals(rule.Key, "Default", StringComparison.OrdinalIgnoreCase)
                    && category.StartsWith(rule.Key, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(rule => rule.Key.Length)
                .ThenBy(rule => rule.Key, StringComparer.Ordinal)
                .FirstOrDefault();

            if (!string.IsNullOrEmpty(prefixMatch.Key))
                return (prefixMatch.Value.Category, prefixMatch.Value.Level, prefixMatch.Value.RetentionDays);

            return _categoryRules.TryGetValue("Default", out var defaultRule)
                ? (defaultRule.Category, defaultRule.Level, defaultRule.RetentionDays)
                : null;
        }
    }

    internal Dictionary<string, LogLevel> GetCategoryLevelsSnapshot()
    {
        lock (_lock)
        {
            return new Dictionary<string, LogLevel>(_categoryLevels, StringComparer.OrdinalIgnoreCase);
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


