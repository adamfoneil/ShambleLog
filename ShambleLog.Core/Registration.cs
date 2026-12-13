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

        ValidateLoggingConfiguration(builder.Services);

        // ShambleLog's FilterMiddleware handles category-level filtering.
        // We need to allow all levels through to ShambleLog's provider, so it can make filtering decisions
        // based on the category levels configured in the database, not the appsettings.json levels.
        // Use a filter that accepts everything - ShambleLog will do its own filtering via CategoryLevelFilterMiddleware
        builder.AddFilter((category, level) => level != LogLevel.None);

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

    private static void ValidateLoggingConfiguration(IServiceCollection services)
    {
        // Get the configuration to check for conflicting log levels
        var configuration = services.BuildServiceProvider().GetRequiredService<IConfiguration>();
        var loggingSection = configuration.GetSection("Logging:LogLevel");

        if (loggingSection.Exists())
        {
            var defaultLevel = loggingSection.GetValue<string>("Default");
            if (!string.IsNullOrEmpty(defaultLevel))
            {
                throw new InvalidOperationException(
                    """
                    ShambleLog does not support 'Logging:LogLevel:Default' in appsettings.json. Remove the Default logging level from your configuration 
                    and use ShambleLog's Categories to manage log levels. ShambleLog will automatically create a 'Default' category if one doesn't exist. Current value: '{defaultLevel}'
                    """);
            }
        }
    }
}



