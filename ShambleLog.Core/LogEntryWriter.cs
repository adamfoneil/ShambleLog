using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ShambleLog.Core.Logger;

namespace ShambleLog.Core;

/// <summary>
/// Background service that persists log entries from the queue to the database.
/// Extends QueueConsumer for backward compatibility with existing tests.
/// </summary>
public sealed class LogEntryWriter(LogEntryQueue queue, IDbFactory db, IServiceProvider serviceProvider) : QueueConsumer(queue, serviceProvider)
{
    private double _ingestionRate;
    private long _successfulWrites;
    private long _processingTicks;

    public double IngestionRate => Volatile.Read(ref _ingestionRate);

    protected override void OnEntrySaved(TimeSpan processingTime)
    {
        var elapsedTicks = Interlocked.Add(ref _processingTicks, Math.Max(1, processingTime.Ticks));
        var successfulWrites = Interlocked.Increment(ref _successfulWrites);
        Volatile.Write(ref _ingestionRate, successfulWrites * (double)TimeSpan.TicksPerSecond / elapsedTicks);
    }
}
