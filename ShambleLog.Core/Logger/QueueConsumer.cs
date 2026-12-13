using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ShambleLog.Core.Entities;

namespace ShambleLog.Core.Logger;

public class QueueConsumer(LogEntryQueue queue, IDbFactory db, IServiceProvider serviceProvider) : BackgroundService
{
    private readonly LogEntryQueue _queue = queue;
    private readonly IDbFactory _db = db;
    private readonly IServiceProvider _serviceProvider = serviceProvider;
    private LogEntryDelegate? _pipeline;
    public new Task? ExecuteTask { get; private set; }

    private LogEntryDelegate Pipeline
    {
        get
        {
            if (_pipeline == null)
            {
                static async Task terminal(LogEntryContext context)
                {
                    var dbContext = context.Services.GetRequiredService<ILoggingDbContext>();
                    dbContext.LogEntries.Add(context.Entry);
                    await dbContext.SaveChangesAsync(context.CancellationToken);
                }
                var components = _serviceProvider.GetServices<LogEntryPipelineComponent>();
                _pipeline = ShambleLogBuilder.Build(components.Select(c => c.Component), terminal);
            }
            return _pipeline;
        }
    }

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        await base.StartAsync(cancellationToken);
        // After base.StartAsync, the ExecuteAsync task is available via BackgroundService
        // We need to capture it for test assertions
        ExecuteTask = base.ExecuteTask;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var entry in _queue.Reader.ReadAllAsync(stoppingToken))
            {
                await using var scope = _serviceProvider.CreateAsyncScope();
                var context = new LogEntryContext(entry, scope.ServiceProvider, stoppingToken);
                await Pipeline(context);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Drain remaining entries after cancellation
            while (_queue.Reader.TryRead(out var entry))
            {
                await using var scope = _serviceProvider.CreateAsyncScope();
                var context = new LogEntryContext(entry, scope.ServiceProvider, CancellationToken.None);
                await Pipeline(context);
            }
        }
        catch (Exception)
        {
            throw;
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _queue.Complete();
        await base.StopAsync(cancellationToken);

        if (ExecuteTask != null)
        {
            await ExecuteTask;
        }
    }
}

internal sealed record LogEntryPipelineComponent(Func<LogEntryDelegate, LogEntryDelegate> Component);
