# Setting Up Diagnostic Logging - Quick Start

## Fastest Way to See Cache Diagnostics

### Option 1: appsettings.json (Recommended)

Add this to your `appsettings.json`:

```json
{
  "Logging": {
	"LogLevel": {
	  "Default": "Information",
	  "ShambleLog.Core.CategoryLevelCache": "Debug"
	},
	"Console": {
	  "IncludeScopes": true
	}
  }
}
```

Then run your app - you should see cache logs in the console output.

### Option 2: appsettings.Development.json

If you only want this during development:

```json
{
  "Logging": {
	"LogLevel": {
	  "ShambleLog.Core.CategoryLevelCache": "Debug"
	}
  }
}
```

### Option 3: Programmatic Configuration (Program.cs)

If you configure logging in code:

```csharp
var builder = WebApplicationBuilder.CreateBuilder(args);

builder.Logging
	.SetMinimumLevel(LogLevel.Debug)
	.AddConsole()
	.AddFilter("ShambleLog.Core.CategoryLevelCache", LogLevel.Debug);

// Or for all ShambleLog components:
builder.Logging
	.SetMinimumLevel(LogLevel.Debug)
	.AddConsole()
	.AddFilter("ShambleLog", LogLevel.Debug);

var app = builder.Build();
```

### Option 4: .NET 8+ Structured Logging

```csharp
var builder = WebApplicationBuilder.CreateBuilder(args);

builder.Logging
	.ClearProviders()
	.AddConsole(options => options.IncludeScopes = true)
	.SetMinimumLevel(LogLevel.Debug);

builder.Services.Configure<LoggerFilterOptions>(options =>
{
	options.AddFilter("ShambleLog.Core.CategoryLevelCache", LogLevel.Debug);
});

var app = builder.Build();
```

## What to Look For

### Good Signs ✅
```
info: ShambleLog.Core.CategoryLevelCache[0]
	  CategoryLevelCache: querying database for category levels
info: ShambleLog.Core.CategoryLevelCache[0]
	  CategoryLevelCache: loaded 15 rules from database
dbug: ShambleLog.Core.CategoryLevelCache[0]
	  CategoryLevelCache: returning 15 cached rules
dbug: ShambleLog.Core.CategoryLevelCache[0]
	  CategoryLevelCache: returning 15 cached rules
```

**After the first query, you should see "returning X cached rules" on subsequent requests.**

### Bad Signs ❌
```
info: ShambleLog.Core.CategoryLevelCache[0]
	  CategoryLevelCache: querying database for category levels
info: ShambleLog.Core.CategoryLevelCache[0]
	  CategoryLevelCache: loaded 15 rules from database
info: ShambleLog.Core.CategoryLevelCache[0]
	  CategoryLevelCache: querying database for category levels
info: ShambleLog.Core.CategoryLevelCache[0]
	  CategoryLevelCache: loaded 15 rules from database
```

**If you see constant "querying database" messages, the cache is not working.**

## Troubleshooting No Logs Appearing

**If you don't see any CategoryLevelCache messages:**

1. **Check log provider is added:**
   ```csharp
   builder.Logging.AddConsole();  // or AddDebug(), AddFile(), etc.
   ```

2. **Check minimum level isn't too high:**
   ```csharp
   builder.Logging.SetMinimumLevel(LogLevel.Debug);  // Need at least Debug for cache logs
   ```

3. **Restart the application after config changes**

4. **Check if ShambleLog is actually being used:**
   - Add a log message elsewhere to verify logging works
   - Try `logger.LogInformation("Test message")` to verify logging setup

## Capturing Logs to File

To capture logs to a file for analysis:

### Using Serilog (Recommended for Production)

```bash
dotnet add package Serilog
dotnet add package Serilog.AspNetCore
dotnet add package Serilog.Sinks.File
```

```csharp
using Serilog;

var builder = WebApplicationBuilder.CreateBuilder(args);

Log.Logger = new LoggerConfiguration()
	.MinimumLevel.Debug()
	.WriteTo.Console()
	.WriteTo.File("logs/app-.txt", 
		rollingInterval: RollingInterval.Day,
		fileSizeLimitBytes: 1_000_000,
		retainedFileCountLimit: 3,
		outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext} {Message:lj}{NewLine}{Exception}")
	.CreateLogger();

builder.Host.UseSerilog();

var app = builder.Build();
```

### Using Built-in File Logging

```csharp
builder.Logging
	.AddConsole()
	.AddFile("logs/app.log");  // May require additional configuration
```

## Example: Running with Diagnostics

```bash
# Run with environment variable to enable debug logging
set ASPNETCORE_ENVIRONMENT=Development
dotnet run

# Or with environment variable for logging level
set LogLevel__ShambleLog__Core__CategoryLevelCache=Debug
dotnet run
```

## What to Report to Us

Once you have logging configured, run your application and **save the log output**. 

Then tell us:

1. **How often you see cache queries during log ingestion** (once per ingestion cycle, or constantly?)
2. **Whether you see cache hit messages** (after first query)
3. **The exact log messages** showing the pattern

**Example data format:**
```
=== First Log Ingestion ===
CategoryLevelCache: cache miss, loading from database
CategoryLevelCache: querying database for category levels
CategoryLevelCache: loaded 15 rules from database

=== Second Log Ingestion (5 seconds later) ===
CategoryLevelCache: returning 15 cached rules

=== Third Log Ingestion (5 seconds later) ===
CategoryLevelCache: returning 15 cached rules
```

This tells us the cache is working correctly.

---

**Once you have diagnostic output, we can determine if:**
- ✅ The cache is working as intended
- ❌ Something is clearing the cache unexpectedly
- 🔍 The queries are from UI components (normal behavior)
- ⚠️ There's a configuration issue preventing cache use

