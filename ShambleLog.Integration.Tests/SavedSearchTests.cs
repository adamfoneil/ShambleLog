using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ShambleLog.Core.Entities;
using ShambleLog.Core.Queries;
using ShambleLog.RCL;

namespace ShambleLog.Core.Tests;

[TestClass]
public sealed class SavedSearchTests
{
    [TestMethod]
    public void BuildName_UsesOnlyCriteriaWithValues()
    {
        var criteria = new LogQuery.Criteria
        {
            Date = new DateOnly(2026, 12, 4),
            TimeExpression = " 30m ",
            CategoryContains = "Payments",
            Level = LogLevel.Error,
            MessageContains = "  ",
            PropertiesContain = "UserId:123"
        };

        Assert.AreEqual("date: 2026-12-04, time: 30m, category: Payments, level: Error, properties: UserId:123", SavedSearchQuery.BuildName(criteria));
        Assert.AreEqual("message: failed", SavedSearchQuery.BuildName(new LogQuery.Criteria { MessageContains = "failed" }));
    }

    [TestMethod]
    public void BuildName_TruncatesToMaxLength()
    {
        var name = SavedSearchQuery.BuildName(new LogQuery.Criteria { MessageContains = new string('x', 500) });
        Assert.AreEqual(SavedSearchQuery.MaxNameLength, name.Length);
        Assert.EndsWith("...", name);
    }

    [TestMethod]
    [DataRow("30m", true)]
    [DataRow("0930:asc", true)]
    [DataRow("asc", false)]
    [DataRow(" ASC ", false)]
    [DataRow("", false)]
    [DataRow(null, false)]
    public void HasTimeRange_IgnoresSortOnlyExpressions(string? expression, bool expected) =>
        Assert.AreEqual(expected, SavedSearchQuery.HasTimeRange(expression));

    [TestMethod]
    public void HasValues_IgnoresWhitespace()
    {
        Assert.IsFalse(SavedSearchQuery.HasValues(new LogQuery.Criteria { CategoryContains = " ", MessageContains = "" }));
        Assert.IsTrue(SavedSearchQuery.HasValues(new LogQuery.Criteria { Level = LogLevel.Warning }));
        Assert.IsTrue(SavedSearchQuery.HasValues(new LogQuery.Criteria { TemplateContains = "Order {Id}" }));
    }

    [TestMethod]
    public void SerializeAndDeserialize_RoundTripsCriteria()
    {
        var criteria = new LogQuery.Criteria
        {
            Date = new DateOnly(2026, 1, 2),
            TimeExpression = "1:2h",
            CategoryContains = "-Microsoft",
            Level = LogLevel.Critical,
            TemplateContains = "template",
            MessageContains = "message",
            PropertiesContain = "TraceId:\"a,b\""
        };

        var json = SavedSearchQuery.Serialize(criteria);
        Assert.DoesNotContain("ShowSpanGraph", json);
        var result = SavedSearchQuery.Deserialize(json)!;
        Assert.AreEqual(criteria.Date, result.Date);
        Assert.AreEqual(criteria.TimeExpression, result.TimeExpression);
        Assert.AreEqual(criteria.CategoryContains, result.CategoryContains);
        Assert.AreEqual(criteria.Level, result.Level);
        Assert.AreEqual(criteria.TemplateContains, result.TemplateContains);
        Assert.AreEqual(criteria.MessageContains, result.MessageContains);
        Assert.AreEqual(criteria.PropertiesContain, result.PropertiesContain);
        Assert.IsNull(SavedSearchQuery.Deserialize("not json"));
        Assert.IsNull(SavedSearchQuery.Deserialize(null));
    }

    [TestMethod]
    public async Task SaveListAndDelete_SortsByNameAndReplacesSameName()
    {
        await using var services = CreateServices();
        var query = new SavedSearchQuery(services.GetRequiredService<IServiceScopeFactory>());
        await query.SaveAsync(new LogQuery.Criteria { MessageContains = "timeout" });
        await query.SaveAsync(new LogQuery.Criteria { CategoryContains = "Payments" });
        await query.SaveAsync(new LogQuery.Criteria { CategoryContains = " Payments " });
        var longMessage = new string('x', 200);
        await query.SaveAsync(new LogQuery.Criteria { MessageContains = longMessage + "a" });
        await query.SaveAsync(new LogQuery.Criteria { MessageContains = longMessage + "b" });
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => query.SaveAsync(new LogQuery.Criteria()));

