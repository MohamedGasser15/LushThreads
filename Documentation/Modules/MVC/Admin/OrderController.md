# OrderController Module Documentation (MVC — Admin Area)

---

## Overview

### Module Responsibility
`OrderController` (`LushThreads/Areas/Admin/Controllers/OrderController.cs`) manages the administrative order fulfillment lifecycle: viewing orders, editing customer/shipping details, updating carrier tracking, approving orders, shipping, marking delivered, cancelling with Stripe refund + stock restoration, retrying failed/pending refunds (`RetryRefund`), and removing cancelled/refunded orders.

### Business Objective
Provide reliable end-to-end order operations with atomic state transitions, safe Stripe refund recovery, inventory restoration, and clean error reporting.

---

## Dependencies & Responsibilities

| Dependency | Responsibility |
|---|---|
| `IOrderService` | Executes order queries, fulfillment transitions, Stripe refunds, `RetryRefundAsync`, stock restoration, and `AdminActivity` logging |
| `UserManager<ApplicationUser>` | Resolves the acting admin user ID for audit logging |
| `ILogger<OrderController>` | Logs order mutation failures and refund recovery diagnostics |

---

## Endpoints & Route Surface

**Area:** `[Area("Admin")]` · **Authorization:** `[Authorize(Roles = SD.Admin)]` · **CSRF Protection:** Global `AutoValidateAntiforgeryTokenAttribute` on all `POST` actions.

| Action | HTTP | Parameters | Purpose |
|---|---|---|---|
| `Index` | `GET` | — | Lists all orders |
| `Details` | `GET` | `int id` | Displays full `OrderVM` (`OrderHeader`, `OrderDetails`, payment & tracking status) |
| `UpdateCustomerInfo` | `POST` | `int orderId, string name, string phoneNumber` | Updates recipient name and phone number |
| `UpdateShippingInfo` | `POST` | `int orderId, string streetAddress, string country, string postalCode` | Updates shipping address fields |
| `UpdateTracking` | `POST` | `int id, string trackingNumber, string carrier` | Sets carrier and tracking number |
| `Approve` | `POST` | `int id, string? returnUrl = null` | Transitions eligible order to `StatusApproved` |
| `Cancel` | `POST` | `int id, string? returnUrl = null` | Cancels order, restores stock, and issues Stripe refund when paid |
| `RetryRefund` | `POST` | `int id, string? returnUrl = null` | Retries Stripe refund for orders stuck in `RefundFailed` or `RefundPending` |
| `ShipOrder` | `POST` | `int id` | Marks order `StatusShipped` |
| `MarkAsDelivered` | `POST` | `int id, string? returnUrl = null` | Marks order `StatusDelivered` |
| `RemoveCanceledRefundedOrders` | `POST` | `int id, string? returnUrl = null` | Removes eligible cancelled/refunded order record |

---

## Request & Execution Flow

```mermaid
flowchart TD
    A[POST /Admin/Order/Cancel or RetryRefund] --> B[IOrderService inside AppTransactionManager]
    B --> C{Order paid via Stripe?}
    C -->|No COD| D[Atomic TryTransition -> Cancelled + Restore Stock]
    C -->|Yes| E[IPaymentGateway.RefundAsync]
    E -->|Succeeded| F[TryTransition -> Cancelled / Refunded + Restore Stock]
    E -->|Failed| G[Mark RefundFailed / RefundPending<br/>Admin can invoke RetryRefund later]
```

---

## Business Rules, Security & Design Decisions

- **Atomic State Transitions (`OrderStatusTransitions` & `TryTransition*`):** Order state transitions are validated against allowed transition rules and executed via conditional SQL updates (`OrderRepository.TryTransition*`), preventing concurrent admin/webhook/customer race conditions.
- **Refund Recovery (`RetryRefund`):** When a Stripe refund fails transiently during cancellation, the order enters `PaymentStatusRefundFailed` or `PaymentStatusRefundPending` instead of silently losing track of the refund, allowing admins to retry via `RetryRefund`.
- **Safe User-Facing Errors (`SafeBusinessError`):** Business exceptions are sanitized with `SafeBusinessError.Format` before rendering in `TempData["Error"]` so internal stack traces or Stripe API keys/details are never exposed.
- **Open-Redirect Protection:** `returnUrl` parameters are validated with `Url.IsLocalUrl(returnUrl)` before redirecting.

---

## Database Interactions & Related Tests

- **Database Tables:** `OrderHeaders`, `OrderDetails`, `Stocks`, `AdminActivities`.
- **Related Tests:** `LushThreads.Tests/Services/OrderServiceTests.cs`, `LushThreads.Tests/Services/OrderServiceLifecycleTests.cs`, `LushThreads.Tests/Integration/SqlServerConcurrencyTests.cs`.
