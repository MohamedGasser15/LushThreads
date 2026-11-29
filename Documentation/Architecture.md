# LushThreads — Technical Architecture

This document describes the verified Clean Architecture boundaries, authentication flows, OTP security, Stripe checkout and webhook recovery, order lifecycle, image handling, and frontend pipeline implemented in `LushThreads.sln` (`.NET 10.0`).

---

## 1. Clean Architecture & Dependency Direction

Layer boundaries are enforced by project references and verified by `LushThreads.Tests/ArchitectureTests.cs`:

- **`LushThreads.Domain`**: Pure domain entities (`Product`, `OrderHeader`, `OrderDetail`, `CartItem`, `Stock`, `Category`, `Brand`, `PaymentMethod`, `UserDevice`, `AdminActivity`, `SecurityActivity`, `OtpVerification`, `ErrorViewModel`) and `DomainConstants` (`SD`, `DemoAccountPolicy`). Zero ASP.NET Core, EF Core, Stripe, or SkiaSharp dependencies.
- **`LushThreads.Application`**: Business services (`AccountService`, `CartService`, `OrderService`, `ProductService`, `HomeService`, `OtpService`, `DeviceTrackingService`, `OrderAnalyticsService`, `UserAnalyticsService`, `ProductAnalyticsService`, `ProfileService`, `SettingService`, `BrandService`, `CategoryService`, `UserService`, `AdminActivityService`, `EmailTemplateService`, `IpLocationService`), repository/gateway interfaces (`IStripePaymentGateway`, `IStripeWebhookVerifier`, `IProductImageStorage`, `IAppTransactionManager`), `OrderPricingCalculator`, `OrderStatusTransitions`, `OrderLifecycleHelper`, `SafeBusinessError`, DTOs, and ViewModels. Zero HTTP (`HttpContext`/`IFormFile`), Stripe SDK, or SkiaSharp dependencies.
- **`LushThreads.Infrastructure`**: EF Core 10 (`10.0.15`) `ApplicationDbContext` (SQL Server, `decimal(18,2)` monetary precision, `CHECK` constraints, unique/filtered indexes, `DeleteBehavior.Restrict`), repositories, `AppTransactionManager`, `StripePaymentGateway` & `StripeWebhookVerifier` (`Stripe.net 48.0.0`), `LocalProductImageStorage` (`SkiaSharp 4.158.0`), `EmailSender` (`MailKit 4.16.0`), `DbInitializer`, and `CatalogSeeder`.
- **`LushThreads.Web` (`LushThreads/`)**: ASP.NET Core 10 MVC (`6` Customer controllers, `7` Admin controllers, plus `StripeWebhookController`), Razor views, compiled Tailwind CSS v3 (`wwwroot/css/tailwind.output.css`), shared and area-specific JavaScript, `PublicBaseUrlResolver`, security headers, rate limiting, and DI composition root (`Program.cs`, `PresentationContainer.cs`).

```mermaid
flowchart TB
    Web["LushThreads.Web (ASP.NET Core 10 MVC, Razor, Tailwind CSS)"]
    Seeder["LushThreads.Seeder (CLI Data Seeder)"]
    Infra["LushThreads.Infrastructure (EF Core 10, SQL Server, Stripe.net, SkiaSharp, MailKit)"]
    App["LushThreads.Application (Services, Helpers, Interfaces, DTOs, ViewModels)"]
    Domain["LushThreads.Domain (Entities, DomainConstants / SD, DemoAccountPolicy)"]
    Tests["LushThreads.Tests (181 xUnit + Moq + LocalDB + WebApplicationFactory Tests)"]

    Web --> App
    Web --> Infra
    Web --> Domain
    Infra --> App
    Infra --> Domain
    App --> Domain
    Seeder --> Infra
    Seeder --> Domain
    Tests --> Web
    Tests --> Infra
    Tests --> App
    Tests --> Domain
```

