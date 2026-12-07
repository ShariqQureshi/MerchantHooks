using System.Text.Json;
using MerchantHooks.Api.Services;
using MerchantHooks.Core.Security;
using Microsoft.AspNetCore.Mvc;

namespace MerchantHooks.Api.Controllers;

public sealed record RegisterEndpointRequest(string MerchantId, string CallbackUrl, string SigningSecret);
public sealed record DispatchWebhookRequest(string MerchantId, string EventType, JsonElement Payload);
public sealed record VerifySignatureRequest(string Payload, string SignatureHeader, string Secret);

[ApiController]
[Route("api/v1/webhooks")]
public sealed class WebhooksController : ControllerBase
{
    private readonly WebhookDispatcher _dispatcher;

    public WebhooksController(WebhookDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    [HttpPost("endpoints")]
    public IActionResult RegisterEndpoint([FromBody] RegisterEndpointRequest request)
    {
        var endpoint = _dispatcher.RegisterEndpoint(request.MerchantId, request.CallbackUrl, request.SigningSecret);
        return CreatedAtAction(nameof(GetDeliveries), new { endpoint.Id, endpoint.MerchantId, endpoint.CallbackUrl, endpoint.IsActive });
    }

    [HttpPost("dispatch")]
    public async Task<IActionResult> Dispatch([FromBody] DispatchWebhookRequest request, CancellationToken cancellationToken)
    {
        var payloadJson = request.Payload.GetRawText();
        var results = await _dispatcher.DispatchEventAsync(request.MerchantId, request.EventType, payloadJson, cancellationToken);
        return Ok(results);
    }

    [HttpPost("verify-signature")]
    public IActionResult VerifySignature([FromBody] VerifySignatureRequest request)
    {
        var isValid = WebhookSignatureService.VerifySignature(
            request.Payload,
            request.SignatureHeader,
            request.Secret,
            DateTimeOffset.UtcNow);

        return Ok(new { isValid });
    }

    [HttpGet("deliveries")]
    public IActionResult GetDeliveries() => Ok(_dispatcher.GetDeliveries());
}
