# MerchantHooks

A resilient **.NET 8** merchant webhook delivery and verification engine built for payment gateways and e-commerce integrations—featuring **HMAC-SHA256 signing**, **timestamp replay protection**, **Polly transient retries**, **exponential backoff**, and **Dead-Letter Queue (DLQ) state tracking**.

---

## Delivery Flow

```mermaid
sequenceDiagram
    participant Gateway as Payment Gateway
    participant Dispatcher as MerchantHooks Dispatcher
    participant Merchant as Merchant Webhook URL

    Gateway->>Dispatcher: DispatchEvent(payment.settled, payload)
    Dispatcher->>Dispatcher: Sign payload (t=unix,v1=hmac_sha256)
    Dispatcher->>Merchant: POST + X-PayFlow-Signature
    alt 2xx OK
        Merchant-->>Dispatcher: 200 OK
        Dispatcher->>Dispatcher: Mark Delivered
    else 5xx / Timeout
        Merchant-->>Dispatcher: 503 / Timeout
        Dispatcher->>Dispatcher: Polly Retry -> Schedule Exponential Backoff
        Note over Dispatcher: Moves to DeadLettered after 5 failed cycles
    end
```

---

## Key Features
- **Constant-Time Signature Verification:** Uses `CryptographicOperations.FixedTimeEquals` to prevent timing attacks.
- **Replay Attack Mitigation:** Enforces a configurable 5-minute timestamp window (`t=<unix>,v1=<hmac>`).
- **Resilient Delivery Pipeline:** Combines short-circuit Polly HTTP retries with exponential backoff (`10s -> 30s -> 90s -> 270s`) and dead-letter escalation.
- **Merchant Sandbox Helper:** Includes `/api/v1/webhooks/verify-signature` so integrating merchants can validate their HMAC implementation locally.

---

## Quick Start
```bash
dotnet test
dotnet run --project src/MerchantHooks.Api
```
