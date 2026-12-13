using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using ShambleLog.Core.Entities;

namespace ShambleLog.Core.Logger;

public class QueueConsumer(LogEntryQueue queue, IDbFactory db) : BackgroundService
{
    private readonly LogEntryQueue _queue = queue;
    private readonly IDbFactory _db = db;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var entry in _queue.Reader.ReadAllAsync(stoppingToken))
            {
                using var context = _db.CreateDbContext();
                context.LogEntries.Add(entry);
                await context.SaveChangesAsync(stoppingToken);
            }
        }
        catch (Exception exc)
        {
            throw;
        }
    }
}
