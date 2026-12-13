# ShambleLog Logger Level Diagnostic Logging

## Problem
The Demo ApplicationDbContext was showing an unexpected minimum log level of `Trace` when configured to `Info` level in the UI. This was confusing because developers checking `logger.IsEnabled(LogLevel.Trace)` would get `true`, but Trace logs wouldn't actually be persisted.

## Root Cause
ShambleLog uses a **two-stage filtering system**:

1. **Stage 1 (Log Creation)**: `ShambleLogLogger.IsEnabled()` - Called when developers check if a level is enabled
   - Currently always returns `true` for all levels (Trace and above) because `CategoryLevelFilterOptions` sets the provider-level filter to Trace
   - This allows all logs to be queued for processing

2. **Stage 2 (Persistence)**: `CategoryLevelGate.IsEnabledAsync()` - Called when logs are written to the database
   - Checks the database `CategoryLevel` rules (which reflect your UI settings)
   - Filters logs based on the configured minimum level per category
   - Logs below the minimum level are suppressed and never persisted

This design allows the system to:
- Accept all log levels at creation time (maximum flexibility)
- Apply configuration from the database (not just static config files)
- Track which logs are suppressed for diagnostics

## Changes Made

### 1. Enhanced `CategoryLevelInitializer` logging
**File**: `ShambleLog.Core/CategoryLevelInitializer.cs`

Added logging to show:
- Configured levels from `appsettings.json` during initialization
- Existing levels loaded from the database
- Conflicts between configuration and database settings

```csharp
logger.LogInformation("CategoryLevelInitializer: Loaded {Count} configured levels from appsettings. Configured: {Configured}",
	configured.Count, string.Join("; ", configured.Select(c => $"{c.Category}={c.Level}")));

logger.LogDebug("CategoryLevelInitializer: Found {Count} existing levels in database. Existing: {Existing}",
	existing.Count, string.Join("; ", existing.Select(e => $"{e.Category}={e.Level}")));
```

### 2. Enhanced `CategoryLevelGate` logging  
**File**: `ShambleLog.Core/LogEntryWriter.cs`

Added debug-level logging to show the filtering decision for each log entry:
- The category being evaluated
- The entry's log level
- The matched rule (if any)
- The minimum level being applied
- Whether the entry is enabled
- All available rules for context

```csharp
logger.LogDebug(
	"CategoryLevelGate evaluation: Category={Category}, EntryLevel={EntryLevel}, MatchedRule={MatchedRule}, MinimumLevel={MinimumLevel}, IsEnabled={IsEnabled}, AllRules=[{AllRules}]",
	entry.Category, entry.Level, rule?.Category ?? "(none)", minimumLevel, isEnabled, rulesInfo);
```

### 3. Added informational logging in `ShambleLogLogger`
**File**: `SlambleLog.Core/ShambleLogLoggerProvider.cs`

Added an informational log message on first use to explain the two-stage filtering:
```csharp
this.LogDebug("ShambleLogLogger created for category {Category}. Note: IsEnabled always returns true at log creation time; actual level filtering happens at persistence via CategoryLevelGate.", categoryName);
```

## How to Use These Diagnostics

### To see what levels are configured at startup:
Set your logging to `Information` or higher and check the output for:
```
CategoryLevelInitializer: Loaded 2 configured levels from appsettings. Configured: Default=Information; Microsoft.AspNetCore=Warning
```

### To see why a specific log is filtered:
Set logging to `Debug` level (or the specific category to Debug) and look for:
```
CategoryLevelGate evaluation: Category=Demo.ApplicationDbContext, EntryLevel=Trace, MatchedRule=Demo.ApplicationDbContext, MinimumLevel=Information, IsEnabled=False, AllRules=[Default=Information; Demo.ApplicationDbContext=Information; ...]
```

## Important Note
The `IsEnabled()` check at log creation time **does not reflect** the final filtering decision. It's intentionally permissive to allow the database-driven system to work. If you need to know the actual effective level for a category:

1. Check your UI's configured levels for that category
2. Or add a Debug-level log and watch for the CategoryLevelGate output to see the actual decision

## Testing the Diagnostics
To verify the diagnostic logging:

1. Set `Logging:LogLevel:Default` to `Debug` in `appsettings.json`
2. Run the application
3. Look for initialization logs showing configured levels
4. Create logs from ApplicationDbContext at various levels (Trace, Debug, Information, Warning, Error)
5. Check the CategoryLevelGate logs to see which ones are accepted/rejected