### Key Design Patterns & Principles
- **Repository & Transaction Abstraction:** `IRepository<T>` + specialized repositories (`IOrderRepository`, `IStockRepository`, `IOtpVerificationRepository`) paired with `IAppTransactionManager` (`AppTransactionManager`) so Application services orchestrate atomic units of work without referencing `DbContext`.
- **Gateway & Verifier Isolation:** `IStripePaymentGateway`, `IStripeWebhookVerifier`, and `IProductImageStorage` isolate `Stripe.net` and `SkiaSharp` behind provider-independent DTOs.
- **Safe Error Boundary (`SafeBusinessError`):** Controllers only expose explicitly recognized business validation messages (`InvalidOperationException` matching `SafeBusinessError`) and return generic messages for unexpected technical exceptions without leaking secrets or stack traces.

---

## 2. Authentication, External OAuth & Remember Me Persistence

- **Cookie Configuration (`InfrastructureContainer.cs`):** Configures `LoginPath = "/Customer/Account/Login"` and `LogoutPath = "/Customer/Account/Logout"`, with `HttpOnly`, `Secure`, `SameSite=Lax`, sliding expiration, and `SecurityStamp` validation.
- **Registered External Providers (`PresentationContainer.cs`):** **Google** (`AddGoogle`) and **Facebook** (`AddFacebook`) OAuth are registered. (`Microsoft` keys in `appsettings.json` are inactive placeholders.)
- **Demo Admin Protection (`DemoAccountPolicy`):** Protects `admin@example.com` from deletion, lockouts, role demotion, password resets, email/phone edits, and 2FA changes.
- **External OAuth Persistence:** `external-login-popup.js` captures `#rememberMe` from `Login.cshtml` (defaulting to `false` on pages without `#rememberMe`), `AccountController.ExternalLogin` stores `rememberMe` in `AuthenticationProperties.IsPersistent` (protected inside OAuth `state`) and the callback route, and `AccountService.HandleExternalLoginCallbackAsync` applies `effectiveIsPersistent` across all three sign-in paths (existing linked user, first-time email link, and newly created external user) without bypassing 2FA (`bypassTwoFactor: false`).

```mermaid
sequenceDiagram
    actor User
    participant UI as Login.cshtml / external-login-popup.js
    participant Ctrl as AccountController
    participant Auth as Google / Facebook OAuth
    participant Svc as AccountService (Application)
    participant Id as Identity SignInManager / UserManager

    User->>UI: Check/Uncheck RememberMe & click External Provider
    UI->>Ctrl: POST /Customer/Account/ExternalLogin (provider, isPopup, rememberMe)
    Ctrl->>Ctrl: Set AuthenticationProperties.IsPersistent = rememberMe
    Ctrl-->>Auth: Challenge(properties, provider)
    Auth-->>Ctrl: GET ExternalLoginCallback(rememberMe)
    Ctrl->>Svc: HandleExternalLoginCallbackAsync(returnUrl, remoteError, rememberMe)
    Svc->>Id: GetExternalLoginInfoAsync()
    alt Existing Linked User
        Svc->>Id: ExternalLoginSignInAsync(..., isPersistent: effectiveIsPersistent, bypassTwoFactor: false)
    else Existing Email User (First Link)
        Svc->>Id: Check Lockout & 2FA -> AddLoginAsync -> SignInAsync(user, effectiveIsPersistent)
    else New External User
        Svc->>Id: CreateAsync -> AddToRole(User) -> AddLoginAsync -> SignInAsync(user, effectiveIsPersistent)
    end
    Svc-->>Ctrl: Success + User
    Ctrl-->>UI: Popup postMessage or LocalRedirect
```

---

## 3. DB-Backed HMAC-SHA256 OTP Verification Lifecycle

All email confirmation, 2FA, and password reset codes use `OtpVerification` persisted in SQL Server with HMAC-SHA256 hashing (`Otp:SecretKey`), expiration windows, rate limiting (`5` requests / `15` minutes, `60s` resend cooldown), and `5` max failed attempts:

