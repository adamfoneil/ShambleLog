using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ShambleLog.Core.Entities;
using ShambleLog.Core.Logger;
using ShambleLog.RCL;

namespace ShambleLog.Core.Tests;

public sealed partial class CategoryManagementTests
{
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
}
