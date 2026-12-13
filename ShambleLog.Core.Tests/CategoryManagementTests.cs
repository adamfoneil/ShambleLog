using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ShambleLog.Core.Entities;
using ShambleLog.Core.Logger;
using ShambleLog.Core.Middleware;
using ShambleLog.Core.Queries;
using ShambleLog.RCL;

namespace ShambleLog.Core.Tests;

[TestClass]
public sealed class CategoryManagementTests
{
    [TestMethod]
    public async Task CategoryLevels_CreateEditRenameDeleteAndValidate()
    {
        await using var services = CreateServices();
        var gate = services.GetRequiredService<CategoryGate>();
        await gate.SaveAsync(new CategoryLevel { Category = "Default", Level = LogLevel.Information });
        await gate.SaveAsync(new CategoryLevel { Category = "Inventory", Level = LogLevel.Warning });
        await gate.SaveAsync(new CategoryLevel { Category = "Inventory.Queries", Level = LogLevel.Debug, IsTemporary = true });
        await gate.SaveAsync(new CategoryLevel { Category = "Inventory.Queries", Level = LogLevel.Information, IsTemporary = true }, "Inventory.Queries");
        Assert.IsTrue((await gate.ExecuteAsync()).Single(item => item.Category == "Inventory.Queries").IsTemporary);
        await gate.SaveAsync(new CategoryLevel { Category = "Inventory.Processes", Level = LogLevel.Error }, "Inventory");
        Assert.IsFalse((await gate.ExecuteAsync()).Any(item => item.Category == "Inventory"));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            gate.SaveAsync(new CategoryLevel { Category = "inventory.queries", Level = LogLevel.Warning }));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => gate.DeleteAsync("Default"));
        await gate.DeleteAsync("Inventory.Queries");
        CollectionAssert.AreEquivalent(new[] { "Default", "Inventory.Processes" }, (await gate.ExecuteAsync()).Select(item => item.Category).ToArray());
    }

    [TestMethod]
    public void CategorySummaryProjection_GroupsCategoriesAndPreservesFullNames()
    {
        var rules = new[]
        {
            new CategoryLevel { Category = "Default", Level = LogLevel.Information },
            new CategoryLevel { Category = "Inventory", Level = LogLevel.Warning },
            new CategoryLevel { Category = "Inventory.Queries", Level = LogLevel.Debug }
        };
        var summaries = new[]
        {
            new CategorySummaryQuery.Result { Category = "Default.Other", LevelCounts = new() { [LogLevel.Error] = 4 } },
            new CategorySummaryQuery.Result { Category = "Inventory", LevelCounts = new() { [LogLevel.Warning] = 1 } },
            new CategorySummaryQuery.Result { Category = "Inventory.Processes", LevelCounts = new() { [LogLevel.Warning] = 2 } },
            new CategorySummaryQuery.Result { Category = "InventoryExtra", LevelCounts = new() { [LogLevel.Information] = 1 } },
            new CategorySummaryQuery.Result { Category = "Other", LevelCounts = new() { [LogLevel.Information] = 1 } },
            new CategorySummaryQuery.Result { Category = "inventory.Queries", LevelCounts = new() { [LogLevel.Warning] = 2 } },
            new CategorySummaryQuery.Result { Category = "inventory.queries.Read", LevelCounts = new() { [LogLevel.Debug] = 3 } }
        };

        var projection = CategorySummaryProjection.Build(rules, summaries);
        CollectionAssert.AreEquivalent(
            new[] { "Default.Other", "Other" },
            projection.Single(group => group.CategoryLevel.Category == "Default").Summaries.Select(item => item.Result.Category).ToArray());

        var inventory = projection.Single(group => group.CategoryLevel.Category == "Inventory").Summaries;
        var process = inventory.Single(item => item.Result.Category == "Inventory.Processes");
        Assert.AreEqual("Processes", process.DisplayCategory);
        Assert.AreEqual(2, process.Result.LevelCounts[LogLevel.Warning]);
        var prefix = inventory.Single(item => item.Result.Category == "InventoryExtra");
        Assert.AreEqual("InventoryExtra", prefix.Result.Category);
        Assert.AreEqual("Extra", prefix.DisplayCategory);

        var queryGroup = projection.Single(group => group.CategoryLevel.Category == "Inventory.Queries");
        var querySummary = queryGroup.Summaries.Single(item => item.Result.Category == "inventory.queries.Read");
        Assert.AreEqual("Read", querySummary.DisplayCategory);
        Assert.AreEqual(3, querySummary.Result.LevelCounts[LogLevel.Debug]);
    }

    [TestMethod]
    [DataRow(LogLevel.Trace, "")]
    [DataRow(LogLevel.Debug, "Information")]
    [DataRow(LogLevel.Information, "Debug,Warning")]
    [DataRow(LogLevel.Warning, "Information")]
    [DataRow(LogLevel.Error, "")]
    [DataRow(LogLevel.Critical, "")]
    [DataRow(LogLevel.None, "")]
    public void CategorySummaryProjection_ProvidesOnlyAdjacentLiveLevelOptions(LogLevel level, string expected)
    {
        var rule = new CategoryLevel { Category = "Default", Level = level };
        var summary = new CategorySummaryQuery.Result { Category = "Observed" };

        var options = CategorySummaryProjection.Build([rule], [summary]).Single().Summaries.Single().LiveLevelOptions;
        var expectedLevels = expected.Length == 0
            ? Array.Empty<LogLevel>()
            : expected.Split(',').Select(Enum.Parse<LogLevel>).ToArray();
        CollectionAssert.AreEqual(expectedLevels, options);
    }

    [TestMethod]
    public async Task LiveCategoryLevel_CreatesTemporaryRuleAndPreservesExistingRules()
    {
        await using var services = CreateServices();
        var gate = services.GetRequiredService<CategoryGate>();
        await gate.SaveAsync(new CategoryLevel { Category = "Inventory", Level = LogLevel.Warning });
        await gate.SetCategoryLevelAsync("Inventory.Queries", LogLevel.Debug);
        var rules = await gate.ExecuteAsync();
        Assert.AreEqual(LogLevel.Warning, rules.Single(item => item.Category == "Inventory").Level);
        Assert.IsTrue(rules.Single(item => item.Category == "Inventory.Queries").IsTemporary);
        await gate.SetCategoryLevelAsync("inventory.queries", LogLevel.Information);
        await gate.SetCategoryLevelAsync("inventory", LogLevel.Error);
        rules = await gate.ExecuteAsync();
        Assert.AreEqual(LogLevel.Information, rules.Single(item => item.Category == "Inventory.Queries").Level);
        Assert.IsTrue(rules.Single(item => item.Category == "Inventory.Queries").IsTemporary);
        Assert.AreEqual(LogLevel.Error, rules.Single(item => item.Category == "Inventory").Level);
        Assert.IsFalse(rules.Single(item => item.Category == "Inventory").IsTemporary);
    }

    [TestMethod]
    [DataRow(QueryTrackingBehavior.TrackAll)]
    [DataRow(QueryTrackingBehavior.NoTracking)]
    [DataRow(QueryTrackingBehavior.NoTrackingWithIdentityResolution)]
    public async Task CategoryLevels_UpdatesPersistWithConfiguredTrackingBehavior(QueryTrackingBehavior trackingBehavior)
    {
        await using var services = CreateServices(trackingBehavior);
        var gate = services.GetRequiredService<CategoryGate>();
        await gate.SaveAsync(new CategoryLevel { Category = "Default", Level = LogLevel.Information });
        await gate.SaveAsync(new CategoryLevel { Category = "Inventory", Level = LogLevel.Warning });

        await gate.SaveAsync(new CategoryLevel { Category = "Default", Level = LogLevel.Error, IsTemporary = true }, "Default");
        var updated = (await gate.ExecuteAsync()).Single(item => item.Category == "Default");
        Assert.AreEqual(LogLevel.Error, updated.Level);
        Assert.IsTrue(updated.IsTemporary);

        await gate.SetCategoryLevelAsync("inventory", LogLevel.Debug);
        updated = (await gate.ExecuteAsync()).Single(item => item.Category == "Inventory");
        Assert.AreEqual(LogLevel.Debug, updated.Level);
        Assert.IsFalse(updated.IsTemporary);
    }

    [TestMethod]
    [DataRow(QueryTrackingBehavior.TrackAll)]
    [DataRow(QueryTrackingBehavior.NoTracking)]
    [DataRow(QueryTrackingBehavior.NoTrackingWithIdentityResolution)]
    public async Task CategoryRuleEditor_SavesRetentionAndPreservesItAcrossRenameAndLevelChanges(QueryTrackingBehavior trackingBehavior)
    {
        await using var services = CreateServices(trackingBehavior);
        var scopeFactory = services.GetRequiredService<IServiceScopeFactory>();
        var gate = services.GetRequiredService<CategoryGate>();
        var editor = new CategoryRuleEditor(scopeFactory, gate);

        await editor.SaveAsync(new CategoryLevel { Category = "Inventory", Level = LogLevel.Warning, RetentionDays = 30 });
        Assert.AreEqual(30, (await gate.ExecuteAsync()).Single().RetentionDays);
        await editor.SetRetentionDaysAsync("Inventory", 0);
        Assert.AreEqual(0, (await gate.ExecuteAsync()).Single().RetentionDays);
        await gate.SetCategoryLevelAsync("inventory", LogLevel.Debug);
        var rule = (await gate.ExecuteAsync()).Single();
        Assert.AreEqual(0, rule.RetentionDays);
        Assert.AreEqual(LogLevel.Debug, rule.Level);

        rule.Category = "Inventory.Renamed";
        await editor.SaveAsync(rule, "Inventory");
        rule = (await gate.ExecuteAsync()).Single();
        Assert.AreEqual("Inventory.Renamed", rule.Category);
        Assert.AreEqual(0, rule.RetentionDays);
        await editor.SetRetentionDaysAsync(rule.Category, null);
        Assert.IsNull((await gate.ExecuteAsync()).Single().RetentionDays);
        rule.RetentionDays = 7;
        await editor.SaveAsync(rule, rule.Category);
        Assert.AreEqual(7, (await gate.ExecuteAsync()).Single().RetentionDays);
    }

    [TestMethod]
    public async Task CategoryRuleEditor_RejectsInvalidRetentionAndInvalidCategoryChanges()
    {
        await using var services = CreateServices();
        var scopeFactory = services.GetRequiredService<IServiceScopeFactory>();
        var gate = services.GetRequiredService<CategoryGate>();
        var editor = new CategoryRuleEditor(scopeFactory, gate);
        await editor.SaveAsync(new CategoryLevel { Category = "Default", Level = LogLevel.Information, RetentionDays = 3 });
        await editor.SaveAsync(new CategoryLevel { Category = "Inventory", Level = LogLevel.Warning, RetentionDays = 5 });

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => editor.SetRetentionDaysAsync("Inventory", -1));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => editor.SetRetentionDaysAsync("Missing", 1));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => editor.SaveAsync(new CategoryLevel { Category = "Inventory", Level = LogLevel.Warning, RetentionDays = -1 }, "Inventory"));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => editor.SaveAsync(new CategoryLevel { Category = "inventory", Level = LogLevel.Warning }));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => editor.SaveAsync(new CategoryLevel { Category = "Other", Level = LogLevel.Warning }, "Default"));
        var rules = await gate.ExecuteAsync();
        Assert.AreEqual(2, rules.Length);
        Assert.AreEqual(3, rules.Single(item => item.Category == "Default").RetentionDays);
        Assert.AreEqual(5, rules.Single(item => item.Category == "Inventory").RetentionDays);
    }

    private static ServiceProvider CreateServices(QueryTrackingBehavior trackingBehavior = QueryTrackingBehavior.TrackAll)
    {
        var services = new ServiceCollection();
        var databaseName = Guid.NewGuid().ToString();
        services.AddDbContext<TestDbContext>(options => options.UseInMemoryDatabase(databaseName).UseQueryTrackingBehavior(trackingBehavior));
        services.AddScoped<ILoggingDbContext>(provider => provider.GetRequiredService<TestDbContext>());
        services.AddSingleton<IDbFactory>(provider => new DbContextFactory<TestDbContext>(provider));
        services.AddSingleton<CategoryGate>();
        return services.BuildServiceProvider();
    }

    private sealed class TestDbContext(DbContextOptions<TestDbContext> options) : DbContext(options), IEFCoreLoggingDbContext
    {
        public DbSet<LogEntry> LogEntries { get; set; } = null!;
        public DbSet<CategoryLevel> LogCategoryLevels { get; set; } = null!;
        public DbSet<EFCoreEntry> EFCoreEntries { get; set; } = null!;
        public DbSet<SavedSearch> SavedSearches { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<LogEntry>().Property(entry => entry.Properties)
                .HasConversion(
                    properties => JsonSerializer.Serialize(properties, (JsonSerializerOptions?)null),
                    json => JsonSerializer.Deserialize<Dictionary<string, object?>>(json, (JsonSerializerOptions?)null)!)
                .Metadata.SetValueComparer(TestDbContextHelper.CreatePropertiesValueComparer());
            modelBuilder.Entity<EFCoreEntry>().HasKey(entry => entry.LogEntryId);
        }
    }
}
