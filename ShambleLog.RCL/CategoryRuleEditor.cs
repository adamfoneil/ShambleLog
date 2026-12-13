using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShambleLog.Core;
using ShambleLog.Core.Entities;

namespace ShambleLog.RCL;

public class CategoryRuleEditor(IServiceScopeFactory scopeFactory)
{
    public async Task SaveAsync(CategoryLevel value, string? originalCategory = null, CancellationToken cancellationToken = default)
    {
        var category = value.Category?.Trim();
        if (string.IsNullOrEmpty(category) || !Enum.IsDefined(value.Level))
            throw new InvalidOperationException("Enter a category and a valid log level.");
        ValidateRetention(value.RetentionDays);

        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ILoggingDbContext>();
        var rules = await context.LogCategoryLevels.AsTracking().TagAsShambleLogInternal().ToListAsync(cancellationToken);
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
                context.LogCategoryLevels.Remove(original);
            context.LogCategoryLevels.Add(new CategoryLevel { Category = category, Level = value.Level, IsTemporary = value.IsTemporary, RetentionDays = value.RetentionDays });
        }
        await context.SaveChangesAsync(cancellationToken);
        InvalidateCache(scope.ServiceProvider);
    }

    public async Task SetRetentionDaysAsync(string category, int? retentionDays, CancellationToken cancellationToken = default)
    {
        ValidateRetention(retentionDays);
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ILoggingDbContext>();
        var rule = await context.LogCategoryLevels.AsTracking().TagAsShambleLogInternal()
            .SingleOrDefaultAsync(item => item.Category == category, cancellationToken)
            ?? throw new InvalidOperationException("The category level no longer exists. Refresh and try again.");
        rule.RetentionDays = retentionDays;
        await context.SaveChangesAsync(cancellationToken);
        InvalidateCache(scope.ServiceProvider);
    }

    private static void ValidateRetention(int? retentionDays)
    {
        if (retentionDays < 0)
            throw new InvalidOperationException("Retention days cannot be negative.");
    }

    private static void InvalidateCache(IServiceProvider serviceProvider)
    {
        try
        {
            var cacheType = typeof(ICategoryLevelCache);
            var cache = serviceProvider.GetService(cacheType) as ICategoryLevelCache;
            cache?.Invalidate();
        }
        catch
        {
            // Silently ignore if cache is not available
        }
    }
}
