using System.Text.Json;

namespace Demo;

public static class PaymentApi
{
    public static void MapPaymentApi(this WebApplication app)
    {
        app.MapPost("/api/payments", (PaymentRequest payment, FakePaymentService service,
            ILoggerFactory loggerFactory, bool? @throw) =>
        {
            var logger = loggerFactory.CreateLogger("Demo.PaymentApi");
            logger.LogInformation("Fake payment request {RequestBody} with throw={Throw}",
                JsonSerializer.Serialize(payment), @throw ?? false);
            try
            {
                var receipt = service.Process(payment, @throw ?? false);
                return Results.Ok(new { Receipt = receipt });
            }
            catch (InvalidOperationException ex)
            {
                logger.LogError(ex, "Fake payment failed for {Reference}", JsonSerializer.Serialize(payment.Reference));
                return Results.Problem("Simulated payment failure", statusCode: StatusCodes.Status500InternalServerError);
            }
        });
    }
}
