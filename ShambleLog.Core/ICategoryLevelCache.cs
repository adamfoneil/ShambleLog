using ShambleLog.Core.Entities;

namespace ShambleLog.Core;

/// <summary>
/// Backward compatibility interface for queries and UI that expect category level caching
/// </summary>
public interface ICategoryLevelCache
{
    Task<IEnumerable<CategoryLevel>> GetRulesAsync(CancellationToken cancellationToken = default);
    void Invalidate();
}
