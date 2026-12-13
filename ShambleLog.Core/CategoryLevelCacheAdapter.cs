using Microsoft.EntityFrameworkCore;
using ShambleLog.Core.Entities;
using ShambleLog.Core.Logger;

namespace ShambleLog.Core;

internal sealed class CategoryLevelCacheAdapter(CategoryGate categoryGate, ILoggingDbContext dbContext) : ICategoryLevelCache
{
    private readonly CategoryGate _categoryGate = categoryGate;
    private readonly ILoggingDbContext _dbContext = dbContext;

    public async Task<IEnumerable<CategoryLevel>> GetRulesAsync(CancellationToken cancellationToken = default)
    {
        return await _dbContext.LogCategoryLevels.AsNoTracking().TagAsShambleLogInternal().ToListAsync(cancellationToken);
    }

    public void Invalidate()
    {
        // No-op; CategoryGate handles reloading on demand when changes are saved via its own methods
    }
}
