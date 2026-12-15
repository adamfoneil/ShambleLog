using ShambleLog.Core.Logger;

namespace ShambleLog.Core.Middleware;

internal sealed class CategoryRuleMetadataMiddleware(CategoryGate categoryGate) : ILogEntryMiddleware
{
    private readonly CategoryGate _categoryGate = categoryGate;

    public Task InvokeAsync(LogEntryContext context, LogEntryDelegate next)
    {
        var rule = _categoryGate.GetEffectiveRule(context.Entry.Category);
        if (rule is { } effectiveRule)
        {
            context.Entry.Properties["CategoryRule"] = effectiveRule.Category;
            context.Entry.Properties["LevelRule"] = effectiveRule.Level.ToString();
            context.Entry.RetentionDays = effectiveRule.RetentionDays;
        }

        return next(context);
    }
}
