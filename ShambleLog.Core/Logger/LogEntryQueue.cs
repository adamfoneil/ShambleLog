using ShambleLog.Core.Entities;
using System.Threading.Channels;

namespace ShambleLog.Core.Logger;

public class LogEntryQueue(CategoryGate categoryGate)
{
    private static readonly AsyncLocal<bool> _isSavingLogEntries = new();    
    private int _closedWarningWritten;
    private readonly CategoryGate _categoryGate = categoryGate;

    private readonly Channel<LogEntry> _channel = Channel.CreateUnbounded<LogEntry>(new UnboundedChannelOptions
    {
        SingleReader = true,
        AllowSynchronousContinuations = false
    });

    internal static bool IsSavingLogEntries => _isSavingLogEntries.Value;

    internal static IDisposable SuppressInternalLogging()
    {
        var previous = _isSavingLogEntries.Value;
        _isSavingLogEntries.Value = true;
        return new SaveContextScope(previous);
    }

    private sealed class SaveContextScope(bool previous) : IDisposable
    {
        public void Dispose() => _isSavingLogEntries.Value = previous;
    }

    internal void Enqueue(LogEntry entry)
    {
        if (_categoryGate.IsSuppressed(entry.Category, entry.Level))
        {
            _categoryGate.TrackSuppression(entry.Category, entry.Level);
            return;
        }

        if (!_channel.Writer.TryWrite(entry) && Interlocked.Exchange(ref _closedWarningWritten, 1) == 0)
        {
            Console.Error.WriteLine("ShambleLog: the logging queue is closed; log entries cannot be persisted.");
        }            
    }

    internal ChannelReader<LogEntry> Reader => _channel.Reader;

    internal void Complete(Exception? error = null) => _channel.Writer.TryComplete(error);
}
