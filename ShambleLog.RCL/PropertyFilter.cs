using System.Text.Json;

namespace ShambleLog.RCL;

internal static class PropertyFilter
{
    public static string? Create(string key, object? property)
    {
        var value = property switch
        {
            string text => text,
            JsonElement { ValueKind: JsonValueKind.String } element => element.GetString(),
            _ => null
        };
        // The query syntax treats a leading minus as exclusion, even inside quotes.
        if (value is null || value.StartsWith('-') || string.IsNullOrWhiteSpace(key) ||
            key != key.Trim() || key.IndexOfAny([':', ',', '"', '{', '}']) >= 0)
            return null;

        return $"{key}:{JsonSerializer.Serialize(value)}";
    }

    public static string Append(string? expression, string filter) =>
        string.IsNullOrWhiteSpace(expression) ? filter : $"{expression}, {filter}";
}
