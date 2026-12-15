using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ShambleLog.Core;
using ShambleLog.Core.Entities;
using ShambleLog.Core.Queries;
using ShambleLog.RCL;

namespace ShambleLog.Core.Tests;

[TestClass]
public sealed class PropertyFilterTests
{
    [TestMethod]
    [DataRow("20261203-HZF-000050")]
    [DataRow("hello, \"world\": \\path")]
    [DataRow(" leading and trailing ")]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("line\nbreak\tvalue")]
    public async Task Create_FiltersByExactStringValue(string value)
    {
        await using var db = new TestLoggingDbContext(
            new DbContextOptionsBuilder<TestLoggingDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        db.LogEntries.AddRange(
            new LogEntry { Id = 1, Properties = new() { ["TraceId"] = value, ["Method"] = "Get" } },
            new LogEntry { Id = 2, Properties = new() { ["TraceId"] = value + "other", ["Method"] = "Get" } },
            new LogEntry { Id = 3, Properties = new() { ["TraceId"] = value, ["Method"] = "Post" } });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var filter = PropertyFilter.Create("TraceId", value);
        Assert.IsNotNull(filter);
        Assert.AreEqual(filter, PropertyFilter.Create("TraceId", JsonSerializer.SerializeToElement(value)));
        var criteria = new LogQuery.Criteria { PropertiesContain = PropertyFilter.Append("Method:Get", filter) };
        var rows = await new ClientSideLogQuery(db).ExecuteAsync(criteria, 0, int.MaxValue);

        Assert.AreEqual(1L, Assert.ContainsSingle(rows).Id);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    public void Append_HandlesMissingExistingFilter(string? expression)
    {
        const string filter = "TraceId:\"20261203-HZF-000050\"";
        Assert.AreEqual(filter, PropertyFilter.Append(expression, filter));
    }

    [TestMethod]
    public void Create_RejectsValuesThatCannotBeFilteredAsStrings()
    {
        object?[] values = [null, 123, false, new[] { "value" }, new { Name = "value" }, "-excluded"];
        foreach (var value in values)
        {
            Assert.IsNull(PropertyFilter.Create("Key", value));
            Assert.IsNull(PropertyFilter.Create("Key", JsonSerializer.SerializeToElement(value)));
        }
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(" Key")]
    [DataRow("Key ")]
    [DataRow("Key:Other")]
    [DataRow("Key,Other")]
    [DataRow("Key\"Other")]
    [DataRow("{Key}")]
    public void Create_RejectsKeysThatCannotBeRepresented(string key)
    {
        Assert.IsNull(PropertyFilter.Create(key, "value"));
    }

    private sealed class TestLoggingDbContext(DbContextOptions<TestLoggingDbContext> options) : DbContext(options), ILoggingDbContext
    {
        public DbSet<LogEntry> LogEntries { get; set; } = null!;
        public DbSet<CategoryLevel> LogCategoryLevels { get; set; } = null!;
        public DbSet<SavedSearch> SavedSearches { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Ignore<EFCoreEntry>();
            modelBuilder.Entity<LogEntry>().Property(entry => entry.Properties)
                .HasConversion(
                    properties => JsonSerializer.Serialize(properties, (JsonSerializerOptions?)null),
                    json => JsonSerializer.Deserialize<Dictionary<string, object?>>(json, (JsonSerializerOptions?)null)!)
                .Metadata.SetValueComparer(TestDbContextHelper.CreatePropertiesValueComparer());
        }
    }
}
