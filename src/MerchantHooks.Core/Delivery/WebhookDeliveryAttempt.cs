namespace MerchantHooks.Core.Delivery;

public enum WebhookDeliveryStatus
{
    Pending = 0,
    Delivered = 1,
    Retrying = 2,
    DeadLettered = 3
}

public sealed record WebhookEndpoint(
    Guid Id,
    string MerchantId,
    string CallbackUrl,
    string SigningSecret,
    bool IsActive);

public sealed class WebhookDeliveryAttempt
{
    public const int MaxAttempts = 5;

    public Guid Id { get; } = Guid.NewGuid();
    public Guid EndpointId { get; }
    public string EventType { get; }
    public string PayloadJson { get; }
    public int AttemptCount { get; private set; }
    public WebhookDeliveryStatus Status { get; private set; } = WebhookDeliveryStatus.Pending;
    public DateTimeOffset NextRetryAtUtc { get; private set; }
    public int? LastHttpStatusCode { get; private set; }
    public string? LastError { get; private set; }

    public WebhookDeliveryAttempt(Guid endpointId, string eventType, string payloadJson, DateTimeOffset createdAtUtc)
    {
        EndpointId = endpointId;
        EventType = eventType;
        PayloadJson = payloadJson;
        NextRetryAtUtc = createdAtUtc;
    }

    public void MarkDelivered(int httpStatusCode)
    {
        AttemptCount++;
        LastHttpStatusCode = httpStatusCode;
        LastError = null;
        Status = WebhookDeliveryStatus.Delivered;
    }

    public void RecordFailure(int? httpStatusCode, string error, DateTimeOffset nowUtc)
    {
        AttemptCount++;
        LastHttpStatusCode = httpStatusCode;
        LastError = error;

        if (AttemptCount >= MaxAttempts)
        {
            Status = WebhookDeliveryStatus.DeadLettered;
            return;
        }

        Status = WebhookDeliveryStatus.Retrying;
        NextRetryAtUtc = nowUtc.Add(ComputeBackoffDelay(AttemptCount));
    }

    public static TimeSpan ComputeBackoffDelay(int attemptNumber)
    {
        // Exponential backoff: 10s, 30s, 90s, 270s (capped at 15 minutes)
        var seconds = Math.Min(900, 10 * Math.Pow(3, Math.Max(0, attemptNumber - 1)));
        return TimeSpan.FromSeconds(seconds);
    }
}
