using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using ShambleLog.Core.Logger;
using ShambleLog.Core.Middleware;

namespace ShambleLog.Core;

internal static class Registration
{
    internal static ILoggingBuilder Add<TContext>(
        ILoggingBuilder builder,
        Action<ShambleLogBuilder>? configure)
        where TContext : DbContext, ILoggingDbContext        
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.TryAddScoped<ILoggingDbContext>(services => services.GetRequiredService<TContext>());
        builder.Services.TryAddSingleton<IDbFactory>(services => new DbContextFactory<TContext>(services.GetRequiredService<IServiceProvider>()));
        builder.Services.TryAddSingleton<CategoryGate>();
        builder.Services.TryAddSingleton<LogEntryQueue>();
        builder.Services.TryAddSingleton<TraceIdProvider>();
        builder.Services.TryAddSingleton<SuppressedCategoryTracker>();
        builder.Services.TryAddScoped<ICategoryLevelCache, CategoryLevelCacheAdapter>();
        builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<ILoggerProvider, LoggerProviderBridge>());
        builder.Services.AddHostedService<ShambleLogInitializer>();
        builder.Services.TryAddSingleton<LogEntryWriter>();
        builder.Services.AddHostedService(services => services.GetRequiredService<LogEntryWriter>());

        var shambleBuilder = new ShambleLogBuilder(builder.Services);

        if (configure is not null)
        {
            configure(shambleBuilder);
        }

        // Add default category level filter middleware LAST (so it runs innermost, right before terminal)
        shambleBuilder.Use<CategoryLevelFilterMiddleware>();

        foreach (var component in shambleBuilder.Components)
            builder.Services.AddSingleton(new LogEntryPipelineComponent(component));

        return builder;
    }
}

