using Microsoft.Extensions.DependencyInjection;
using ShambleLog.Core;
using ShambleLog.Core.Queries;

namespace ShambleLog.RCL;

public static class Extensions
{
    public static ShambleLogBuilder WithBlazorUI<TLogQuery>(this ShambleLogBuilder builder, IServiceCollection services) where TLogQuery : LogQuery
    {
        services.AddTransient<LogQuery, TLogQuery>();
        services.AddTransient<CategorySummaryQuery>();
        services.AddTransient<CategoryLevelQuery>();
        services.AddTransient<CategoryRuleEditor>();
        services.AddTransient<ScopedQueryRunner>();
        services.AddTransient<EFCoreMetricsQuery>();
        return builder;
    }
}
