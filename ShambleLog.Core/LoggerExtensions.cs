using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ShambleLog.Core.Entities;

namespace ShambleLog.Core;

public static class LoggerExtensions
{
    public static void ChangeTracker<T>(this ILogger<T> logger, DbContext dbContext)
    {        
        if (!dbContext.ChangeTracker.HasChanges()) return;
        
        if (HasOnlyInternalChanges(dbContext)) return;

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("{LongDebugView} /pre:{preformatted} /omitprop:LongDebugView", dbContext.ChangeTracker.DebugView.LongView, true);
            return;
        }

        if (logger.IsEnabled(LogLevel.Information))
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
