using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ShambleLog.Core.Entities;
using System.Diagnostics;

namespace ShambleLog.Core;

public sealed class LogEntryWriter(LogEntryQueue queue, IServiceScopeFactory scopeFactory) : BackgroundService
{
    private double _ingestionRate;

    public double IngestionRate => Volatile.Read(ref _ingestionRate);

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var initializer = scope.ServiceProvider.GetService<ICategoryLevelInitializer>();
        if (initializer is not null)
            await initializer.InitializeAsync(cancellationToken);
        await base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        long writtenCount = 0;
        double activeSeconds = 0;
        try
        {
            await foreach (var entry in queue.Reader.ReadAllAsync(stoppingToken))
            {
                var started = Stopwatch.GetTimestamp();
                LogEntryContext? context = null;
                queue.SuppressLogging = true;
                try
                {
                    await using var scope = scopeFactory.CreateAsyncScope();
                    var gate = scope.ServiceProvider.GetRequiredService<CategoryLevelGate>();
                    if (!await gate.IsEnabledAsync(entry, stoppingToken)) continue;

                    var pipeline = scope.ServiceProvider.GetRequiredService<LogEntryPipeline>();
                    context = new LogEntryContext(entry, scope.ServiceProvider, stoppingToken);
                    await pipeline.Invoke(context);
                }
                finally
                {
                    queue.SuppressLogging = false;
                    if (context?.IsPersisted == true)
                    {
                        writtenCount++;
                        activeSeconds += Stopwatch.GetElapsedTime(started).TotalSeconds;
                        Volatile.Write(ref _ingestionRate, activeSeconds > 0 ? writtenCount / activeSeconds : 0);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            queue.Complete(ex);
            Console.Error.WriteLine($"ShambleLog: failed to persist log entries: {ex}");
            throw;
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        queue.Complete();
        if (ExecuteTask is not null)
            await ExecuteTask.WaitAsync(cancellationToken);
    }
}

internal sealed class CategoryLevelGate(ILoggingDbContext context, SuppressedCategoryTracker suppressedCategories, ILogger<CategoryLevelGate> logger)
{
    public async Task<bool> IsEnabledAsync(LogEntry entry, CancellationToken cancellationToken)
    {
        var rules = await context.LogCategoryLevels.AsNoTracking().TagAsShambleLogInternal().ToListAsync(cancellationToken);
        var rule = CategoryLevelResolver.FindEffective(rules, entry.Category);
        var minimumLevel = rule?.Level;
        var isEnabled = minimumLevel is null || (minimumLevel != LogLevel.None && entry.Level >= minimumLevel);

        if (logger.IsEnabled(LogLevel.Debug))
        {
            var rulesInfo = string.Join("; ", rules.Select(r => $"{r.Category}={r.Level}"));
            logger.LogDebug(
                "CategoryLevelGate evaluation: Category={Category}, EntryLevel={EntryLevel}, MatchedRule={MatchedRule}, MinimumLevel={MinimumLevel}, IsEnabled={IsEnabled}, AllRules=[{AllRules}]",
                entry.Category, entry.Level, rule?.Category ?? "(none)", minimumLevel, isEnabled, rulesInfo);
        }

        if (!isEnabled)
        {
            suppressedCategories.Record(entry.Category, entry.Level);
        }            
        else
        {
            if (rule?.RetentionDays is int retentionDays) entry.RetentionDays = retentionDays;

            // Store gate information for debugging
            if (rule is not null)
            {
                entry.Properties["CategoryRule"] = rule.Category;
                entry.Properties["LevelRule"] = rule.Level.ToString();
            }
        }

        return isEnabled;
    }
}