        var saved = await query.ExecuteAsync();
        Assert.HasCount(4, saved);
        CollectionAssert.AreEqual(new[] { "category: Payments", "message: timeout" }, saved.Select(item => item.Name).Where(name => !name.EndsWith("...")).ToArray());
        Assert.AreEqual("Payments", SavedSearchQuery.Deserialize(saved[0].Criteria)!.CategoryContains);
        CollectionAssert.AreEquivalent(new[] { longMessage + "a", longMessage + "b" },
            saved.Where(item => item.Name.EndsWith("...")).Select(item => SavedSearchQuery.Deserialize(item.Criteria)!.MessageContains).ToArray());

        await query.DeleteAsync(saved[0].Id);
        Assert.IsFalse((await query.ExecuteAsync()).Any(item => item.Name == "category: Payments"));
    }

    [TestMethod]
    public async Task HasResults_QueriesCurrentLogEntries()
    {
        await using var services = CreateServices();
        await using (var scope = services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<TestDbContext>();
            context.LogEntries.Add(new LogEntry { Timestamp = DateTime.UtcNow.AddMinutes(-5), Category = "Payments", Level = LogLevel.Error, Message = "failed" });
            context.LogEntries.Add(new LogEntry { Timestamp = DateTime.UtcNow.AddHours(-3), Category = "Orders", Level = LogLevel.Error, Message = "failed" });
            await context.SaveChangesAsync();
        }

        var query = new SavedSearchQuery(services.GetRequiredService<IServiceScopeFactory>());
        Assert.IsTrue(await query.HasResultsAsync(new LogQuery.Criteria { TimeExpression = "30m", CategoryContains = "Payments" }, 50));
        Assert.IsFalse(await query.HasResultsAsync(new LogQuery.Criteria { TimeExpression = "30m", CategoryContains = "Orders" }, 50));
        Assert.IsTrue(await query.HasResultsAsync(new LogQuery.Criteria { TimeExpression = "4h", CategoryContains = "Orders" }, 50));
    }

    private static ServiceProvider CreateServices()
    {
        var services = new ServiceCollection();
        var databaseName = Guid.NewGuid().ToString();
        services.AddDbContext<TestDbContext>(options => options.UseInMemoryDatabase(databaseName));
        services.AddScoped<ILoggingDbContext>(provider => provider.GetRequiredService<TestDbContext>());
        services.AddTransient<LogQuery, TestLogQuery>();
        return services.BuildServiceProvider();
    }

    private sealed class TestLogQuery(ILoggingDbContext db) : LogQuery(db)
    {
        protected override (IQueryable<LogEntry> Query, Func<LogEntry, bool>? ClientFilter) FilterProperties(
            IQueryable<LogEntry> query, (string Key, JsonElement Value, bool Exclude)[] properties) => (query, null);
    }

    private sealed class TestDbContext(DbContextOptions<TestDbContext> options) : DbContext(options), ILoggingDbContext
    {
        public DbSet<LogEntry> LogEntries { get; set; } = null!;
        public DbSet<CategoryLevel> LogCategoryLevels { get; set; } = null!;
        public DbSet<SavedSearch> SavedSearches { get; set; } = null!;

        protected override void OnModelCreating(ModelBuilder modelBuilder) =>
            modelBuilder.Entity<LogEntry>().Property(entry => entry.Properties)
                .HasConversion(
                    properties => JsonSerializer.Serialize(properties, (JsonSerializerOptions?)null),
                    json => JsonSerializer.Deserialize<Dictionary<string, object?>>(json, (JsonSerializerOptions?)null)!)
                .Metadata.SetValueComparer(TestDbContextHelper.CreatePropertiesValueComparer());
    }
}
