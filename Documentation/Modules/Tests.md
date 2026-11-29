# Tests Reference (LushThreads.Tests)

---

## Overview

`LushThreads.Tests` is the automated verification suite covering all five source projects (`Domain`, `Application`, `Infrastructure`, `Web`, `Seeder`) plus Clean Architecture dependency rules, SQL Server LocalDB concurrency/constraints, Stripe webhook recovery, and `WebApplicationFactory` integration tests.

---

## Project Setup (`LushThreads.Tests.csproj`)

| Aspect | Value |
|---|---|
| Target Framework | `net10.0` |
| Test Framework | **xUnit `2.5.3`** (`181` passing tests across `39` test files) |
| Mocking | **Moq `4.21.0`** |
| Integration Hosts | `Microsoft.AspNetCore.Mvc.Testing 10.0.15` (`WebApplicationFactory`) |
| Databases | `Microsoft.EntityFrameworkCore.InMemory 10.0.15` + isolated **SQL Server LocalDB** (`(localdb)\MSSQLLocalDB`) |

**Verification Commands:**
```bash
dotnet build LushThreads.sln -c Release --no-incremental
dotnet test LushThreads.Tests/LushThreads.Tests.csproj -c Release --no-build
```

---

## Test Suite Breakdown (`39` Files, `181` Passing Tests)

### 1. Architecture & Domain
- `ArchitectureTests.cs`: Enforces Clean Architecture dependency direction (`Domain` has zero ASP.NET/EF/Stripe/SkiaSharp refs; `Application` has zero HTTP/Stripe/SkiaSharp/Infrastructure refs).
- `DomainTests.cs`: Verifies `Product.IsNewArrival`, `CartItem.Total`, `SD`, and `DemoAccountPolicy` constants.

### 2. Application Services (`18` Service Test Files)
Covers all 18 services (`AccountServiceTests`, `AdminActivityServiceTests`, `BrandServiceTests`, `CartServiceTests`, `CategoryServiceTests`, `DeviceTrackingServiceTests`, `EmailTemplateServiceTests`, `HomeServiceTests`, `IpLocationServiceTests`, `OrderAnalyticsServiceTests`, `OrderServiceTests`, `OtpServiceTests`, `ProductAnalyticsServiceTests`, `ProductServiceTests`, `ProfileServiceTests`, `SettingServiceTests`, `UserAnalyticsServiceTests`, `UserServiceTests`).

### 3. Security, Concurrency & Phase Verification Suites
- `Phase1SecurityUnitTests.cs`: Demo Admin protection, account lockout, and role/privilege guards.
- `Phase2PaymentAndOrderUnitTests.cs`: `OrderPricingCalculator`, minor-unit conversion, idempotent Stripe session/refund handling, and `OrderStatusTransitions`.
- `Phase3DatabaseIntegrityTests.cs` & `Phase3PerformanceBenchmarkTests.cs`: EF Core constraints, unique indexes, and query projection checks.
- `Phase4VerificationTests.cs`: `PublicBaseUrlResolver` host-header spoofing defense and architecture boundary checks.
- `Phase5VerificationTests.cs`: `SafeBusinessError` filtering and safe controller error masking.
- `Phase6FrontendTests.cs`: Compiled `tailwind.output.css`, SRI asset checks, `storefront-modals.js` backslash normalization (`normalizeSafeImageUrl`), and `/img/placeholder.svg`.

### 4. Stripe Webhook, Payment Safety & External Auth Persistence
- `StripeWebhookTests.cs`: `StripeWebhookVerifier` HMAC-SHA256 signature validation (valid, missing, invalid, expired), HTTP status mapping (`200`, `400`, `503`), unpaid/unsupported event handling, mismatched currency/amount/metadata/`SessionId`, duplicate delivery, and transient DB failure + retry.
- `SqlServerWebhookConcurrencyTests.cs`: Isolated SQL Server LocalDB tests for concurrent duplicate webhooks, concurrent browser + webhook confirmation, insufficient inventory compensating refund, and `OrderRepository.GetSalesByDayOfWeekAsync` relational regression.
- `PaymentSafetyRegressionTests.cs`: Isolated SQL Server LocalDB + `WebApplicationFactory` tests for valid paid webhook after local cancellation, invalid binding on cancelled order, concurrent late webhooks, `TemporaryRefundFailure -> RefundFailed -> RetryRefundAsync -> Refunded`, `RefundPending` recovery, concurrent refund retries, unpersisted-`SessionId` `503` -> retry `200`, and `RetryRefund` admin auth + antiforgery enforcement.
- `ExternalLoginPersistenceTests.cs`: Google/Facebook/Microsoft `RememberMe` persistence across existing linked users, first-time email linking, newly created external users, non-bypassed 2FA, `AuthenticationProperties.IsPersistent`, and `.AspNetCore.Identity.Application` cookie `expires=` verification.

### 5. Integration, Infrastructure & Seeder
- `SecurityIntegrationTests.cs` & `StabilizationCoverageTests.cs`: `WebApplicationFactory` tests for antiforgery enforcement, admin authorization, `/Customer/Account/Login` redirect (`ConfigureApplicationCookie`), and `/api/webhooks/stripe` anonymous signature validation.
- `SqlServerOrderConcurrencyTests.cs` & `SqlServerOtpIntegrationTests.cs`: Isolated SQL Server LocalDB atomic stock deduction, `RowVersion`, and HMAC-SHA256 `OtpVerification` persistence.
- `InfrastructureTests.cs`, `AccountControllerTests.cs`, `WebControllerTests.cs`, `SeederTests.cs`.

---

## Verified Execution Results & Scope Boundaries

- **Latest Release Run:** `Passed: 181, Failed: 0, Skipped: 0, Total: 181` (`0` compiler warnings, `0` errors).
- **CI Execution:** Executed automatically on `windows-latest` in [`.github/workflows/ci.yml`](../../.github/workflows/ci.yml) after starting `(localdb)\MSSQLLocalDB`, uploading `.trx` results as the `test-results` artifact (`if: always()`). See [CI/CD Guide](../../Documentation/CI-CD.md).
- **Important Distinction:** Unit and `WebApplicationFactory` tests mock external Stripe HTTP calls, SMTP (`IEmailSender`), and external OAuth callbacks. Live provider round-trips must be verified manually against real credentials/Stripe CLI.
