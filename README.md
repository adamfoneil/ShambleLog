# Motivation

When I was working on my Blazor Template, I wanted to integrate a log provider with a really nice consume experience, since that is what I feel is missing in the Serilog ecosystem. Yes, you can use Seq or Graylog or something along those lines. But those don't have the experience I'm looking for, and they run as standalone apps. I wanted to integrate a log viewer as a Razor Class Library for truly seamless integration with Blazor apps.

![img](ShambleLog-UI.png)

I wanted to be able to inspect EF Core query performance, raw SQL, tagging, and parameters (assuming you've turned on sensitive data logging).

![img](ShambleLog-UI-EFCore.png)

The other motivation is that I don't completely love Serilog's relational database integration with commonly used sinks. I wanted a more native EF Core experience, with a DbContext and migrations, so that I can use the same database provider as my app and have a more natural integration with my existing data model.

I made [Bramblelog](https://bramblelog.dev) as a cloud-native logging provider with the consume experience I was after, and to avoid having to configure log storage locally. But I felt that a cloud SaaS dependency was too heavy for a template, and a hard sell to begin with. So I made ShambleLog, a local logging provider that can be used with any .NET application.

# Walkthrough

ShambleLog is an `ILogger<T>` provider that writes structured logs to an EF Core context in the background. The optional Blazor viewer lets you search logs and manage category levels inside your application. The [Demo](https://github.com/adamfoneil/ShambleLog/tree/main/Demo) shows the pieces working together with PostgreSQL.

## Set up logging with PostgreSQL

The current source targets .NET 11 and EF Core 11. Install the [ShambleLog.Core](https://www.nuget.org/packages/ShambleLog.Core) and [ShambleLog.PostgreSQL](https://www.nuget.org/packages/ShambleLog.PostgreSQL) NuGet packages. `ShambleLog.PostgreSQL` is the only database provider currently implemented and depends on `Npgsql.EntityFrameworkCore.PostgreSQL` (the EF Core PostgreSQL provider). It supplies entity configurations and a query implementation, not a preconfigured context. Preview packages may require the `--prerelease` option when installing. The example below follows the Demo and enables optional EF Core command tracking.

### 1. Add the entities to your context

```csharp
using Microsoft.EntityFrameworkCore;
using ShambleLog.Core.Entities;
using ShambleLog.Core.Middleware;
using ShambleLog.PostgreSQL;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : DbContext(options), IEFCoreLoggingDbContext
{
    public DbSet<LogEntry> LogEntries { get; set; } = null!;
    public DbSet<CategoryLevel> LogCategoryLevels { get; set; } = null!;
    public DbSet<EFCoreEntry> EFCoreEntries { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ConfigureShambleLog();
    }
}
```

If you do not need command tracking, implement `ILoggingDbContext` from `ShambleLog.Core` instead of `IEFCoreLoggingDbContext`. `ConfigureShambleLog()` applies the PostgreSQL configurations for all three entities, so the `EFCoreEntry` entity remains in the model even when command tracking is disabled. The PostgreSQL configuration stores structured properties as `jsonb`; see the [reference](https://github.com/adamfoneil/ShambleLog/blob/main/REFERENCE.md#using-another-database-provider) for notes on other providers.

### 2. Register the context and provider

In `Program.cs`, configure the connection string through your normal configuration sources, and register the context before starting the host:

```csharp
using Microsoft.EntityFrameworkCore;
using ShambleLog.Core;
using ShambleLog.Core.Middleware;
using ShambleLog.PostgreSQL;

var connectionString = builder.Configuration.GetConnectionString("Local")
    ?? throw new InvalidOperationException("Connection string 'Local' is required.");

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseNpgsql(connectionString));
builder.Logging.AddShambleLog<ApplicationDbContext>(options =>
    options.TrackEFCoreQueries());
```

Omit the callback if you are not tracking EF Core commands. The Demo instead uses `AddDbContextFactory` and enables command tracking. For command entries to be recorded, `Microsoft.EntityFrameworkCore.Database.Command` at `Information` must pass the applicable filters and category rules.

### 3. Create the tables and write logs

Create and apply an EF Core migration for your application context **before starting the host**. ShambleLog initializes category rules at startup and requires the logging tables to exist. For example, with the appropriate design-time context configuration and a `dotnet-ef` version matching your EF Core packages:

```powershell
dotnet ef migrations add AddShambleLog --project YourApp --context ApplicationDbContext
dotnet ef database update --project YourApp --context ApplicationDbContext
```

Use your existing migrations instead if the logging entities are already included. Keep credentials out of source control. Once the host is running, use the standard logging API:

```csharp
logger.LogInformation("Processed order {OrderId}", orderId);
```

Category levels are seeded from `Logging:LogLevel` on startup, without overwriting existing database rules. The longest matching category prefix determines the database minimum level; upstream provider filters may also discard logs. The queue is in memory, not durable, and database failures can stop the background writer. See the [reference](https://github.com/adamfoneil/ShambleLog/blob/main/REFERENCE.md) for filtering, retention, middleware, and operational details. Avoid logging sensitive data.

### Optional features

Configure these on the same `AddShambleLog` call when needed:

```csharp
builder.Logging.AddShambleLog<ApplicationDbContext>(options => options
    .TrackEFCoreQueries()
    .WithRetentionPeriod(new RetentionPeriodOptions
    {
        DeleteAfter = TimeSpan.FromDays(30),
        Interval = TimeSpan.FromHours(1)
    })
    .WithHttpRequestLogging()
    .WithIdentityUser());
```

Retention, HTTP request logging, and identity capture are opt-in. The HTTP features apply to ASP.NET Core applications; request paths and user names may contain sensitive data. See the [reference](https://github.com/adamfoneil/ShambleLog/blob/main/REFERENCE.md) for their behavior and privacy considerations.

## Add the Blazor viewer

The viewer is optional. Install the [ShambleLog.RCL](https://www.nuget.org/packages/ShambleLog.RCL) NuGet package alongside the Core and PostgreSQL packages. The Demo is a source example; consuming applications should use the published packages rather than reference repository projects. Register Radzen and enable the viewer's query services in the same `AddShambleLog` call as in the Demo:

```csharp
using Radzen;
using ShambleLog.Core;
using ShambleLog.PostgreSQL;
using ShambleLog.RCL;

builder.Services.AddRadzenComponents();
builder.Logging.AddShambleLog<ApplicationDbContext>(options => options
    .TrackEFCoreQueries()
    .WithBlazorUI<PostgreSQLLogQuery>(builder.Services));
```

`WithBlazorUI` registers `PostgreSQLLogQuery` as `LogQuery` and registers the category, runner, summary, and EF Core metrics services. Add EF Core tracking only when using `IEFCoreLoggingDbContext`; omit `TrackEFCoreQueries()` when command tracking is not needed.

Add a Radzen theme and JavaScript to the app's HTML shell, and include `<RadzenContextMenu />` in the interactive layout. See [Demo's App.razor](https://github.com/adamfoneil/ShambleLog/blob/main/Demo/Components/App.razor) and [MainLayout.razor](https://github.com/adamfoneil/ShambleLog/blob/main/Demo/Components/Layout/MainLayout.razor) for the asset and layout setup. Ensure the viewer runs interactively (the Demo uses interactive server rendering) and protect the page with appropriate authorization: it can expose logs and change persistence levels.

The viewer uses Bootstrap 5.3 color-mode variables, including the shared Categories and EF Core accordion backgrounds, headings, and separators. Set `data-bs-theme="dark"` on the viewer or an ancestor to use Bootstrap's dark mode, and select a matching Radzen theme for the remaining Radzen controls. The consuming app is responsible for selecting the color mode, including any system-preference detection.

Add the viewer to a page:

```razor
@page "/logs"
@using ShambleLog.Core.Queries
@using ShambleLog.RCL
@inject CategoryLevelQuery CategoryLevelQuery
@inject ScopedQueryRunner Queries

<LogViewer CategoryLevelQuery="CategoryLevelQuery" Queries="Queries" EFCoreEnabled="true" />
```

`EFCoreEnabled` shows the EF Core metrics sidebar; use it with command tracking and `IEFCoreLoggingDbContext` as configured above. Otherwise omit the parameter. The viewer can filter logs by date, category, level, message, properties, and EF Core command details. Use the button at the left of the viewer's main area to collapse or expand the sidebar without clearing its state or the active filters.

Expand a log entry to view its properties. Use **+** to pin a property as a result column, or **Pin and filter** to pin it and add its displayed string value to the property filters without clearing other filters. The combined action is disabled for values the string filter syntax cannot represent, including non-string values and strings beginning with `-`.

The **Blocked Categories** sidebar panel shows categories observed by ShambleLog's database category-level gate on the current application instance since startup, including categories with no persisted logs. Search within the panel or click its **Refresh** button to update the list. Categories are grouped by their effective blocking rule, with the shared prefix omitted from their displayed names. Each row offers **Allow Information**, **Allow Debug**, or another observed blocked level. These actions update or create a specific category rule without lowering its parent rule; newly created rules are marked Temporary. Once a level is allowed it disappears from the blocked list. Previously rejected messages cannot be recovered, and these observations do not follow the viewer's date filters or include messages rejected before reaching ShambleLog.

## Run the Demo

Configure `ConnectionStrings:Local` for a reachable PostgreSQL database. The Demo's design-time context factory reads `Demo\appsettings.json` from the built output, not environment-specific configuration or environment variables; do not commit credentials. With `dotnet-ef` 11.0.0 installed, run from the repository root:

```powershell
dotnet ef migrations add InitialCreate --project Demo --startup-project Demo --context ApplicationDbContext
dotnet ef database update --project Demo --startup-project Demo --context ApplicationDbContext
dotnet run --project Demo
```

Creating a migration does not require a live database; applying it does. If you have already created the migration, skip the first command.

### Try a payment trace

On Home, click **Send payment** or **Simulate payment failure**. Both make a real browser POST to `api/payments` with a unique demo reference and an amount of 12.50; no real payment is made. The result shows the reference and either a receipt (HTTP 200) or the simulated error (HTTP 500).

Clear any previous viewer filters and click **Refresh** after the background writer has persisted the logs. Find the payment reference, then click **Trace by RequestId** on its log entry. The viewer shows the API request, service processing, acceptance or failure, and HTTP completion entries for that request in chronological order. If entries are missing, check that the `Demo` and `ShambleLog.Core.HttpRequestLog` categories allow `Information` logs.

## More information

See the [detailed reference](https://github.com/adamfoneil/ShambleLog/blob/main/REFERENCE.md) for custom providers, retention, HTTP logging, middleware, query syntax, category management, and writer behavior.
