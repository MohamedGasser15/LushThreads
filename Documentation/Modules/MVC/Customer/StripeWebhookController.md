# StripeWebhookController Module Documentation (MVC — Customer Area / API)

---

## Overview

### Module Responsibility
`StripeWebhookController` (`LushThreads/Areas/Customer/Controllers/StripeWebhookController.cs`) is a minimal `[ApiController]` endpoint (`POST /api/webhooks/stripe`) that receives server-to-server Stripe webhook events, verifies the `Stripe-Signature` header, and delegates payment confirmation or late-payment reconciliation to `ICartService.ConfirmOrderFromWebhookAsync`.

### Business Objective
Guarantee **browser-independent payment confirmation**: even if a customer closes the browser, loses connectivity, or fails to redirect back from Stripe Hosted Checkout to `CartController.OrderConfirmation`, Stripe's asynchronous webhook reliably finalizes the paid order (or reconciles late payment after cancellation).

---

## Dependencies & Responsibilities

| Dependency | Responsibility |
|---|---|
| `IStripeWebhookVerifier` (`StripeWebhookVerifier`) | Reads `Stripe:WebhookSecret` and validates the raw request payload against the `Stripe-Signature` header (`EventUtility.ConstructEvent`) |
| `ICartService` | Executes `ConfirmOrderFromWebhookAsync`, which delegates to `OrderLifecycleHelper.ConfirmPaidCheckoutSessionAsync` |
| `ILogger<StripeWebhookController>` | Logs invalid signatures, configuration errors, and webhook processing outcomes |

---

## Endpoint & Route Surface

**Route:** `[Route("api/webhooks/stripe")]` · **Controller Type:** `[ApiController]`

| Action | HTTP | Attributes | Purpose |
|---|---|---|---|
| `HandleAsync` | `POST` | `[AllowAnonymous]`, `[IgnoreAntiforgeryToken]` | Reads raw UTF-8 body, verifies `Stripe-Signature`, processes event, and returns Stripe-appropriate HTTP status codes |

> **Why `[IgnoreAntiforgeryToken]` and `[AllowAnonymous]` are required:** Stripe servers cannot hold an ASP.NET Core session cookie or anti-forgery token. Authenticity is instead enforced cryptographically via the HMAC `Stripe-Signature` header and `Stripe:WebhookSecret`.

---

## Request & Execution Flow

```mermaid
flowchart TD
    A[Stripe POST /api/webhooks/stripe] --> B[Read raw UTF-8 body + Stripe-Signature header]
    B --> C[IStripeWebhookVerifier.ConstructAndVerifyEvent]
    C -->|WebhookSignatureException| D[400 BadRequest Invalid signature]
    C -->|InvalidOperationException| E[500 Webhook configuration error]
    C -->|Verified Event| F[ICartService.ConfirmOrderFromWebhookAsync]
    F -->|Handled| G[200 OK received=true, orderId]
    F -->|Ignored| H[200 OK received=true, ignored=true]
    F -->|ValidationRejected| I[400 BadRequest]
    F -->|TransientFailure| J[503 ServiceUnavailable Stripe retries]
```

---

## Business Rules, Security & Design Decisions

- **Raw Body Signature Verification:** The controller reads `Request.Body` as raw UTF-8 text before JSON deserialization because Stripe's HMAC signature is computed over the exact raw request bytes.
- **Supported Stripe Events:** `checkout.session.completed` and `checkout.session.async_payment_succeeded` trigger order confirmation; unhandled event types return `200 OK` (`ignored = true`) so Stripe does not treat them as delivery failures.
- **Retry Semantics (`503` vs `200` vs `400`):** Transient database/lock failures return `503 ServiceUnavailable` so Stripe automatically retries delivery with exponential backoff, whereas signature or validation errors return `400 BadRequest`.
- **Shared Idempotent Pipeline:** Confirmation shares `OrderLifecycleHelper.ConfirmPaidCheckoutSessionAsync` with `CartController.OrderConfirmation`, protected by atomic conditional SQL `TryTransition*` updates so concurrent webhook + browser redirects never double-confirm or double-decrement stock.

---

## Configuration Requirements

- `Stripe:WebhookSecret` (e.g., `whsec_...`) must be configured in User Secrets / environment variables / production configuration. Missing `Stripe:WebhookSecret` causes `StripeWebhookVerifier` to throw `InvalidOperationException` and return HTTP `500`.

---

## Related Automated Tests

- `LushThreads.Tests/Integration/StripeWebhookEndpointTests.cs` — Verifies `200 OK`, `400 BadRequest` on bad signatures, `500` on missing secret, `503` on transient failures, and `WebApplicationFactory` routing.
- `LushThreads.Tests/Services/CartServicePaymentSafetyTests.cs` — Verifies idempotency and late-payment reconciliation when webhook arrives after order cancellation.
