using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ShambleLog.Core.Entities;
using ShambleLog.Core.Queries;
using ShambleLog.PostgreSQL;
using ShambleLog.PostgreSQL.Configurations;

namespace ShambleLog.Core.Tests;

[TestClass]
public sealed class PostgreSQLLogQueryTests
{
    [TestMethod]
    public void FilterProperties_TranslatesInclusionAndExclusionToCaseInsensitiveJsonbQueries()
    {
        using var db = new PostgreSQLContext(new DbContextOptionsBuilder<PostgreSQLContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused").Options);
        var query = new ExposedPostgreSQLLogQuery(db);
        var (filtered, clientFilter) = query.Apply(db.LogEntries,
        [
            ("TraceId", JsonSerializer.SerializeToElement("abc"), false),
            ("Method", JsonSerializer.SerializeToElement("Get"), true)
        ]);

        var sql = filtered.ToQueryString();
        Assert.AreEqual(2, sql.Split("jsonb_each").Length - 1);
        Assert.AreEqual(2, sql.Split("lower(p.key)").Length - 1);
        Assert.AreEqual(2, sql.Split("lower(p.value #>> ARRAY[]::text[])").Length - 1);
        StringAssert.Contains(sql, "NOT IN");
        StringAssert.Contains(sql, "TraceId");
        StringAssert.Contains(sql, "abc");
        StringAssert.Contains(sql, "Method");
        StringAssert.Contains(sql, "Get");
        Assert.IsNull(clientFilter);
    }

    [TestMethod]
    public async Task ExecuteAsync_TranslatesShorthandToStringContainment()
    {
        await using var db = new PostgreSQLContext(new DbContextOptionsBuilder<PostgreSQLContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused").Options);
        var query = new CapturingPostgreSQLLogQuery(db);
        var criteria = new ShambleLog.Core.Queries.LogQuery.Criteria { PropertiesContain = "UserId:123, Method:-Get" };

        await Assert.ThrowsExactlyAsync<FilterCapturedException>(() => query.ExecuteAsync(criteria, 0, 10));
        StringAssert.Contains(query.Sql!, "jsonb_each");
        StringAssert.Contains(query.Sql!, "jsonb_typeof(p.value) = 'string'");
        StringAssert.Contains(query.Sql!, "lower(p.value #>> ARRAY[]::text[])");
        StringAssert.Contains(query.Sql!, "UserId");
        StringAssert.Contains(query.Sql!, "123");
        StringAssert.Contains(query.Sql!, "NOT IN");
        StringAssert.Contains(query.Sql!, "Method");
        StringAssert.Contains(query.Sql!, "Get");
    }

    [TestMethod]
    public async Task ExecuteAsync_TranslatesExistenceAndValueFiltersToJsonbOperators()
    {
        await using var db = new PostgreSQLContext(new DbContextOptionsBuilder<PostgreSQLContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused").Options);
        var query = new CapturingPostgreSQLLogQuery(db);
        var criteria = new ShambleLog.Core.Queries.LogQuery.Criteria { PropertiesContain = "Method:Post, UserId, TraceId" };

        await Assert.ThrowsExactlyAsync<FilterCapturedException>(() => query.ExecuteAsync(criteria, 0, 10));
        Assert.AreEqual(3, query.Sql!.Split("jsonb_each").Length - 1);
        Assert.AreEqual(3, query.Sql!.Split("lower(p.key)").Length - 1);
        Assert.AreEqual(1, query.Sql!.Split("jsonb_typeof(p.value) = 'string'").Length - 1);
        StringAssert.Contains(query.Sql!, "UserId");
        StringAssert.Contains(query.Sql!, "TraceId");
        StringAssert.Contains(query.Sql!, "Post");
    }

    [TestMethod]
    public void ApplyCriteria_TranslatesCaseInsensitiveTextFilters()
    {
        using var db = new PostgreSQLContext(new DbContextOptionsBuilder<PostgreSQLContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused").Options);
        var criteria = new LogQuery.Criteria
        {
            CategoryContains = "CaT%_",
            TemplateContains = "!TeM%_",
            MessageContains = "MeS%_"
        };
        var sql = LogQuery.ApplyCriteria(db.LogEntries, criteria).ToQueryString();

        StringAssert.Contains(sql, "lower(e.\"Category\")");
        StringAssert.Contains(sql, "lower(e.\"Template\")");
        StringAssert.Contains(sql, "lower(e.\"Message\")");
        StringAssert.Contains(sql, "NOT");
    }

    [TestMethod]
    public void FilterProperties_QuotesMappedIdentifiersInRawSql()
    {
        using var db = new RenamedPostgreSQLContext(new DbContextOptionsBuilder<RenamedPostgreSQLContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused").Options);
        var (filtered, _) = new ExposedPostgreSQLLogQuery(db).Apply(db.LogEntries,
            [("Method", JsonSerializer.SerializeToElement("Get"), false)]);

        var sql = filtered.ToQueryString();
        StringAssert.Contains(sql, "\"log{schema}\".\"Ent\"\"ries\"");
        StringAssert.Contains(sql, "e.\"Prop{erties}\"");
    }

    private sealed class FilterCapturedException : Exception;

    private sealed class CapturingPostgreSQLLogQuery(ILoggingDbContext db) : PostgreSQLLogQuery(db)
    {
        public string? Sql { get; private set; }

        protected override (IQueryable<LogEntry> Query, Func<LogEntry, bool>? ClientFilter) FilterProperties(
            IQueryable<LogEntry> query, (string Key, JsonElement Value, bool Exclude)[] properties)
        {
            Assert.AreEqual(JsonValueKind.String, properties[0].Value.ValueKind);
            Sql = base.FilterProperties(query, properties).Query.ToQueryString();
            throw new FilterCapturedException();
        }
    }

    private sealed class ExposedPostgreSQLLogQuery(ILoggingDbContext db) : PostgreSQLLogQuery(db)
    {
        public (IQueryable<LogEntry> Query, Func<LogEntry, bool>? ClientFilter) Apply(
            IQueryable<LogEntry> query, (string Key, JsonElement Value, bool Exclude)[] properties) =>
            FilterProperties(query, properties);
    }

    private sealed class PostgreSQLContext(DbContextOptions<PostgreSQLContext> options) : DbContext(options), ILoggingDbContext
    {
        public DbSet<LogEntry> LogEntries { get; set; } = null!;
        public DbSet<CategoryLevel> LogCategoryLevels { get; set; } = null!;
        public DbSet<SavedSearch> SavedSearches { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.ApplyConfiguration(new LogEntryConfiguration());
            modelBuilder.ApplyConfiguration(new CategoryLevelConfiguration());
            modelBuilder.ApplyConfiguration(new EFCoreEntryConfiguration());
            modelBuilder.ApplyConfiguration(new SavedSearchesConfiguration());
        }
    }

    private sealed class RenamedPostgreSQLContext(DbContextOptions<RenamedPostgreSQLContext> options) : DbContext(options), ILoggingDbContext
    {
        public DbSet<LogEntry> LogEntries { get; set; } = null!;
        public DbSet<CategoryLevel> LogCategoryLevels { get; set; } = null!;
        public DbSet<SavedSearch> SavedSearches { get; set; } = null!;

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.ApplyConfiguration(new LogEntryConfiguration());
            modelBuilder.Entity<LogEntry>().ToTable("Ent\"ries", "log{schema}");
            modelBuilder.Entity<LogEntry>().Property(entry => entry.Properties).HasColumnName("Prop{erties}");
        }
    }
}
