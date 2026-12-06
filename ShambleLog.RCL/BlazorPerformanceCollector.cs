using System.Diagnostics.Metrics;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace ShambleLog.RCL;

public sealed class BlazorPerformanceCollector : IDisposable
{
    private const string ComponentsMeter = "Microsoft.AspNetCore.Components";
    private const string LifecycleMeter = "Microsoft.AspNetCore.Components.Lifecycle";
    private const string CircuitsMeter = "Microsoft.AspNetCore.Components.Server.Circuits";
    private const int MaximumMeasurements = 20_000;
    private readonly object _gate = new();
    private readonly TimeProvider _timeProvider;
    private readonly Queue<Measurement> _measurements = new();
    private MeterListener? _listener;
    private long _activeCircuits;
    private long _connectedCircuits;

    public BlazorPerformanceCollector(TimeSpan window, TimeProvider timeProvider)
    {
        if (window <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(window), "The rolling window must be greater than zero.");
        ArgumentNullException.ThrowIfNull(timeProvider);

        Window = window;
        _timeProvider = timeProvider;
    }

    public TimeSpan Window { get; }

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (_listener is not null)
            return Task.CompletedTask;

        var listener = new MeterListener
        {
            InstrumentPublished = (instrument, meterListener) =>
            {
                if (IsSupported(instrument))
                    meterListener.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<double>(OnMeasurement);
        listener.SetMeasurementEventCallback<int>(OnMeasurement);
        listener.SetMeasurementEventCallback<long>(OnMeasurement);
        listener.Start();
        _listener = listener;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        Interlocked.Exchange(ref _listener, null)?.Dispose();
        return Task.CompletedTask;
    }

    public BlazorPerformanceSnapshot GetSnapshot()
    {
        lock (_gate)
        {
            PruneMeasurements();
            var measurements = _measurements.ToArray();
            return new BlazorPerformanceSnapshot(
                _timeProvider.GetUtcNow(),
                Window,
                _activeCircuits,
                _connectedCircuits,
                Aggregate(measurements, MeasurementKind.EventDuration),
                Aggregate(measurements, MeasurementKind.ParameterDuration),
                Aggregate(measurements, MeasurementKind.RenderDuration),
                Aggregate(measurements, MeasurementKind.RenderSize),
                AggregateRoutes(measurements));
        }
    }

    public void Dispose() => Interlocked.Exchange(ref _listener, null)?.Dispose();

    private static bool IsSupported(Instrument instrument) =>
        instrument.Meter.Name switch
        {
            ComponentsMeter => instrument.Name is
                "aspnetcore.components.navigate" or
                "aspnetcore.components.handle_event.duration",
            LifecycleMeter => instrument.Name is
                "aspnetcore.components.update_parameters.duration" or
                "aspnetcore.components.render_diff.duration" or
                "aspnetcore.components.render_diff.size",
            CircuitsMeter => instrument.Name is
                "aspnetcore.components.circuit.active" or
                "aspnetcore.components.circuit.connected",
            _ => false
        };

    private void OnMeasurement(Instrument instrument, double value, ReadOnlySpan<KeyValuePair<string, object?>> tags, object? state)
    {
        var kind = instrument.Name switch
        {
            "aspnetcore.components.handle_event.duration" => MeasurementKind.EventDuration,
            "aspnetcore.components.update_parameters.duration" => MeasurementKind.ParameterDuration,
            "aspnetcore.components.render_diff.duration" => MeasurementKind.RenderDuration,
            _ => (MeasurementKind?)null
        };

        if (kind is null)
            return;

        var component = GetTag(tags, "aspnetcore.components.type");
        if (component?.StartsWith("ShambleLog.RCL.", StringComparison.Ordinal) == true)
            return;

        AddMeasurement(new Measurement(
            _timeProvider.GetUtcNow(),
            kind.Value,
            value * 1000,
            FormatName(component, GetTag(tags, "code.function.name"), GetTag(tags, "aspnetcore.components.attribute.name")),
            GetTag(tags, "error.type") is not null));
    }

    private void OnMeasurement(Instrument instrument, int value, ReadOnlySpan<KeyValuePair<string, object?>> tags, object? state)
    {
        if (instrument.Name == "aspnetcore.components.render_diff.size")
            AddMeasurement(new Measurement(_timeProvider.GetUtcNow(), MeasurementKind.RenderSize, value, "Diff elements", false));
    }

    private void OnMeasurement(Instrument instrument, long value, ReadOnlySpan<KeyValuePair<string, object?>> tags, object? state)
    {
        switch (instrument.Name)
        {
            case "aspnetcore.components.navigate":
                AddMeasurement(new Measurement(_timeProvider.GetUtcNow(), MeasurementKind.Navigation, value,
                    GetTag(tags, "aspnetcore.components.route") ?? "(unknown route)", false));
                break;
            case "aspnetcore.components.circuit.active":
                UpdateCircuitCount(active: true, value);
                break;
            case "aspnetcore.components.circuit.connected":
                UpdateCircuitCount(active: false, value);
                break;
        }
    }

    private void AddMeasurement(Measurement measurement)
    {
        lock (_gate)
        {
            PruneMeasurements();
            _measurements.Enqueue(measurement);
            while (_measurements.Count > MaximumMeasurements)
                _measurements.Dequeue();
        }
    }

    private void UpdateCircuitCount(bool active, long delta)
    {
        lock (_gate)
        {
            if (active)
                _activeCircuits = Math.Max(0, _activeCircuits + delta);
            else
                _connectedCircuits = Math.Max(0, _connectedCircuits + delta);
        }
    }

    private void PruneMeasurements()
    {
        var oldest = _timeProvider.GetUtcNow() - Window;
        while (_measurements.TryPeek(out var measurement) && measurement.Timestamp < oldest)
            _measurements.Dequeue();
    }

    private static BlazorPerformanceAggregate[] Aggregate(Measurement[] measurements, MeasurementKind kind) =>
        measurements
            .Where(measurement => measurement.Kind == kind)
            .GroupBy(measurement => measurement.Name)
            .Select(group => CreateAggregate(group.Key, group.Select(measurement => measurement.Value), group.Count(measurement => measurement.IsError)))
            .OrderByDescending(aggregate => aggregate.P95)
            .ToArray();

    private static BlazorPerformanceAggregate CreateAggregate(string name, IEnumerable<double> values, int failures)
    {
        var sorted = values.Order().ToArray();
        return new BlazorPerformanceAggregate(
            name,
            sorted.Length,
            sorted.Average(),
            sorted[Math.Max(0, (int)Math.Ceiling(sorted.Length * 0.95) - 1)],
            sorted[^1],
            failures);
    }

    private static BlazorPerformanceRoute[] AggregateRoutes(Measurement[] measurements) =>
        measurements
            .Where(measurement => measurement.Kind == MeasurementKind.Navigation)
            .GroupBy(measurement => measurement.Name)
            .Select(group => new BlazorPerformanceRoute(group.Key, group.Sum(measurement => (long)measurement.Value)))
            .OrderByDescending(route => route.Count)
            .ToArray();

    private static string FormatName(string? component, string? method, string? attribute)
    {
        var parts = new[] { component, method, attribute is null ? null : $"@{attribute}" }
            .Where(part => !string.IsNullOrWhiteSpace(part));
        var name = string.Join(" · ", parts);
        return string.IsNullOrEmpty(name) ? "(unknown)" : name;
    }

    private static string? GetTag(ReadOnlySpan<KeyValuePair<string, object?>> tags, string name)
    {
        foreach (var tag in tags)
        {
            if (tag.Key == name && tag.Value is not null)
                return Convert.ToString(tag.Value, CultureInfo.InvariantCulture);
        }
        return null;
    }

    private enum MeasurementKind
    {
        EventDuration,
        ParameterDuration,
        RenderDuration,
        RenderSize,
        Navigation
    }

    private sealed record Measurement(
        DateTimeOffset Timestamp,
        MeasurementKind Kind,
        double Value,
        string Name,
        bool IsError);
}

public sealed record BlazorPerformanceAggregate(string Name, int Count, double Average, double P95, double Maximum, int Failures);

public sealed record BlazorPerformanceRoute(string Route, long Count);

public sealed record BlazorPerformanceSnapshot(
    DateTimeOffset CapturedAt,
    TimeSpan Window,
    long ActiveCircuits,
    long ConnectedCircuits,
    IReadOnlyList<BlazorPerformanceAggregate> EventHandlers,
    IReadOnlyList<BlazorPerformanceAggregate> ParameterUpdates,
    IReadOnlyList<BlazorPerformanceAggregate> RenderDurations,
    IReadOnlyList<BlazorPerformanceAggregate> RenderSizes,
    IReadOnlyList<BlazorPerformanceRoute> Navigations);

internal sealed class BlazorPerformanceHostedService(BlazorPerformanceCollector collector) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => collector.StartAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => collector.StopAsync(cancellationToken);
}

public static class BlazorPerformanceServiceCollectionExtensions
{
    public static IServiceCollection TrackBlazorPerformance(this IServiceCollection services, TimeSpan window)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (window <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(window), "The rolling window must be greater than zero.");

        services.TryAddSingleton<TimeProvider>(TimeProvider.System);
        services.TryAddSingleton(serviceProvider =>
            new BlazorPerformanceCollector(window, serviceProvider.GetRequiredService<TimeProvider>()));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, BlazorPerformanceHostedService>());
        return services;
    }
}
