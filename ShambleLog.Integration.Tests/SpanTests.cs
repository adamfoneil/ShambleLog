using System.Text.Json;
using ShambleLog.Core.Entities;
using ShambleLog.Core.Queries;
using ShambleLog.RCL;

namespace ShambleLog.Core.Tests;

[TestClass]
public sealed class SpanTests
{
    [TestMethod]
    [DataRow("RequestId:request-1", true)]
    [DataRow("traceid:trace-1", true)]
    [DataRow("UserId:42, RequestId:request-1", true)]
    [DataRow(null, false)]
    [DataRow("", false)]
    [DataRow("RequestId", false)]
    [DataRow("UserId:42", false)]
    public void ShouldShowSpanGraph_RequiresCorrelationValueFilter(string? properties, bool expected)
    {
        Assert.AreEqual(expected, SpanHelper.ShouldShowSpanGraph(new LogQuery.Criteria { PropertiesContain = properties }));
    }

    [TestMethod]
    public void FromLogEntries_NormalizesDurationsInChronologicalOrder()
    {
        var first = Entry(1, "ElapsedMs", 100);
        var second = Entry(2, "Elapsed", JsonSerializer.SerializeToElement("0.3s"));

        var spans = SpanHelper.FromLogEntries([second, first]);

        CollectionAssert.AreEqual(new long[] { 1, 2 }, spans.Select(span => span.LogId).ToArray());
        Assert.AreEqual(0m, spans[0].Indent);
        Assert.AreEqual(25m, spans[0].Width);
        Assert.AreEqual(25m, spans[1].Indent);
        Assert.AreEqual(75m, spans[1].Width);
        Assert.AreEqual("300ms", spans[1].DurationWithUnits);
    }

    [TestMethod]
    public void FromLogEntries_UsesCumulativeScopeTimeWithoutDoubleCountingMissingValues()
    {
        var spans = SpanHelper.FromLogEntries([
            Entry(4, "ScopeElapsedMs", 400),
            Entry(3, "ScopeElapsedMs", 50),
            Entry(2, "Message", "No duration"),
            Entry(1, "ScopeElapsedMs", JsonSerializer.SerializeToElement(100))
        ]);

        CollectionAssert.AreEqual(new[] { 25m, 0m, 0m, 75m }, spans.Select(span => span.Width).ToArray());
        Assert.AreEqual(25m, spans[3].Indent);
    }

    [TestMethod]
    public void FromLogEntries_UsesEFCoreDurationAndHandlesLargeTotals()
    {
        var first = Entry(1, "Other", null);
        first.EFCoreEntry = new() { ElapsedMs = long.MaxValue };
        var spans = SpanHelper.FromLogEntries([first, Entry(2, "ElapsedMs", long.MaxValue)]);

        Assert.AreEqual(50m, spans[0].Width);
        Assert.AreEqual(50m, spans[1].Indent);
        Assert.AreEqual(50m, spans[1].Width);
    }

    [TestMethod]
    public void FromLogEntries_UsesHttpRequestDuration()
    {
        var spans = SpanHelper.FromLogEntries([
            Entry(1, "DurationMs", JsonSerializer.SerializeToElement(14.5))
        ]);

        Assert.AreEqual(100m, spans.Single().Width);
        Assert.AreEqual("14ms", spans.Single().DurationWithUnits);
    }

    [TestMethod]
    public void FromLogEntries_WithoutPositiveDurationsReturnsNoSpans()
    {
        Assert.IsEmpty(SpanHelper.FromLogEntries([]));
        Assert.IsEmpty(SpanHelper.FromLogEntries([
            Entry(1, "ElapsedMs", 0), Entry(2, "ElapsedMs", -10), Entry(3, "Other", null)
        ]));
    }

    [TestMethod]
    [DataRow("123", 123L)]
    [DataRow(" 12.5ms ", 12L)]
    [DataRow("1.5s", 1500L)]
    [DataRow("2m", 120000L)]
    [DataRow(null, 0L)]
    [DataRow("", 0L)]
    [DataRow("invalid", 0L)]
    [DataRow("-1", 0L)]
    [DataRow("NaN", 0L)]
    [DataRow("Infinity", 0L)]
    [DataRow("9223372036854775807s", 0L)]
    public void ParseElapsedMs_ParsesSupportedValuesAndRejectsInvalidDurations(string? raw, long expected)
    {
        Assert.AreEqual(expected, SpanHelper.ParseElapsedMs(raw));
    }

    private static LogEntry Entry(long id, string property, object? value) => new()
    {
        Id = id,
        Timestamp = DateTime.UnixEpoch.AddMilliseconds(id),
        Properties = new() { [property] = value }
    };
}
