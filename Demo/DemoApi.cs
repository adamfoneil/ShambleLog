using Demo.Entities;
using Microsoft.EntityFrameworkCore;

namespace Demo;

public static class DemoApi
{
    public static void MapDemoApi(this WebApplication app)
    {
        app.MapGet("/api/demo/items", GetDemoItems)
            .WithName("GetDemoItems");

        app.MapPost("/api/demo/items", CreateDemoItem)
            .WithName("CreateDemoItem");

        app.MapDelete("/api/demo/clear", ClearDemoItems)
            .WithName("ClearDemoItems");
    }

    private static async Task<IResult> GetDemoItems(IDbContextFactory<ApplicationDbContext> contextFactory)
    {
        await using var context = await contextFactory.CreateDbContextAsync();
        var items = await context.DemoItems.ToListAsync();
        return Results.Ok(items);
    }

    private static async Task<IResult> CreateDemoItem(CreateDemoItemRequest request, IDbContextFactory<ApplicationDbContext> contextFactory)
    {
        await using var context = await contextFactory.CreateDbContextAsync();

        var item = new DemoItem
        {
            Name = request.Name,
            Description = request.Description
        };

        context.DemoItems.Add(item);
        await context.SaveChangesAsync();

        return Results.Created($"/api/demo/items/{item.Id}", item);
    }

    private static async Task<IResult> ClearDemoItems(IDbContextFactory<ApplicationDbContext> contextFactory)
    {
        await using var context = await contextFactory.CreateDbContextAsync();
        var items = await context.DemoItems.ToListAsync();
        context.DemoItems.RemoveRange(items);
        await context.SaveChangesAsync();
        return Results.Ok("Demo items cleared");
    }

    public sealed record CreateDemoItemRequest(string Name, string Description);
}
