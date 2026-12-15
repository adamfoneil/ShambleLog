using ShambleLog.Core.Logger;

namespace ShambleLog.Core.Middleware;

public sealed class CategoryLevelFilterMiddleware : ILogEntryMiddleware
{
    private readonly CategoryGate _categoryGate;

    public CategoryLevelFilterMiddleware(CategoryGate categoryGate)
    {
        _categoryGate = categoryGate;
    }

    public async Task InvokeAsync(LogEntryContext context, LogEntryDelegate next)
    {
        if (_categoryGate.IsSuppressed(context.Entry.Category, context.Entry.Level))
        {
            _categoryGate.TrackSuppression(context.Entry.Category, context.Entry.Level);
            return;
        }

        await next(context);
    }
}
