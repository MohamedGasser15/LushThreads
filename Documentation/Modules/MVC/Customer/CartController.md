# CartController Module Documentation (MVC — Customer Area)

---

## Overview

### Module Responsibility
`CartController` (`LushThreads/Areas/Customer/Controllers/CartController.cs`) manages the authenticated customer's shopping cart, inline size and quantity mutations, checkout summary (`COD` and `Stripe Test Mode`), and post-checkout order confirmation.

### Business Objective
Convert browsing sessions into paid orders safely with server-side stock validation, server-computed totals (`OrderPricingCalculator`), idempotent Stripe Checkout creation, and browser-independent payment confirmation shared with [`StripeWebhookController`](StripeWebhookController.md).

---

## Dependencies & Responsibilities

| Dependency | Responsibility |
|---|---|
| `BaseController` (`_userManager`, `_deviceTrackingService`) | Resolves the current authenticated `ApplicationUser` |
| `ICartService` | Executes cart CRUD, stock verification, order creation (`SummaryPOST`), Stripe session creation, and idempotent payment confirmation |
| `IPublicBaseUrlResolver` | Resolves the trusted public base URL for Stripe `SuccessUrl` and `CancelUrl` redirects |

---

## Endpoints & Route Surface

**Area:** `[Area("Customer")]` · **Authorization:** `[Authorize]` · **CSRF Protection:** Global `AutoValidateAntiforgeryTokenAttribute` on all `POST` actions.

| Action | HTTP | Parameters | Purpose |
|---|---|---|---|
| `Index` | `GET` | — | Displays cart items, item count, and totals calculated by `OrderPricingCalculator.Calculate` |
| `Summary` | `GET` | — | Renders checkout summary prefilled with user shipping details and preferred payment method |
| `SummaryPOST` | `POST` | `CartViewModel` | Validates shipping inputs, creates `OrderHeader` + `OrderDetails`, and either confirms COD or redirects to Stripe Checkout |
| `OrderConfirmation` | `GET` | `int id`, `string session_id` | Confirms Stripe payment via `ICartService.ConfirmOrderPaymentAsync` (idempotent with webhook) and renders receipt |
| `AddToCart` | `POST` | `int productId`, `int quantity = 1`, `string? size = null` | AJAX endpoint adding/merging cart item after stock verification |
| `RemoveFromCart` | `POST` | `int cartItemId` | Removes a cart line item |
| `IncreaseQuantity` | `POST` | `int cartItemId` | Increments quantity if stock permits |
| `DecreaseQuantity` | `POST` | `int cartItemId` | Decrements quantity or removes item when quantity reaches 1 |
| `ClearCart` | `POST` | — | Clears all cart items for the current user |
| `UpdateSize` | `POST` | `int cartItemId`, `string newSize` | Changes item size or merges with existing cart row for that size |
| `ChangePayment` | `POST` | `string paymentMethod` | Updates user's preferred payment method (`COD` / `Stripe`) |

---

## Request & Execution Flows

### Checkout & Dual-Path Confirmation Flow

```mermaid
flowchart TD
    A[POST /Customer/Cart/SummaryPOST] --> B[CartService.PlaceOrderAsync]
    B --> C{PaymentMethod}
    C -->|COD| D[Create OrderHeader + OrderDetails<br/>Reserve/Decrement Stock & Clear Cart]
    D --> E[Redirect OrderConfirmation id]
    C -->|Stripe| F[Create OrderHeader PaymentStatus=Pending<br/>Create Stripe Checkout Session]
    F --> G[HTTP 303 Redirect to Stripe Hosted Checkout]
    G -->|Browser Returns| H[GET OrderConfirmation id, session_id]
    G -->|Async Webhook| I[POST /api/webhooks/stripe]
    H --> J[OrderLifecycleHelper.ConfirmPaidCheckoutSessionAsync]
    I --> J
    J --> K[Atomic TryTransition + Stock Decrement + Clear Cart]
```

---

## Business Rules, Security & Design Decisions

- **Authoritative Server-Side Pricing:** Totals are always computed on the server using `OrderPricingCalculator.Calculate` (free shipping over \$100, otherwise \$10, plus 8% tax) — never trusted from client form fields.
- **Browser-Independent Payment Confirmation:** Both `OrderConfirmation` (user redirect) and `StripeWebhookController` (server-to-server webhook) converge on the same idempotent `OrderLifecycleHelper.ConfirmPaidCheckoutSessionAsync` pipeline, ensuring orders are still finalized if the customer closes the browser before returning.
- **Idempotency & Concurrency Protection:** Payment confirmation uses atomic conditional `OrderRepository.TryTransition*` SQL updates and `StockRepository` conditional stock decrements inside `AppTransactionManager` (`IAppTransactionManager`) so duplicate webhook + redirect arrivals cannot double-decrement inventory or double-confirm an order.
- **Late-Payment Reconciliation:** If a customer or admin cancels an order before a Stripe checkout session finishes paying, the webhook reconciles late payment by either automatically issuing a Stripe refund or marking the order `PaymentReviewRequired` / `RefundPending` / `RefundFailed`.
- **Trusted Redirect URLs:** `SummaryPOST` uses `IPublicBaseUrlResolver` to build Stripe `SuccessUrl` and `CancelUrl`, preventing `Host`-header poisoning.

---

## Database Interactions & Error Handling

- **Database Tables:** `CartItems`, `Products`, `Stocks`, `OrderHeaders`, `OrderDetails`, `PaymentMethods`, `AspNetUsers`.
- **Error Handling:** Business rule failures (e.g., insufficient stock, empty cart, invalid shipping fields) return user-friendly `TempData["Error"]` messages or JSON `{ success = false, message = ... }` for AJAX endpoints; unexpected failures are handled by the global exception handler in `Program.cs`.

---

## Related Automated Tests

- `LushThreads.Tests/Services/CartServiceTests.cs` & `LushThreads.Tests/Services/CartServicePaymentSafetyTests.cs` — Verifies stock enforcement, pricing calculation, idempotent Stripe confirmation, and late-payment reconciliation.
- `LushThreads.Tests/Integration/SqlServerConcurrencyTests.cs` — Verifies concurrent stock decrements and atomic order transitions under real SQL Server row locks.
