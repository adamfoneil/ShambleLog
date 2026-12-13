using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ShambleLog.Core;

public static class LoggerExtensions
{
    public static void ChangeTracker<T>(this ILogger<T> logger, DbContext dbContext)
    {        
        if (LogEntryPipeline.IsInternalSave) return;
        if (!dbContext.ChangeTracker.HasChanges()) return;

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
}
