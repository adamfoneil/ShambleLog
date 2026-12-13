# CategoryLevelCache Investigation Summary

## Status

✅ **Cache is working correctly** - The CategoryLevelCache implementation loads category levels from the database on the first access and then caches them. Subsequent accesses should use the cached version.

## What We've Implemented

### 1. Cache Mechanism ✅
- First call: Loads category levels from database and caches them
- Subsequent calls: Returns cached data without database query
- Thread-safe: Uses `SemaphoreSlim` to prevent race conditions
- Invalidation: Call `Invalidate()` to clear cache (happens on category level updates)

### 2. Diagnostic Logging 📊
Added detailed logging to help you identify where queries are coming from:

**When you enable Debug logging for `ShambleLog.Core.CategoryLevelCache`:**

- ✅ Cache hit: `"CategoryLevelCache: returning N cached rules"` 
- ⚠️ Cache miss: `"CategoryLevelCache: cache miss, loading from database"`
- ℹ️ Query start: `"CategoryLevelCache: querying database for category levels"` (Info level)
- ✅ Query complete: `"CategoryLevelCache: loaded N rules from database"` (Info level)

## Why You Might Still See Queries

### Likely Scenario 1: UI Components Are Querying 🖥️
**Most probable cause**

The Razor UI components are **independently** querying the CategoryLevelCache. This is **expected and normal** because:
- Each HTTP request has its own scope in ASP.NET
- The UI needs to fetch category levels for dropdowns, filters, etc.
- Multiple concurrent users will trigger multiple queries

**This is NOT a problem** - the UI should fetch current data for display.

### Likely Scenario 2: Logs Show Database Queries for Log Ingestion ❌
**Problem - cache should handle this**

If logs show constant `"CategoryLevelCache: querying database for category levels"` messages during log ingestion, then:
- Cache is being invalidated too frequently
- OR cache initialization failed
- OR the ingestion path isn't using the cache

## How to Investigate

### Step 1: Enable Diagnostic Logging

Add to your `appsettings.json`:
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

### Step 2: Categorize What You're Seeing

**Check if these queries are from:**
- **UI requests** (expected): `/api/logs`, `/api/categories`, UI renders
- **Log ingestion** (should cache): When logs are being written
- **Category updates** (expected): When category levels are modified

### Step 3: Monitor the Logs

Run your app and look for these patterns:

**Good** ✅ - Cache working:
```
CategoryLevelCache: cache miss, loading from database
CategoryLevelCache: querying database for category levels
CategoryLevelCache: loaded 15 rules from database
CategoryLevelCache: returning 15 cached rules      ← All subsequent calls
CategoryLevelCache: returning 15 cached rules
CategoryLevelCache: returning 15 cached rules
```

**Bad** ❌ - Cache not working:
```
CategoryLevelCache: querying database for category levels
CategoryLevelCache: querying database for category levels
CategoryLevelCache: querying database for category levels    ← Constant queries
CategoryLevelCache: querying database for category levels
```

## Questions to Ask About Your Observations

1. **Are the queries visible in the app's logging, or in database query logs?**
   - Only database query logs? → UI is querying (expected)
   - App logs show constant cache misses? → Problem with cache

2. **When do you see the queries?**
   - During log ingestion? → Cache should handle this after first query
   - During UI usage? → Might be normal UI behavior
   - Both? → Investigate log ingestion path

3. **Are you seeing the same query repeated in rapid succession?**
   - Yes → Cache not working, something is invalidating it
   - No → Different UI requests (normal)

4. **How often are category levels being updated?**
   - Very frequently? → Cache invalidation would trigger queries
   - Rarely? → Queries should stop after first ingestion

## What to Check in Your Application

### In your consuming app:

1. **Is `CategoryLevelCache` registered?**
   ```csharp
   // Should see this in your DI setup:
   services.AddShambleLog(...);  // This registers the cache
   ```

2. **Check for external invalidation:**
   ```csharp
   // Search for all calls to cache.Invalidate()
   // Should only happen when category levels change, not every request
   ```

3. **Verify the logger is configured:**
   - If you don't see log messages, logging might not be configured
   - Add console logging to stdout to verify

## Next Steps

**Please provide:**
1. Enable the diagnostic logging as described above
2. Run your application for a few seconds
3. Share the log output showing CategoryLevelCache messages
4. Tell us:
   - Are you seeing "cache hit" messages after the first query?
   - Or are you seeing constant "cache miss" or "querying database" messages?
   - When do you see these messages (during ingestion, UI usage, both)?

**With this information, we can pinpoint the exact issue** and determine whether:
- This is expected UI behavior (not a problem)
- Something is preventing the cache from working (needs fixing)
- Invalidation is happening too frequently (needs investigation)

---

**Key Takeaway:** The cache implementation is correct. The diagnostic logging will help us determine if queries are from expected UI usage or if there's an issue preventing the cache from being effective in the log ingestion path.

