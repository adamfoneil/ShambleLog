using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ShambleLog.Core.Logger;
using ShambleLog.Core.Middleware;

namespace ShambleLog.Core;

internal sealed class CompletedHostedService : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

internal static class Registration
{
    internal static ILoggingBuilder Add<TContext>(
        ILoggingBuilder builder,
        Action<ShambleLogBuilder>? configure)
        where TContext : DbContext, ILoggingDbContext        
    {
        ArgumentNullException.ThrowIfNull(builder);

        // ShambleLog owns category-level filtering. A provider-specific rule prevents appsettings category
        // filters from discarding entries before they reach the ShambleLog provider.
        builder.AddFilter<LoggerProviderBridge>((_, level) => level != LogLevel.None);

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

        // Set the CategoryGate in LoggerExtensions so ChangeTracker can use it
        builder.Services.AddHostedService(services =>
        {
            var categoryGate = services.GetRequiredService<CategoryGate>();
            LoggerExtensions.SetCategoryGate(categoryGate);
            return new CompletedHostedService();
        });

        var shambleBuilder = new ShambleLogBuilder(builder.Services);
        shambleBuilder.Use<CategoryRuleMetadataMiddleware>();
        shambleBuilder.Use<CategoryLevelFilterMiddleware>();

        if (configure is not null)
        {
            configure(shambleBuilder);
        }

        foreach (var component in shambleBuilder.Components)
            builder.Services.AddSingleton(new LogEntryPipelineComponent(component));

        return builder;
    }

}



