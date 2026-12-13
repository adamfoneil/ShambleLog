using Microsoft.Extensions.Hosting;
using ShambleLog.Core.Logger;

namespace ShambleLog.Core;

internal sealed class ShambleLogInitializer(CategoryGate categoryGate, LogEntryQueue queue) : IHostedService
{
    private readonly CategoryGate _categoryGate = categoryGate;
    private readonly LogEntryQueue _queue = queue;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await _categoryGate.InitializeAsync();
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _queue.Complete();
        return Task.CompletedTask;
    }
}
