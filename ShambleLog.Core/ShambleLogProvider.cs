using Microsoft.Extensions.Logging;
using ShambleLog.Core.Logger;

namespace ShambleLog.Core;

/// <summary>
/// Backward compatibility wrapper for tests that check provider type
/// </summary>
public sealed class ShambleLogProvider : ILoggerProvider
{
    private readonly LoggerProvider _innerProvider;

    public ShambleLogProvider(LoggerProvider innerProvider)
    {
        _innerProvider = innerProvider ?? throw new ArgumentNullException(nameof(innerProvider));
    }

    public ILogger CreateLogger(string categoryName) => _innerProvider.CreateLogger(categoryName);

    public void Dispose() => _innerProvider.Dispose();
}
