using System.Text.Json;
using Demo;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ShambleLog.Core.Queries;

namespace ShambleLog.Core.Tests;

public sealed partial class HttpLoggingTests
{
    [TestMethod]
    [DataRow(false, "demo-order")]
    [DataRow(true, "demo-order")]
    [DataRow(true, "demo-order\r\nforged log")]
    [Timeout(15000, CooperativeCancellation = true)]
    public async Task PaymentApi_LogsChronologicalRequestTrace(bool shouldThrow, string reference)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseKestrel().UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Logging.SetMinimumLevel(LogLevel.Information);
        builder.Logging.AddShambleLog<TestDbContext>(shamble => shamble.WithHttpRequestLogging());
        var infrastructureCategories = new HashSet<string>(StringComparer.Ordinal)
        {
            "Microsoft.EntityFrameworkCore.Infrastructure",
            "Microsoft.EntityFrameworkCore.ChangeTracking",
            "Microsoft.EntityFrameworkCore.Update",
            "Microsoft.Hosting.Lifetime",
            "Microsoft.Extensions.Hosting.Internal.Host",
            "ShambleLog.Core.ShambleLogInitializer"
        };
        builder.Logging.AddFilter<LoggerProviderBridge>((category, _) =>
            category is null || !infrastructureCategories.Contains(category));
        var databaseName = Guid.NewGuid().ToString();
        builder.Services.AddDbContext<TestDbContext>(options => options.UseInMemoryDatabase(databaseName));
        builder.Services.AddTransient<FakePaymentService>();
        await using var app = builder.Build();
        app.MapPaymentApi();
        await app.StartAsync(testContext.CancellationToken);
        using var client = CreateClient(app);
        using var response = await client.PostAsync($"/api/payments?throw={shouldThrow}",
            new StringContent(JsonSerializer.Serialize(new PaymentRequest(reference, 12.50m)),
                System.Text.Encoding.UTF8, "application/json"),
            testContext.CancellationToken);
        Assert.AreEqual(shouldThrow ? System.Net.HttpStatusCode.InternalServerError : System.Net.HttpStatusCode.OK,
            response.StatusCode);
        app.Services.GetRequiredService<ILogger<HttpLoggingTests>>().LogInformation("Outside payment");
        await app.StopAsync(testContext.CancellationToken);

        var entries = await ReadEntriesAsync(app);
        var body = entries.Single(entry => entry.Template.StartsWith("Fake payment request"));
        var requestId = Property(body, "RequestId").GetString();
        Assert.IsFalse(string.IsNullOrWhiteSpace(requestId));
        StringAssert.Contains(Property(body, "RequestBody").GetString()!, "demo-order");
        Assert.AreEqual(shouldThrow, Property(body, "Throw").GetBoolean());
        var service = entries.Single(entry => entry.Template.StartsWith("Processing fake payment"));
        var completion = entries.Single(entry => entry.Template.StartsWith("HTTP {Method}"));
        Assert.AreEqual(requestId, Property(service, "RequestId").GetString());
        Assert.AreEqual(JsonSerializer.Serialize(reference), Property(service, "Reference").GetString());
        Assert.IsFalse(service.Message.Contains('\r') || service.Message.Contains('\n'));
        Assert.AreEqual(requestId, Property(completion, "RequestId").GetString());
        Assert.AreEqual(shouldThrow ? 500 : 200, Property(completion, "StatusCode").GetInt32());
        Assert.IsFalse(completion.Properties.ContainsKey("RequestBody"));
        Assert.IsFalse(entries.Single(entry => entry.Message == "Outside payment").Properties.ContainsKey("RequestId"));
        var result = entries.Single(entry => entry.Template.StartsWith(shouldThrow
            ? "Fake payment failed" : "Fake payment accepted"));
        Assert.AreEqual(requestId, Property(result, "RequestId").GetString());
        Assert.AreEqual(shouldThrow ? LogLevel.Error : LogLevel.Information, result.Level);
        if (shouldThrow)
        {
            StringAssert.Contains(result.Exception!, "Simulated payment failure");
            Assert.IsFalse(result.Message.Contains('\r') || result.Message.Contains('\n'));
        }

        await using var scope = app.Services.CreateAsyncScope();
        var query = new ClientSideLogQuery(scope.ServiceProvider.GetRequiredService<TestDbContext>());
        var trace = await query.ExecuteAsync(new() { PropertiesContain = $"RequestId:{requestId}", TimeExpression = "asc" },
            0, 1000, testContext.CancellationToken);
        Assert.IsTrue(trace.All(entry => Property(entry, "RequestId").GetString() == requestId));
        CollectionAssert.AreEqual(new[] { body.Id, service.Id, result.Id, completion.Id },
            trace.Where(entry => entry.Category is "Demo.PaymentApi" or "Demo.FakePaymentService"
                or "ShambleLog.Core.HttpRequestLog").Select(entry => entry.Id).ToArray());
        CollectionAssert.AreEqual(trace.Select(entry => entry.Timestamp).Order().ToArray(),
            trace.Select(entry => entry.Timestamp).ToArray());
    }
}
