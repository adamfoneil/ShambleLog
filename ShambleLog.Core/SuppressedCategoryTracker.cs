using Microsoft.Extensions.Logging;
using ShambleLog.Core.Logger;

namespace ShambleLog.Core;

/// <summary>
/// Wrapper around CategoryGate.SuppressionSnapshot for backward compatibility with tests
/// </summary>
public sealed class SuppressedCategoryTracker(CategoryGate categoryGate)
{
    private readonly CategoryGate _categoryGate = categoryGate;

    public Dictionary<(string, LogLevel), DateTime> Snapshot => _categoryGate.SuppressionSnapshot;
}
