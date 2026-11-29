using System.Text.Json;

namespace Demo;

public sealed record PaymentRequest(string Reference, decimal Amount);

public sealed class FakePaymentService(ILogger<FakePaymentService> logger)
{
    public string Process(PaymentRequest payment, bool shouldThrow)
    {
        logger.LogInformation("Processing fake payment {Reference} for {Amount}", JsonSerializer.Serialize(payment.Reference), payment.Amount);
        if (shouldThrow)
            throw new InvalidOperationException("Simulated payment failure");

        var receipt = Guid.NewGuid().ToString("N");
        logger.LogInformation("Fake payment accepted with receipt {Receipt}", receipt);
        return receipt;
    }
}
