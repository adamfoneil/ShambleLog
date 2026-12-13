using Microsoft.Extensions.Logging;
using ShambleLog.Core.Logger;

namespace ShambleLog.Core;

/// <summary>
/// Internal bridge that wraps LoggerProvider as an ILoggerProvider for DI registration
/// </summary>
internal sealed class LoggerProviderBridge(CategoryGate categoryGate, LogEntryQueue queue, IEnumerable<IdentityUserEnricher> identityEnrichers) : ILoggerProvider
{
    private readonly LoggerProvider _innerProvider = new(categoryGate, queue, identityEnrichers);

    public ILogger CreateLogger(string categoryName) => _innerProvider.CreateLogger(categoryName);

    public void Dispose() => _innerProvider.Dispose();
}
