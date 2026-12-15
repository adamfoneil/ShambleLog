using Microsoft.Extensions.Logging;
using ShambleLog.Core.Entities;
using System.Globalization;

namespace ShambleLog.Core.Logger;

public class LoggerProvider(CategoryGate categoryGate, LogEntryQueue queue, IEnumerable<IdentityUserEnricher> identityEnrichers) : ILoggerProvider, ISupportExternalScope
{
    private readonly CategoryGate _categoryGate = categoryGate;
    private readonly LogEntryQueue _queue = queue;
    private readonly IdentityUserEnricher? _identityEnricher = identityEnrichers.FirstOrDefault();
    private IExternalScopeProvider _scopeProvider = new LoggerExternalScopeProvider();

    public ILogger CreateLogger(string categoryName) => new ShambleLogger(categoryName, _categoryGate, _queue, () => _scopeProvider, _identityEnricher);

    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopeProvider = scopeProvider;

    public void Dispose() { }

    private sealed class ShambleLogger(string category, CategoryGate categoryGate, LogEntryQueue queue, Func<IExternalScopeProvider> scopeProvider, IdentityUserEnricher? identityEnricher) : ILogger
    {
        private readonly string _category = category;
        private readonly CategoryGate _categoryGate = categoryGate;
        private readonly LogEntryQueue _queue = queue;
        private readonly Func<IExternalScopeProvider> _scopeProvider = scopeProvider;
        private readonly IdentityUserEnricher? _identityEnricher = identityEnricher;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => _scopeProvider().Push(state);

        public bool IsEnabled(LogLevel logLevel)
        {
            if (logLevel == LogLevel.None)
                return false;

            if (LogEntryQueue.IsSavingLogEntries && _category.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal))
                return false;

            var effectiveLevel = _categoryGate.GetEffectiveLevel(_category);
            if (effectiveLevel is null || logLevel >= effectiveLevel)
                return true;

            if (!_category.StartsWith("Microsoft.", StringComparison.Ordinal))
                _categoryGate.TrackSuppression(_category, logLevel);
            return false;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
                return;

            ArgumentNullException.ThrowIfNull(formatter);

            var entry = new LogEntry
            {
                Timestamp = DateTime.UtcNow,
                Level = logLevel,
                Category = _category,
                Message = formatter(state, exception),
                Exception = exception?.ToString()
            };

            var scopes = new List<string>();
            _scopeProvider().ForEachScope((scope, _) =>
            {
                var formattedScope = Convert.ToString(scope, CultureInfo.InvariantCulture) ?? string.Empty;
                if (scope is IEnumerable<KeyValuePair<string, object?>> scopeProperties)
                {
                    if (formattedScope != scope.GetType().ToString())
                        scopes.Add(formattedScope);

                    foreach (var property in scopeProperties)
                    {
                        if (property.Key is not ("{OriginalFormat}" or "EventId" or "EventName" or "Scopes"))
                            entry.Properties[property.Key] = SnapshotValue(property.Value);
                    }
                }
                else
                    scopes.Add(formattedScope);
            }, scopes);

            var hasTemplate = false;
            if (state is IEnumerable<KeyValuePair<string, object?>> properties)
            {
                foreach (var property in properties)
                {
                    if (property.Key == "{OriginalFormat}")
                    {
                        entry.Template = Convert.ToString(property.Value, CultureInfo.InvariantCulture) ?? string.Empty;
                        hasTemplate = true;
                    }
                    else
                        entry.Properties[property.Key] = SnapshotValue(property.Value);
                }
            }

            if (!hasTemplate)
                entry.Template = entry.Message;

            if (eventId.Id != 0 || eventId.Name is not null)
            {
                entry.Properties["EventId"] = eventId.Id;
                if (eventId.Name is not null)
                    entry.Properties["EventName"] = eventId.Name;
            }

            if (scopes.Count > 0)
                entry.Properties["Scopes"] = scopes;

            _identityEnricher?.Enrich(entry);
            _queue.Enqueue(entry);
        }

        private static object? SnapshotValue(object? value) => value switch
        {
            null => null,
            float number when !float.IsFinite(number) => number.ToString(CultureInfo.InvariantCulture),
            double number when !double.IsFinite(number) => number.ToString(CultureInfo.InvariantCulture),
            string or bool or byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal => value,
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty
        };
    }
}
