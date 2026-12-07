using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text;
using MerchantHooks.Core.Delivery;
using MerchantHooks.Core.Security;
using Microsoft.Extensions.Logging;
using Polly;
using Polly.Retry;

namespace MerchantHooks.Api.Services;

/// <summary>
/// Dispatches signed webhooks to registered merchant endpoints using Polly resilience
/// and schedules exponential backoff retries or dead-letter routing on failure.
/// </summary>
public sealed class WebhookDispatcher
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<WebhookDispatcher> _logger;
    private readonly ResiliencePipeline<HttpResponseMessage> _httpPipeline;

    private readonly ConcurrentDictionary<Guid, WebhookEndpoint> _endpoints = new();
    private readonly ConcurrentDictionary<Guid, WebhookDeliveryAttempt> _deliveries = new();

    public WebhookDispatcher(IHttpClientFactory httpClientFactory, ILogger<WebhookDispatcher> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;

        _httpPipeline = new ResiliencePipelineBuilder<HttpResponseMessage>()
            .AddRetry(new RetryStrategyOptions<HttpResponseMessage>
            {
                MaxRetryAttempts = 2,
                Delay = TimeSpan.FromMilliseconds(250),
                BackoffType = DelayBackoffType.Exponential,
                ShouldHandle = new PredicateBuilder<HttpResponseMessage>()
                    .Handle<HttpRequestException>()
                    .HandleResult(res => (int)res.StatusCode >= 500 || (int)res.StatusCode == 429)
            })
            .Build();
    }

    public WebhookEndpoint RegisterEndpoint(string merchantId, string callbackUrl, string signingSecret)
    {
        var endpoint = new WebhookEndpoint(Guid.NewGuid(), merchantId, callbackUrl, signingSecret, IsActive: true);
        _endpoints[endpoint.Id] = endpoint;
        return endpoint;
    }

    public IReadOnlyCollection<WebhookDeliveryAttempt> GetDeliveries() => _deliveries.Values.ToArray();

    public async Task<IReadOnlyList<WebhookDeliveryAttempt>> DispatchEventAsync(
        string merchantId,
        string eventType,
        string payloadJson,
        CancellationToken cancellationToken = default)
    {
        var matchingEndpoints = _endpoints.Values
            .Where(e => e.IsActive && string.Equals(e.MerchantId, merchantId, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var results = new List<WebhookDeliveryAttempt>(matchingEndpoints.Count);

        foreach (var endpoint in matchingEndpoints)
        {
            var now = DateTimeOffset.UtcNow;
            var attempt = new WebhookDeliveryAttempt(endpoint.Id, eventType, payloadJson, now);
            _deliveries[attempt.Id] = attempt;

            var signature = WebhookSignatureService.SignPayload(payloadJson, endpoint.SigningSecret, now);

            try
            {
                var client = _httpClientFactory.CreateClient("MerchantWebhookClient");
                var response = await _httpPipeline.ExecuteAsync(async ct =>
                {
                    using var message = new HttpRequestMessage(HttpMethod.Post, endpoint.CallbackUrl)
                    {
                        Content = new StringContent(payloadJson, Encoding.UTF8, "application/json")
                    };
                    message.Headers.TryAddWithoutValidation(WebhookSignatureService.SignatureHeaderName, signature);
                    message.Headers.UserAgent.Add(new ProductInfoHeaderValue("MerchantHooks", "1.0"));
                    return await client.SendAsync(message, ct);
                }, cancellationToken);

                if (response.IsSuccessStatusCode)
                {
                    attempt.MarkDelivered((int)response.StatusCode);
                }
                else
                {
                    attempt.RecordFailure((int)response.StatusCode, $"HTTP {(int)response.StatusCode}", DateTimeOffset.UtcNow);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Webhook delivery failed for endpoint {EndpointId}.", endpoint.Id);
                attempt.RecordFailure(null, ex.Message, DateTimeOffset.UtcNow);
            }

            results.Add(attempt);
        }

        return results;
    }
}
