using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ShambleLog.Core.Entities;
using ShambleLog.Core.Logger;

namespace ShambleLog.Core;

internal sealed class ShambleLogInitializer(
    CategoryGate categoryGate,
    LogEntryQueue queue,
    IDbFactory dbFactory,
    IConfiguration configuration,
    ILogger<ShambleLogInitializer> logger) : IHostedService
{
    private readonly CategoryGate _categoryGate = categoryGate;
    private readonly LogEntryQueue _queue = queue;
    private readonly IDbFactory _dbFactory = dbFactory;
    private readonly IConfiguration _configuration = configuration;
    private readonly ILogger<ShambleLogInitializer> _logger = logger;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var defaultLevel = _configuration.GetSection("Logging:LogLevel").GetValue<string>("Default");
        if (!string.IsNullOrEmpty(defaultLevel))
        {
            throw new InvalidOperationException(
                $"ShambleLog does not support 'Logging:LogLevel:Default' in appsettings.json. Remove the Default logging level from your configuration and use ShambleLog's Categories to manage log levels. ShambleLog will automatically create a 'Default' category if one doesn't exist. Current value: '{defaultLevel}'");
        }

        using (LogEntryQueue.SuppressInternalLogging())
        {
            // Load configured levels and initialize the database with category levels
            var section = _configuration?.GetSection("Logging:LogLevel");
            var configured = new List<CategoryLevel>();

            if (section?.Exists() == true)
            {
                foreach (var child in section.GetChildren())
                {
                    if (string.Equals(child.Key, "Default", StringComparison.OrdinalIgnoreCase))
                    {
                        // Skip Default - it's not allowed in configuration anymore
                        continue;
                    }

                    if (child.Value is null)
                        continue;

                    if (!Enum.TryParse<LogLevel>(child.Value, true, out var level)
                        || !Enum.GetNames<LogLevel>().Contains(child.Value, StringComparer.OrdinalIgnoreCase))
                        throw new InvalidOperationException($"Configured log level '{child.Value}' for category '{child.Key}' is invalid.");

                    configured.Add(new CategoryLevel { Category = child.Key, Level = level });
                }
            }

            using var db = _dbFactory.CreateDbContext();
            var existing = await db.LogCategoryLevels.AsNoTracking().TagAsShambleLogInternal().ToListAsync(cancellationToken);
            var added = false;

            // Create Default category if it doesn't exist
            if (!existing.Any(rule => string.Equals(rule.Category, "Default", StringComparison.OrdinalIgnoreCase)))
            {
                _logger.LogDebug("Creating default category level");
                db.LogCategoryLevels.Add(new CategoryLevel { Category = "Default", Level = LogLevel.Information });
                existing.Add(new CategoryLevel { Category = "Default", Level = LogLevel.Information });
                added = true;
            }

            // Add configured categories that don't exist in the database
            foreach (var rule in configured)
            {
                var match = existing.FirstOrDefault(e => string.Equals(e.Category, rule.Category, StringComparison.OrdinalIgnoreCase));
                if (match is null)
                {
                    _logger.LogDebug("Creating configured category level: {Category} = {Level}", rule.Category, rule.Level);
                    db.LogCategoryLevels.Add(rule);
                    added = true;
                }
                else if (match.Level != rule.Level)
                {
                    _logger.LogWarning("Configured category {Category} has level {ConfiguredLevel}, but database has {DatabaseLevel}. Database takes precedence.",
                        rule.Category, rule.Level, match.Level);
                }
            }

            if (added)
                await db.SaveChangesAsync(cancellationToken);
        }

        await _categoryGate.InitializeAsync();
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _queue.Complete();
        return Task.CompletedTask;
    }
}
