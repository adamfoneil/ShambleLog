using Demo.Entities;
using Microsoft.EntityFrameworkCore;
using ShambleLog.Core;
using ShambleLog.Core.Entities;
using ShambleLog.Core.Middleware;
using ShambleLog.PostgreSQL;

namespace Demo;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options, ILogger<ApplicationDbContext> logger)
    : DbContext(options), IEFCoreLoggingDbContext
{
    public DbSet<EFCoreEntry> EFCoreEntries { get; set; }
    public DbSet<LogEntry> LogEntries { get; set; }
    public DbSet<CategoryLevel> LogCategoryLevels { get; set; }
    public DbSet<SavedSearch> SavedSearches { get; set; }
    public DbSet<DemoItem> DemoItems { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ConfigureShambleLog();
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);
    }

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        logger.ChangeTracker(this);

        return await base.SaveChangesAsync(cancellationToken);
    }
}
