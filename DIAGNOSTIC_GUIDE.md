# CategoryLevelCache Diagnostic Guide

## Overview

The `CategoryLevelCache` has been enhanced with diagnostic logging to help identify whether queries are coming from:
1. **Cache hits** (fast, no database query)
2. **Cache misses** (database query executed)
3. **UI components** (constantly querying the database)
4. **Log ingestion path** (should cache after first query)

## Diagnostic Logging Enabled

The cache now logs at different levels:

### Debug Level (verbose)
- **Cache hit**: `"CategoryLevelCache: returning {Count} cached rules"`
- **Cache miss**: `"CategoryLevelCache: cache miss, loading from database"`
- **Thread contention**: `"CategoryLevelCache: cache populated by another thread, returning {Count} rules"`

### Information Level (normal)
- **Database query starting**: `"CategoryLevelCache: querying database for category levels"`
- **Database query completed**: `"CategoryLevelCache: loaded {Count} rules from database"`

### Error Level
- **Query failure**: `"Failed to refresh CategoryLevelCache"`

## How to Investigate

### Step 1: Enable Debug Logging

Configure your application's logging to include Debug level for `ShambleLog.Core.CategoryLevelCache`:

**Example (appsettings.json):**
```json
{
  "Logging": {
	"LogLevel": {
	  "Default": "Information",
	  "ShambleLog.Core.CategoryLevelCache": "Debug"
	}
  }
}
```

**Example (console logging in Program.cs):**
```csharp
logging.SetMinimumLevel(LogLevel.Debug);
logging.AddConsole();
```

### Step 2: Monitor Log Output

Run your application and observe the logs:

**Expected behavior with cache working:**
1. First log ingestion:
   - `"CategoryLevelCache: cache miss, loading from database"`
   - `"CategoryLevelCache: querying database for category levels"`
   - `"CategoryLevelCache: loaded N rules from database"`

2. Subsequent log ingestions:
   - `"CategoryLevelCache: returning N cached rules"` (no database query)

3. UI requests (independent of ingestion):
   - `"CategoryLevelCache: returning N cached rules"` (hitting cache)

**If you see constant database queries:**
- This means either:
  - `Invalidate()` is being called frequently
  - The cache is not being used in the ingestion path
  - The UI is making separate requests (expected behavior)

### Step 3: Verify Cache Invalidation

Check if `Invalidate()` is being called unexpectedly:

Add this search to your consuming application:
```csharp
// Search for all calls to cache.Invalidate()
// This should only happen when category levels change, not on every log
```

### Step 4: Check Query Source

Monitor your database query logs/profiler to see:
1. How often `LogCategoryLevels` table is queried
2. When these queries occur (during log ingestion vs. UI requests)
3. Whether multiple identical queries happen in quick succession

**Note:** UI queries will naturally happen frequently if:
- Multiple users are viewing the logs
- The UI auto-refreshes
- Each UI request independently fetches category levels

## Expected Results

### Optimal Configuration
- **Log ingestion path**: After first ingestion, subsequent ingestions should NOT query the database
- **UI requests**: May query if cache expires or is invalidated, but should cache within a request
- **Cache invalidation**: Should only happen when category levels are updated

### Signs of Problems
1. **Constant queries during log ingestion**: Cache is not being used or is being invalidated
2. **Cache never loads**: The cache initialization failed or the application restarts frequently
3. **Stale data**: Cache invalidation isn't happening when category levels change

## If You Find Issues

1. **Check application startup**: Ensure `CategoryLevelCache` is registered in DI
2. **Check error logs**: Look for exceptions during cache initialization
3. **Verify cache is scoped correctly**: Should be singleton within the logger provider's lifetime
4. **Check for external cache invalidation**: Other components may be clearing the cache

## Disabling the Cache (for testing)

If you want to test with the cache disabled:

Replace the cache service with a no-op implementation:
```csharp
// In your configuration, instead of:
services.AddSingleton<ICategoryLevelCache, CategoryLevelCache>();

// Use:
services.AddSingleton<ICategoryLevelCache>(new NoOpCache());

class NoOpCache : ICategoryLevelCache
{
	public async Task<IReadOnlyList<CategoryLevel>> GetRulesAsync(CancellationToken cancellationToken)
	{
		// Always queries database
		return new List<CategoryLevel>();
	}

	public void Invalidate() { }
}
```

## Questions to Ask

When investigating why you're seeing queries:

1. **Are you looking at logs from the log ingestion path or the UI?**
   - The UI independently queries and caches for each request
   - This is expected behavior

2. **Are you seeing multiple different queries or the same query repeated?**
   - Different queries = different categories/filters
   - Repeated identical queries = cache not being used

3. **How often are you ingesting logs?**
   - If frequently, cache should mostly hit
   - If infrequently, queries may be normal

4. **Are category levels being updated frequently?**
   - If so, cache invalidation would trigger queries
   - Check if `Invalidate()` is called correctly during updates

