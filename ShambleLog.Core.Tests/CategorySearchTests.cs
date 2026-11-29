using ShambleLog.Core.Entities;
using ShambleLog.Core.Queries;
using ShambleLog.RCL;

namespace ShambleLog.Core.Tests;

[TestClass]
public sealed class CategorySearchTests
{
    [TestMethod]
    public void Filter_MatchesFullCategoryNamesAndPreservesParentRules()
    {
        var groups = CategorySummaryProjection.Build(
            [new CategoryLevel { Category = "Default" }, new CategoryLevel { Category = "Inventory" }, new CategoryLevel { Category = "EmptyRule" }],
            [new CategorySummaryQuery.Result { Category = "Other.Reader" },
             new CategorySummaryQuery.Result { Category = "Inventory.Reader" },
             new CategorySummaryQuery.Result { Category = "Inventory.Writer" }]);

        var readers = CategorySearch.Filter(groups, "rEAdER");
        CollectionAssert.AreEqual(new[] { "Default", "Inventory" }, readers.Select(group => group.CategoryLevel.Category).ToArray());
        CollectionAssert.AreEqual(new[] { "Other.Reader", "Inventory.Reader" }, readers.SelectMany(group => group.Summaries).Select(summary => summary.Result.Category).ToArray());

        var rule = CategorySearch.Filter(groups, "emptyrule");
        Assert.AreEqual("EmptyRule", rule.Single().CategoryLevel.Category);
        Assert.AreEqual(0, rule.Single().Summaries.Length);

        Assert.AreEqual(0, CategorySearch.Filter(groups, "missing").Length);
        CollectionAssert.AreEqual(groups, CategorySearch.Filter(groups, ""));
        CollectionAssert.AreEqual(groups, CategorySearch.Filter(groups, null));
        CollectionAssert.AreEqual(groups, CategorySearch.Filter(groups, "  "));
    }

    [TestMethod]
    public void Matches_FiltersBlockedCategoryNamesCaseInsensitively()
    {
        string[] blocked = ["Inventory.Reader", "Inventory.Writer", "Other.Reader"];

        CollectionAssert.AreEqual(new[] { "Inventory.Reader", "Other.Reader" }, blocked.Where(category => CategorySearch.Matches(category, "READER")).ToArray());
        CollectionAssert.AreEqual(blocked, blocked.Where(category => CategorySearch.Matches(category, "")).ToArray());
        Assert.IsFalse(CategorySearch.Matches(blocked[0], "missing"));
    }
}