```mermaid
sequenceDiagram
    actor User
    participant Web as AccountController / SettingController
    participant Otp as OtpService (Application)
    participant DB as SQL Server (OtpVerifications)
    participant Mail as MailKit EmailSender

    User->>Web: Request OTP (2FA / Email Confirm / Password Reset)
    Web->>Otp: GenerateOtpAsync(userId, purpose, email)
    Otp->>Otp: Check rate limits & generate CSPRNG 6-digit code
    Otp->>Otp: Compute HMAC-SHA256(code, Otp:SecretKey)
    Otp->>DB: Invalidate prior active OTPs & insert hashed OtpVerification
    Otp->>Mail: Send formatted HTML OTP email (EmailTemplateService)
    User->>Web: Submit OTP code
    Web->>Otp: VerifyOtpAsync(userId, purpose, submittedCode, email)
    Otp->>DB: Load latest active OtpVerification
    alt Expired or MaxAttempts reached
        Otp-->>Web: Reject (Expired / Locked)
    else Hash matches (FixedTimeEquals)
        Otp->>DB: Mark ConsumedAt = UtcNow
        Otp-->>Web: Verified
    else Mismatch
        Otp->>DB: Increment FailedAttempts
        Otp-->>Web: Reject (Invalid code)
    end
```

---

## 4. Checkout, Stripe Webhook Recovery & Idempotency

- **Pricing (`OrderPricingCalculator`):** Computes subtotal, `$10` flat shipping (free when subtotal `> $100`), and `8%` tax in `decimal(18,2)` and converts totals to minor units (cents).
- **Shared Confirmation (`CartService.ConfirmPaidCheckoutSessionAsync`):** Both `CartController.OrderConfirmation` and `StripeWebhookController` (`POST /api/webhooks/stripe`, `[AllowAnonymous]`, `[IgnoreAntiforgeryToken]`) execute the same validation and atomic transaction pipeline:
  1. `StripeWebhookVerifier` verifies `Stripe-Signature` against the raw request body using `Stripe:WebhookSecret` (300s default tolerance) and checks `Livemode` against `Stripe:SecretKey`.
  2. `ConfirmOrderFromWebhookAsync` looks up `OrderHeader` by persisted `SessionId` (never trusting metadata alone). If `SessionId` is not yet persisted on a matching `Pending / Pending` order whose bindings validate, it returns `TransientFailure` (`HTTP 503`) so Stripe retries.
  3. Validates `PaymentStatus == "paid"`, `currency == "usd"`, `AmountTotal` in cents, `PaymentIntentId`, and `orderId` / `userId` metadata.
  4. Atomically transitions `Pending -> Approved / PaymentStatusApproved` via SQL `TryTransitionOrderStatusAsync`, deducts stock deterministically (`TryDeductStockAsync`), saves masked `PaymentMethod`, and removes checked-out cart quantities.
  5. If a valid paid webhook arrives for an already `Cancelled` order, `HandlePaidOrderConfirmationFailureAsync` reconciles via compensating refund (`refund-order-{orderId}-{paymentIntentId}`); transient DB/API failures return `HTTP 503` for Stripe retry.

```mermaid
sequenceDiagram
    actor Customer
    participant Cart as CartController / CartService
    participant Webhook as StripeWebhookController
    participant Verifier as IStripeWebhookVerifier (Stripe.net)
    participant Gateway as IStripePaymentGateway (Stripe.net)
    participant DB as SQL Server (OrderHeaders, Stocks, CartItems)

    Customer->>Cart: Submit Checkout (Stripe Credit)
    Cart->>DB: Create Pending OrderHeader (decimal(18,2))
    Cart->>Gateway: CreateCheckoutSessionAsync(orderId, userId, items, PublicBaseUrl)
    Gateway-->>Cart: SessionId + CheckoutUrl
    Cart->>DB: Persist SessionId (Unique Filtered Index)
    Cart-->>Customer: Redirect to Stripe Hosted Checkout
    par Browser Redirect
        Customer->>Cart: GET OrderConfirmation(orderId, session_id)
        Cart->>Gateway: GetCheckoutSessionAsync(session_id)
        Cart->>Cart: ConfirmPaidCheckoutSessionAsync
    and Asynchronous Webhook Recovery
        Gateway->>Webhook: POST /api/webhooks/stripe
        Webhook->>Verifier: ConstructAndVerifyEvent(rawBody, Stripe-Signature)
        Webhook->>Cart: ConfirmOrderFromWebhookAsync
    end
    alt Valid Pending Order
        Cart->>DB: Atomic TryTransitionOrderStatusAsync + TryDeductStockAsync + Clear Cart
    else Paid Webhook After Local Cancel
        Cart->>Gateway: Compensating CreateRefundAsync (idempotencyKey)
        Cart->>DB: Transition to Refunded / RefundPending / RefundFailed
    else SessionId Not Yet Persisted
        Webhook-->>Gateway: 503 Service Unavailable (Retry)
    end
```

