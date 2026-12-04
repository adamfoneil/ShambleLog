using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShambleLog.Core;
using ShambleLog.Core.Entities;
using ShambleLog.Core.Queries;

namespace ShambleLog.RCL;

public class SavedSearchQuery(IServiceScopeFactory scopeFactory)
{
    public const int MaxNameLength = 100;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        IgnoreReadOnlyProperties = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static bool HasValues(LogQuery.Criteria criteria) =>
        criteria.Date.HasValue || criteria.Level.HasValue ||
        !string.IsNullOrWhiteSpace(criteria.TimeExpression) || !string.IsNullOrWhiteSpace(criteria.CategoryContains) ||
        !string.IsNullOrWhiteSpace(criteria.TemplateContains) || !string.IsNullOrWhiteSpace(criteria.MessageContains) ||
        !string.IsNullOrWhiteSpace(criteria.PropertiesContain);

    public static string BuildName(LogQuery.Criteria criteria)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        List<string> parts = [];
        if (criteria.Date is { } date)
            parts.Add($"date: {date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}");
        Add("time", criteria.TimeExpression);
        Add("category", criteria.CategoryContains);
        if (criteria.Level is { } level)
            parts.Add($"level: {level}");
        Add("template", criteria.TemplateContains);
        Add("message", criteria.MessageContains);
        Add("properties", criteria.PropertiesContain);

        var name = string.Join(", ", parts);
        return name.Length <= MaxNameLength ? name : name[..(MaxNameLength - 3)] + "...";

        void Add(string label, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
                parts.Add($"{label}: {value.Trim()}");
        }
    }

    /// <summary>True when the time expression restricts the time range, i.e. it is more than a sort direction such as "asc".</summary>
    public static bool HasTimeRange(string? timeExpression)
    {
        var expression = timeExpression?.Trim() ?? "";
        if (expression.Equals("asc", StringComparison.OrdinalIgnoreCase))
            return false;
        if (expression.EndsWith(":asc", StringComparison.OrdinalIgnoreCase))
            expression = expression[..^4].Trim();
        return expression.Length > 0;
    }

    public static string Serialize(LogQuery.Criteria criteria) => JsonSerializer.Serialize(Normalize(criteria), JsonOptions);

    public static LogQuery.Criteria? Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        try
        {
            return JsonSerializer.Deserialize<LogQuery.Criteria>(json, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public async Task<SavedSearch[]> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ILoggingDbContext>();
        return await context.SavedSearches.AsNoTracking().OrderBy(item => item.Name)
            .TagAsShambleLogInternal().ToArrayAsync(cancellationToken);
    }

    /// <summary>Saves the criteria under a name derived from its values; saving identical criteria again updates the existing saved search.</summary>
    public async Task<SavedSearch> SaveAsync(LogQuery.Criteria criteria, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        if (!HasValues(criteria))
            throw new InvalidOperationException("Enter search criteria before saving.");

        var json = Serialize(criteria);
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ILoggingDbContext>();
        var saved = await context.SavedSearches.AsTracking().TagAsShambleLogInternal()
            .FirstOrDefaultAsync(item => item.Criteria == json, cancellationToken);
        if (saved is null)
        {
            saved = new SavedSearch { Criteria = json };
            context.SavedSearches.Add(saved);
        }
        saved.Name = BuildName(criteria);
        await context.SaveChangesAsync(cancellationToken);
        return saved;
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ILoggingDbContext>();
        var saved = await context.SavedSearches.TagAsShambleLogInternal()
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (saved is null)
            return;
        context.SavedSearches.Remove(saved);
        await context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Queries only the first page of results to indicate whether the criteria currently match any log entries.</summary>
    public async Task<bool> HasResultsAsync(LogQuery.Criteria criteria, int pageSize, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        await using var scope = scopeFactory.CreateAsyncScope();
        var query = scope.ServiceProvider.GetRequiredService<LogQuery>();
        var entries = await query.ExecuteAsync(criteria, 0, pageSize, cancellationToken);
        return entries.Length > 0;
    }

    private static LogQuery.Criteria Normalize(LogQuery.Criteria criteria) => new()
    {
        Date = criteria.Date,
        TimeExpression = Trim(criteria.TimeExpression),
        CategoryContains = Trim(criteria.CategoryContains),
        Level = criteria.Level,
        TemplateContains = Trim(criteria.TemplateContains),
        MessageContains = Trim(criteria.MessageContains),
        PropertiesContain = Trim(criteria.PropertiesContain)
    };

    private static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
