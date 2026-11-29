# Application Services & Business Logic (`LushThreads.Application`)

---

## Overview

`LushThreads.Application` (`net10.0`) encapsulates all business rules, pricing, payment/order orchestration, OTP security, and analytics across **18 services** registered in `ServiceContainer.cs`. It has **zero** dependencies on `HttpContext`, `IFormFile`, `Stripe.net`, `SkiaSharp`, or `EF Core`.

---

## Service Inventory (`LushThreads.Application/Services/`)

| Service | Interface | Primary Responsibility |
|---|---|---|
| `AccountService` | `IAccountService` | Login validation, registration, email OTP confirmation, 2FA, password reset, external OAuth callback (`HandleExternalLoginCallbackAsync` with `isPersistent`), `DemoAccountPolicy` enforcement |
| `OtpService` | `IOtpService` | CSPRNG 6-digit OTP generation, HMAC-SHA256 hashing (`Otp:SecretKey`), fixed-time comparison, rate limiting, attempt lockout |
| `CartService` | `ICartService` | Cart CRUD (with unique index concurrency handling), COD & Stripe checkout (`ProcessOrderAsync`), shared payment confirmation (`ConfirmOrderAsync` & `ConfirmOrderFromWebhookAsync`), compensating refunds |
| `OrderService` | `IOrderService` | Admin order queries, customer/shipping/tracking updates, `ApproveOrderAsync`, `CancelOrderAsync`, `RetryRefundAsync` (`RefundFailed`/`RefundPending` recovery), `ShipOrderAsync`, `DeliverOrderAsync`, `RemoveCanceledOrRefundedOrderAsync` |
| `ProductService` | `IProductService` | Product CRUD, stock matrix synchronization, `IProductImageStorage` delegation with rollback on DB failure |
| `HomeService` | `IHomeService` | Storefront featured/new-arrival showcases, paginated Shop (`pageSize = 18`), recursive child-category filtering, Quick View DTOs, Search |
| `ProfileService` | `IProfileService` | Profile edits, security center, 2FA setup/disable, password changes, customer order cancellation (`OrderLifecycleHelper`), device management |
| `SettingService` | `ISettingService` | Language, currency, payment method, preferred carriers, and dual shipping address updates |
| `UserService` | `IUserService` | Admin user list (`GetUserRolesMapAsync`), role updates, delete, lock/unlock (protecting Demo Admin) |
| `BrandService`, `CategoryService` | `IBrandService`, `ICategoryService` | Catalog brand/category CRUD with `AdminActivity` logging |
| `OrderAnalyticsService`, `UserAnalyticsService`, `ProductAnalyticsService` | Corresponding `I*Service` | Multi-period KPIs and Chart.js projections |
| `DeviceTrackingService`, `IpLocationService` | Corresponding `I*Service` | Device fingerprinting, HTTPS IP geolocation lookup, `SecurityActivity` logging |
| `AdminActivityService`, `EmailTemplateService` | Corresponding `I*Service` | Admin audit logging/retention and shared HTML email templates |

---

## Shared Helpers (`LushThreads.Application/Helpers/`)

- **`OrderPricingCalculator`:** Computes subtotal, `$10` flat shipping (free `> $100`), `8%` tax in `decimal(18,2)`, and `ToMinorUnits` (cents) for Stripe.
- **`OrderStatusTransitions`:** Centralizes `CanApprove`, `IsUnpaidCreditOrder`, `CanShip`, `CanDeliver`, `CanCancel`, `CanRemove`, and `RequiresRefundOnCancel`.
- **`OrderLifecycleHelper`:** Shared atomic cancellation, Stripe refund (`refund-order-{orderId}-{paymentIntentId}`), and deterministic stock restoration used by both `OrderService` and `ProfileService`.
- **`SafeBusinessError`:** Whitelist of recognized user-safe `InvalidOperationException` prefixes so unexpected technical exceptions are masked before reaching UI responses.
