using Microsoft.Extensions.Logging;
using System.Runtime.CompilerServices;

namespace ShambleLog.Core;

public class TraceIdProvider
{
    private readonly Lock _sync = new();
    private long _currentId = Random.Shared.Next(1, 1001);
    private DateOnly _date = DateOnly.FromDateTime(DateTime.UtcNow);

    public string NextId()
    {
        DateOnly date;
        long id;
        lock (_sync)
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            if (today > _date)
            {
                _date = today;
                _currentId = Random.Shared.Next(1, 1001);
            }

            date = _date;
            id = ++_currentId;
        }

        var randomChars = GenerateRandomString(3);
        return $"{date:yyyyMMdd}-{randomChars}-{id:000000}";
    }

    public IDisposable? Start<T>(ILogger<T> logger, Action<Dictionary<string, object>>? configureScope = null, [CallerMemberName] string? methodName = null)
    {
        var scopeDictionary = new Dictionary<string, object>
        {
            ["TraceId"] = NextId(),
            ["MethodName"] = methodName ?? "Unknown",
            ["TypeName"] = typeof(T).FullName ?? "Unknown"
        };

        configureScope?.Invoke(scopeDictionary);
        
        return logger.BeginScope(scopeDictionary);
    }

    private static string GenerateRandomString(int length)
    {
        const string chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
        return new string([.. Enumerable.Range(0, length).Select(_ => chars[Random.Shared.Next(chars.Length)])]);
    }
}