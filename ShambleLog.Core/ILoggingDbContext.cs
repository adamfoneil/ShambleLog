using Microsoft.EntityFrameworkCore;
using ShambleLog.Core.Entities;

namespace ShambleLog.Core;

public interface ILoggingDbContext : IDisposable
{
    DbSet<LogEntry> LogEntries { get; set; }
    DbSet<CategoryLevel> LogCategoryLevels { get; set; }
    DbSet<SavedSearch> SavedSearches { get; set; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
