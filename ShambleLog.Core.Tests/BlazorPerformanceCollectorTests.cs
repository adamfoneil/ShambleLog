using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ShambleLog.RCL;

namespace ShambleLog.Core.Tests;

[TestClass]
public sealed class BlazorPerformanceCollectorTests
{
    [TestMethod]
    public async Task TrackBlazorPerformance_CollectsMetricsWithinRollingWindow()
    {
        var clock = new TestTimeProvider(new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero));
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(clock);
        services.TrackBlazorPerformance(TimeSpan.FromMinutes(5));
        services.TrackBlazorPerformance(TimeSpan.FromMinutes(1));

        using var provider = services.BuildServiceProvider();
        var collector = provider.GetRequiredService<BlazorPerformanceCollector>();
        Assert.AreSame(collector, provider.GetRequiredService<BlazorPerformanceCollector>());
        Assert.AreEqual(TimeSpan.FromMinutes(5), collector.Window);

        var hostedService = provider.GetServices<IHostedService>().Single();
        await hostedService.StartAsync(CancellationToken.None);
        try
        {
            using var components = new Meter("Microsoft.AspNetCore.Components");
            var events = components.CreateHistogram<double>("aspnetcore.components.handle_event.duration");
            var navigations = components.CreateCounter<long>("aspnetcore.components.navigate");
            var eventTags = new KeyValuePair<string, object?>[]
            {
                new("aspnetcore.components.type", "Demo.Pages.Home"),
                new("code.function.name", "SaveAsync"),
                new("aspnetcore.components.attribute.name", "onclick")
            };
            events.Record(0.1, eventTags);
            events.Record(0.3, eventTags.Concat([new("error.type", "System.InvalidOperationException")]).ToArray());
            navigations.Add(2, new KeyValuePair<string, object?>("aspnetcore.components.route", "/home"));

            using var lifecycle = new Meter("Microsoft.AspNetCore.Components.Lifecycle");
            lifecycle.CreateHistogram<double>("aspnetcore.components.update_parameters.duration")
                .Record(0.02, new KeyValuePair<string, object?>("aspnetcore.components.type", "Demo.Pages.Home"));
            lifecycle.CreateHistogram<double>("aspnetcore.components.render_diff.duration").Record(0.04);
            lifecycle.CreateHistogram<int>("aspnetcore.components.render_diff.size").Record(12);

            using var circuits = new Meter("Microsoft.AspNetCore.Components.Server.Circuits");
            circuits.CreateUpDownCounter<long>("aspnetcore.components.circuit.active").Add(3);
            circuits.CreateUpDownCounter<long>("aspnetcore.components.circuit.connected").Add(2);

            var initial = collector.GetSnapshot();
            var handler = initial.EventHandlers.Single();
            Assert.AreEqual(2, handler.Count);
            Assert.AreEqual(200, handler.Average, 0.001);
            Assert.AreEqual(300, handler.P95, 0.001);
            Assert.AreEqual(1, handler.Failures);
            Assert.AreEqual(2, initial.Navigations.Single().Count);
            Assert.AreEqual(3, initial.ActiveCircuits);
            Assert.AreEqual(2, initial.ConnectedCircuits);
            Assert.AreEqual(20, initial.ParameterUpdates.Single().Average, 0.001);
            Assert.AreEqual(40, initial.RenderDurations.Single().Average, 0.001);
            Assert.AreEqual(12, initial.RenderSizes.Single().Maximum, 0.001);

            clock.Advance(TimeSpan.FromMinutes(5).Add(TimeSpan.FromSeconds(1)));
            events.Record(0.5, eventTags);
            var current = collector.GetSnapshot();
            Assert.AreEqual(1, current.EventHandlers.Single().Count);
            Assert.AreEqual(500, current.EventHandlers.Single().Average, 0.001);
            Assert.AreEqual(0, current.Navigations.Count);
            Assert.AreEqual(3, current.ActiveCircuits);
        }
        finally
        {
            await hostedService.StopAsync(CancellationToken.None);
        }
    }

    private sealed class TestTimeProvider(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan amount) => _now += amount;
    }
}
