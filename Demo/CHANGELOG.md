# ChangeTracker Logger Demo

This demo shows how to use the `ILogger<T>.ChangeTracker()` extension method from ShambleLog.Core to log the Entity Framework Core ChangeTracker debug view with preformatting.

## How It Works

The `ApplicationDbContext` overrides `SaveChangesAsync` to call `logger.ChangeTracker(this)` before saving changes:

```csharp
public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
{
	if (ChangeTracker.HasChanges())
	{
		logger.ChangeTracker(this);
	}

	return await base.SaveChangesAsync(cancellationToken);
}
```

This logs the ChangeTracker debug view (long or short) with the `/pre:{preformatted}` directive, which causes ShambleLog to display the content in a `<pre>` tag in the UI with proper formatting preserved.

## Demo Endpoints

The demo provides three endpoints to test the ChangeTracker logging:

### Create a Demo Item
```
POST /api/demo/items
Content-Type: application/json

{
  "name": "Example Item",
  "description": "A test item to trigger ChangeTracker logging"
}
```

This creates a new `DemoItem` and triggers `SaveChangesAsync`, which logs the ChangeTracker state.

### Get Demo Items
```
GET /api/demo/items
```

Lists all demo items created so far.

### Clear Demo Items
```
DELETE /api/demo/clear
```

Deletes all demo items.

## Viewing the Logs

After creating a demo item:

1. Run the Demo application
2. POST to `/api/demo/items` with a name and description
3. Navigate to the ShambleLog UI dashboard in the app
4. The ChangeTracker debug view will appear in the logs with preformatted display (marked with `/pre:true`)
5. You should see the entity state, property values, and navigation properties clearly formatted

## Log Output Example

When you create a demo item, the ChangeTracker logs will show something like:

```
DemoItem (Added)
  Id: <generated>
  Name: "Example Item"
  Description: "A test item to trigger ChangeTracker logging"
  CreatedAt: 2026-12-12T14:00:00Z
```

This output is logged at Debug level (or Information if Debug is disabled) with the `/pre:true` marker for proper formatting in the UI.
