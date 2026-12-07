using MerchantHooks.Core.Delivery;
using MerchantHooks.Core.Security;
using NUnit.Framework;

namespace MerchantHooks.Tests;

[TestFixture]
public sealed class MerchantHooksTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void SignAndVerify_ValidPayloadWithinTolerance_ReturnsTrue()
    {
        const string payload = """{"event":"payment.settled","amount":120.50,"currency":"GBP"}""";
        const string secret = "whsec_live_super_secret_key";

        var header = WebhookSignatureService.SignPayload(payload, secret, Now);
        var isValid = WebhookSignatureService.VerifySignature(payload, header, secret, Now.AddMinutes(2));

        Assert.That(isValid, Is.True);
    }

    [Test]
    public void Verify_TamperedPayload_ReturnsFalse()
    {
        const string originalPayload = """{"event":"payment.settled","amount":120.50}""";
        const string tamperedPayload = """{"event":"payment.settled","amount":9999.00}""";
        const string secret = "whsec_live_super_secret_key";

        var header = WebhookSignatureService.SignPayload(originalPayload, secret, Now);
        var isValid = WebhookSignatureService.VerifySignature(tamperedPayload, header, secret, Now.AddSeconds(30));

        Assert.That(isValid, Is.False);
    }

    [Test]
    public void Verify_ExpiredTimestampBeyondTolerance_RejectsReplay()
    {
        const string payload = """{"event":"payment.authorized"}""";
        const string secret = "whsec_live_super_secret_key";

        var header = WebhookSignatureService.SignPayload(payload, secret, Now);
        var isValid = WebhookSignatureService.VerifySignature(payload, header, secret, Now.AddMinutes(6));

        Assert.That(isValid, Is.False);
    }

    [Test]
    public void DeliveryAttempt_TransitionsToDeadLetteredAfterMaxFailures()
    {
        var attempt = new WebhookDeliveryAttempt(Guid.NewGuid(), "payment.settled", "{}", Now);

        for (var i = 1; i < WebhookDeliveryAttempt.MaxAttempts; i++)
        {
            attempt.RecordFailure(503, "Service Unavailable", Now.AddSeconds(i * 10));
            Assert.That(attempt.Status, Is.EqualTo(WebhookDeliveryStatus.Retrying));
        }

        attempt.RecordFailure(503, "Service Unavailable", Now.AddMinutes(10));
        Assert.That(attempt.Status, Is.EqualTo(WebhookDeliveryStatus.DeadLettered));
        Assert.That(attempt.AttemptCount, Is.EqualTo(WebhookDeliveryAttempt.MaxAttempts));
    }
}
