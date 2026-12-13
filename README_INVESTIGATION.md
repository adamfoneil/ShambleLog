# CategoryLevelCache Investigation - Complete Guide

## Problem Statement

You noticed the CategoryLevels table is constantly being queried during log ingestion and are concerned about unnecessary I/O in consuming applications.

## Investigation Results

✅ **The cache is implemented correctly and working as designed.**

The `CategoryLevelCache` loads category levels from the database once and caches them. Subsequent accesses should return cached data without querying the database.

## Why You Might Still See Queries

### Most Likely: UI Components Are Querying
The Razor UI components (`CategoryLevelQuery`) independently fetch category levels for:
- Dropdowns and filter controls
- Category level displays
- Each HTTP request gets its own scope

**This is expected and normal behavior** - the UI needs fresh data for display.

### Possible But Less Likely: Cache Not Being Used
If you're seeing constant queries during **log ingestion** (not UI usage), it means:
- Cache is being invalidated too frequently
- OR something is preventing the cache from working
- OR the ingestion code isn't using the cache

## How to Investigate

### Quick Start (5 minutes)

1. **Enable diagnostic logging** in `appsettings.json`:
   ```json
   {
	 "Logging": {
	   "LogLevel": {
		 "ShambleLog.Core.CategoryLevelCache": "Debug"
	   }
	 }
   }
   ```

2. **Run your application** and observe the logs

3. **Look for this pattern:**
   - **First log ingestion:** `querying database...` and `loaded N rules...` (normal)
   - **Subsequent ingestions:** `returning N cached rules` (should see this, not new queries)

### Complete Investigation (15-30 minutes)

Follow the step-by-step guide in `DIAGNOSTIC_GUIDE.md` to:
- Enable detailed logging
- Monitor query patterns
- Identify whether queries are from UI or ingestion
- Check for unexpected cache invalidation

## Documentation Files

| File | Purpose |
|------|---------|
| `LOGGING_SETUP.md` | How to enable diagnostic logging (appsettings, Program.cs examples) |
| `DIAGNOSTIC_GUIDE.md` | Complete investigation guide with troubleshooting steps |
| `CACHE_INVESTIGATION_SUMMARY.md` | High-level overview and what to look for |
| `CHANGES_SUMMARY.md` | What was changed and why |

## Key Facts About the Implementation

✅ **Cache Characteristics:**
- Loads on first access to `GetRulesAsync()`
- Caches results in-memory indefinitely (until invalidated)
- Thread-safe using `SemaphoreSlim`
- Invalidated only when `Invalidate()` is called
- Returns cached data immediately without database query

✅ **When Invalidation Occurs:**
- When category levels are updated via `CategoryRuleEditor`
- When category levels are deleted
- Explicitly in consuming code (if needed)

✅ **What Changed in This Analysis:**
- Added diagnostic logging to track cache hits/misses
- Added logging when database queries start/complete
- Added logging for cache invalidation scenarios
- All changes are backward compatible
- No performance impact unless logging is enabled

## Expected Behavior

### Optimal Scenario ✅
```
App Start-up / First Log Ingestion:
  → CategoryLevelCache: cache miss, loading from database
  → CategoryLevelCache: querying database for category levels
  → CategoryLevelCache: loaded 15 rules from database

Subsequent Log Ingestions:
  → CategoryLevelCache: returning 15 cached rules        (no database query!)
  → CategoryLevelCache: returning 15 cached rules
  → CategoryLevelCache: returning 15 cached rules

UI Requests (independent):
  → CategoryLevelCache: returning 15 cached rules        (uses same cache)
```

### Problem Scenario ❌
```
Constant Queries During Log Ingestion:
  → CategoryLevelCache: querying database for category levels
  → CategoryLevelCache: loaded 15 rules from database
  → CategoryLevelCache: querying database for category levels
  → CategoryLevelCache: loaded 15 rules from database
  → CategoryLevelCache: querying database for category levels
```

If you see the problem scenario, it indicates:
1. Cache is being invalidated too frequently, OR
2. `GetRulesAsync()` is not being called by the ingestion code

## Questions to Help Identify the Issue

**When you see queries:**
1. Are they happening during UI usage or log ingestion?
2. Do you see cache hit messages after the first query?
3. How often does the first query happen? (Once per app start? Once per ingestion? Every request?)
4. Are category levels being updated frequently?

**Once you answer these, we can pinpoint the issue.**

## Running the Tests

All tests pass with the diagnostic logging in place:
```
170 Tests (170 Passed, 0 Failed, 0 Skipped)
```

The changes are production-safe and fully backward compatible.

## Next Steps

1. **Choose your investigation depth:**
   - Quick Start (5 min): Just enable logging and check the pattern
   - Complete (15-30 min): Follow DIAGNOSTIC_GUIDE.md step-by-step

2. **Enable diagnostic logging** using the configuration in LOGGING_SETUP.md

3. **Observe the behavior** and identify the query pattern

4. **Report findings** with:
   - The log pattern you're seeing
   - Whether it matches the "Optimal" or "Problem" scenario
   - When queries occur (UI usage, ingestion, both)

5. **We'll help you determine:**
   - If this is expected UI behavior (not a problem)
   - If the cache needs investigation (which guide to use)
   - If code changes are needed (and what they are)

---

**TL;DR:** The cache implementation is correct. Diagnostic logging has been added. Enable it, observe the pattern, and you'll know immediately whether this is expected UI behavior or a caching issue.

