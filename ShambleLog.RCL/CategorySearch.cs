using ShambleLog.Core.Queries;

namespace ShambleLog.RCL;

internal static class CategorySearch
{
    public static bool Matches(string category, string? search) =>
        string.IsNullOrWhiteSpace(search) || category.Contains(search, StringComparison.OrdinalIgnoreCase);

    public static CategorySummaryProjection.Rule[] Filter(CategorySummaryProjection.Rule[] groups, string? search)
    {
        if (string.IsNullOrWhiteSpace(search))
            return groups;

        return groups
            .Select(group => group with
            {
                Summaries = group.Summaries.Where(summary => Matches(summary.Result.Category, search)).ToArray()
            })
            .Where(group => Matches(group.CategoryLevel.Category, search) || group.Summaries.Length > 0)
            .ToArray();
    }
}
