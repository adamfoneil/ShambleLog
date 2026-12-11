using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using ShambleLog.Core;
using ShambleLog.Core.Entities;
using ShambleLog.Core.Queries;

namespace ShambleLog.PostgreSQL;

public class PostgreSQLLogQuery(ILoggingDbContext loggingDbContext) : LogQuery(loggingDbContext)
{
    private readonly DbSet<LogEntry> _logEntries = loggingDbContext.LogEntries;

    protected override (IQueryable<LogEntry> Query, Func<LogEntry, bool>? ClientFilter) FilterProperties(
        IQueryable<LogEntry> query, (string Key, JsonElement Value, bool Exclude)[] properties)
    {
        if (properties.Length == 0)
            return (query, null);

        var entityType = _logEntries.EntityType;
        var tableName = entityType.GetTableName()!;
        var schema = entityType.GetSchema();
        var table = schema is null ? Quote(tableName) : $"{Quote(schema)}.{Quote(tableName)}";
        var column = Quote(entityType.FindProperty(nameof(LogEntry.Properties))!
            .GetColumnName(StoreObjectIdentifier.Table(tableName, schema))!);

        foreach (var (Key, Value, Exclude) in properties)
        {
            var hasValue = Value.ValueKind != JsonValueKind.Undefined;
            var sql = $"SELECT e.* FROM {table} AS e WHERE EXISTS " +
                $"(SELECT 1 FROM jsonb_each(e.{column}) AS p WHERE lower(p.key) = lower({{0}})" +
                (hasValue ? " AND jsonb_typeof(p.value) = 'string' AND lower(p.value #>> ARRAY[]::text[]) = lower({1})" : "") + ")";
            var matches = hasValue
                ? _logEntries.FromSqlRaw(sql, Key, Value.GetString()!)
                : _logEntries.FromSqlRaw(sql, Key);
            query = Exclude
                ? query.Where(entry => !matches.Select(match => match.Id).Contains(entry.Id))
                : query.Where(entry => matches.Select(match => match.Id).Contains(entry.Id));
        }
        return (query, null);
    }

    private static string Quote(string identifier) =>
        $"\"{identifier.Replace("\"", "\"\"").Replace("{", "{{").Replace("}", "}}")}\"";
}
