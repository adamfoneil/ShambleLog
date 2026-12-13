using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ShambleLog.Core.Entities;
using System.Globalization;

namespace ShambleLog.Core;

public sealed class ShambleLogLoggerProvider(LogEntryQueue queue, IEnumerable<IdentityUserEnricher> identityEnrichers, IOptions<LoggerFilterOptions>? filterOptions = null) : ILoggerProvider, ISupportExternalScope
{
    private readonly LogEntryQueue _queue = queue;
    private readonly IdentityUserEnricher? _identityEnricher = identityEnrichers.FirstOrDefault();
    private IExternalScopeProvider _scopeProvider = new LoggerExternalScopeProvider();
    private readonly LogLevel _minimumLevel = GetGlobalMinimumLevel(filterOptions?.Value);

    public ILogger CreateLogger(string categoryName) => new ShambleLogLogger(categoryName, _queue, () => _scopeProvider, _identityEnricher);

    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopeProvider = scopeProvider;

    public void Dispose() { }

    private static LogLevel GetGlobalMinimumLevel(LoggerFilterOptions? options)
    {
        if (options is null)
            return LogLevel.Information;
        var rule = options.Rules.FirstOrDefault(r => r.ProviderName is null && r.CategoryName is null);
        return rule?.LogLevel ?? LogLevel.Information;
    }

    private static bool IsShambleLogInternalCategory(string categoryName) =>
        categoryName.StartsWith("ShambleLog.Core", StringComparison.OrdinalIgnoreCase);

    private sealed class ShambleLogLogger(string categoryName, LogEntryQueue queue, Func<IExternalScopeProvider> scopeProvider, IdentityUserEnricher? identityEnricher) : ILogger
    {
        private bool _hasLoggedLevelInfo;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => scopeProvider().Push(state);

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None && (!queue.SuppressLogging || !IsShambleLogInternalCategory(categoryName));

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
                return;

            if (!_hasLoggedLevelInfo && IsShambleLogInternalCategory(categoryName) && logLevel >= LogLevel.Debug)
            {
                _hasLoggedLevelInfo = true;
                this.LogDebug("ShambleLogLogger created for category {Category}. Note: IsEnabled always returns true at log creation time; actual level filtering happens at persistence via CategoryLevelGate.", categoryName);
            }

            ArgumentNullException.ThrowIfNull(formatter);

            var entry = new LogEntry
            {
                Timestamp = DateTime.UtcNow,
                Level = logLevel,
                Category = categoryName,
                Message = formatter(state, exception),
                Exception = exception?.ToString()
            };

            var scopes = new List<string>();
            scopeProvider().ForEachScope((scope, _) =>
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

            identityEnricher?.Enrich(entry);
            queue.Enqueue(entry);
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