---

## 5. Order Lifecycle, Inventory Integrity & Admin Retry Refund

`OrderService` and `OrderLifecycleHelper` enforce valid transitions (`OrderStatusTransitions`), atomic stock deduction/restoration, `RowVersion` optimistic concurrency, and SQL Server `CHECK (Quantity >= 0)` constraints. Orders in `RefundPending`, `RefundFailed`, or `PaymentReviewRequired` cannot be deleted.

For `Cancelled` orders in `RefundFailed` or `RefundPending` with a recorded `PaymentIntentId`, administrators can trigger **Retry Refund** (`POST /Admin/Order/RetryRefund/{id}` -> `OrderService.RetryRefundAsync`), which serializes per-order retries, reuses `refund-order-{orderId}-{paymentIntentId}`, never restores stock a second time, and never reverts `OrderStatus` to `Approved`.

```mermaid
stateDiagram-v2
    [*] --> Pending: Order Created (COD or Stripe)
    Pending --> Approved: Payment Confirmed / Admin Approved
    Pending --> Cancelled: Cancelled before payment/approval
    Approved --> InProcess: Processing
    Approved --> Shipped: Admin Ships Order
    InProcess --> Shipped: Admin Ships Order
    Shipped --> Delivered: Admin Marks Delivered
    Approved --> RefundPending: Stripe Refund Initiated
    Cancelled --> RefundPending: Late Payment / Retry Refund
    RefundPending --> Refunded: Stripe Refund Succeeded
    RefundPending --> RefundFailed: Stripe Refund Failed
    RefundFailed --> RefundPending: Admin RetryRefundAsync
    Cancelled --> PaymentReviewRequired: Paid Webhook Missing PaymentIntentId
```

---

## 6. Product Image Storage, Normalization & Frontend Pipeline

- **Upload & Validation (`LocalProductImageStorage`):** Decodes multipart uploads or Cropper.js base64 payloads using `SkiaSharp 4.158.0`, enforces `<= 5 MB`, max `4096px` dimensions, and `.jpg/.jpeg/.png/.webp` extensions, and saves files under `wwwroot/img/products/`.
- **Client-Side Path Normalization (`wwwroot/js/shared/storefront-modals.js`):** `normalizeSafeImageUrl` normalizes Windows-style backslash database paths (`\img\products\...` -> `/img/products/...`) and relative paths (`img/...` -> `/img/...`), while blocking `//...`, `javascript:`, `data:`, and `..` traversal.
- **Graceful Placeholder Fallback:** Product, banner, category, cart, and order views attach `onerror="this.onerror=null;this.src='/img/placeholder.svg';"` so missing files render the local SVG placeholder without infinite error loops.
- **Compiled CSS & SRI:** Tailwind CSS v3 (`tailwindcss@3.4.17`) is precompiled into `wwwroot/css/tailwind.output.css` (Node-free hosting), and external CDN scripts/styles (Flowbite `3.1.2`, Chart.js `4.4.7`, SweetAlert2 `11.14.5`, Cropper.js `1.5.12`) use Subresource Integrity (`integrity` + `crossorigin="anonymous"`).
