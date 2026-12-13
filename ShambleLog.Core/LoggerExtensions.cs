using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ShambleLog.Core.Entities;
using ShambleLog.Core.Logger;

namespace ShambleLog.Core;

public static class LoggerExtensions
{
    // Static accessor for CategoryGate that can be set by the logging system
    private static CategoryGate? _categoryGate;

    internal static void SetCategoryGate(CategoryGate categoryGate) => _categoryGate = categoryGate;

    public static void ChangeTracker<T>(this ILogger<T> logger, DbContext dbContext)
    {        
        if (!dbContext.ChangeTracker.HasChanges()) return;

        if (HasOnlyInternalChanges(dbContext)) return;

        // Determine if we should log based on the effective level for this category
        var categoryName = typeof(T).FullName ?? typeof(T).Name;
        var effectiveLevel = _categoryGate?.GetEffectiveLevel(categoryName);

        // If no effective level is configured, fall back to logger's IsEnabled check
        if (effectiveLevel is null)
        {
            if (logger.IsEnabled(LogLevel.Debug))
            {
                logger.LogDebug("{LongDebugView} /pre:{preformatted} /omitprop:LongDebugView", dbContext.ChangeTracker.DebugView.LongView, true);
                return;
            }

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("{ShortDebugView} /pre:{preformatted} /omitprop:ShortDebugView", dbContext.ChangeTracker.DebugView.ShortView, true);            
            }
            return;
        }

        // Use the effective level from CategoryGate
        if (LogLevel.Debug >= effectiveLevel)
        {
            logger.LogDebug("{LongDebugView} /pre:{preformatted} /omitprop:LongDebugView", dbContext.ChangeTracker.DebugView.LongView, true);
            return;
        }

        if (LogLevel.Information >= effectiveLevel)
        {
            logger.LogInformation("{ShortDebugView} /pre:{preformatted} /omitprop:ShortDebugView", dbContext.ChangeTracker.DebugView.ShortView, true);            
        }        
    }

    private static bool HasOnlyInternalChanges(DbContext dbContext)
    {
        var entries = dbContext.ChangeTracker.Entries();
        return entries.All(e => e.Entity is LogEntry or EFCoreEntry);
    }
}
