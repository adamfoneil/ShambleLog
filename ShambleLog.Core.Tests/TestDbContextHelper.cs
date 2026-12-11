using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using ShambleLog.Core.Entities;

namespace ShambleLog.Core.Tests;

internal static class TestDbContextHelper
{
    public static ValueComparer<Dictionary<string, object?>> CreatePropertiesValueComparer() =>
        new(
            (left, right) => (left == null && right == null) || (left != null && right != null &&
                left.Count == right.Count &&
                left.OrderBy(x => x.Key).SequenceEqual(right.OrderBy(x => x.Key))),
            properties => properties.Aggregate(0, (hash, item) => HashCode.Combine(hash, item.Key, item.Value)),
            properties => new Dictionary<string, object?>(properties));
}
