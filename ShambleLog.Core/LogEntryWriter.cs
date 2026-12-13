using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ShambleLog.Core.Logger;

namespace ShambleLog.Core;

/// <summary>
/// Background service that persists log entries from the queue to the database.
/// Extends QueueConsumer for backward compatibility with existing tests.
/// </summary>
public sealed class LogEntryWriter(LogEntryQueue queue, IDbFactory db, IServiceProvider serviceProvider) : QueueConsumer(queue, db, serviceProvider)
{
    private double _ingestionRate;

    public double IngestionRate => Volatile.Read(ref _ingestionRate);
}
