# Startup, DI Containers & HTTP Pipeline (`Program.cs`)

---

## Overview

Complete startup reference for `LushThreads.Web` (`LushThreads/Program.cs`), covering the three DI containers (`InfrastructureContainer`, `ServiceContainer`, `PresentationContainer`), cookie/antiforgery/forwarded-header configuration, rate limiting, middleware ordering, and startup seeding.

---

## 1. Layer Registration Order (`Program.cs`)

| Order | Call | Registered Services |
|---|---|---|
| 1 | `builder.Services.AddLogging()` | Logging providers |
| 2 | `AddInfrastructureServices(builder.Configuration)` | `ApplicationDbContext` (SQL Server), Identity (`ApplicationUser`, `IdentityRole`, `RequiredLength = 8`, `RequireDigit = true`, `RequireUniqueEmail = true`), `ConfigureApplicationCookie` (`LoginPath = "/Customer/Account/Login"`, `LogoutPath = "/Customer/Account/Logout"`), `StripeSettings`, `IRepository<>` + 14 specialized repos, `AppTransactionManager`, `StripePaymentGateway`, `StripeWebhookVerifier`, `LocalProductImageStorage`, `EmailSender` (`MailKit`) |
| 3 | `AddApplicationServices()` | `IMemoryCache`, `IHttpClientFactory`, and all 18 scoped Application services (`OtpService`, `CartService`, `OrderService`, etc.) |
| 4 | `AddPresentationServices(builder.Configuration)` | `AddControllersWithViews` with global `AutoValidateAntiforgeryTokenAttribute`, `PublicBaseUrlResolver`, Google & Facebook OAuth (`AddGoogle`, `AddFacebook`), hardened `AddSession` (`HttpOnly`, `SecurePolicy.Always`, `SameSite=Lax`, 30m idle timeout), `AddResponseCompression`, `"auth"` `AddRateLimiter`, `IHttpContextAccessor` |

### `"auth"` Fixed-Window Rate Limiter (`PresentationContainer.cs`)
- **Policy:** `"auth"` (`429 TooManyRequests` on limit)
- **Partition Key:** Client `RemoteIpAddress` (`?? "unknown"`)
- **Limit:** `10` requests per `1` minute, `QueueLimit = 0`
- **Applied On:** `AccountController` POST endpoints (`Login`, `Register`, `ResendEmailCode`, `ForgotPassword`, `ResendResetCode`)

---

## 2. HTTP Middleware Pipeline (`Program.cs`)

```mermaid
flowchart TD
    A[Incoming HTTP Request] --> B[UseForwardedHeaders]
    B --> C{IsDevelopment?}
    C -->|Yes| D[UseDeveloperExceptionPage]
    C -->|No| E[UseExceptionHandler /Home/Error<br/>UseStatusCodePagesWithReExecute /Home/Error/statusCode<br/>UseHsts + UseResponseCompression]
    D --> F[UseHttpsRedirection]
    E --> F
    F --> G[Security Headers Middleware<br/>X-Content-Type-Options, X-Frame-Options, Referrer-Policy]
    G --> H[UseStaticFiles]
    H --> I[UseRouting]
    I --> J[UseRateLimiter]
    J --> K[UseAuthentication]
    K --> L[UseAuthorization]
    L --> M[UseSession]
    M --> N[MapControllerRoute default + StripeWebhookController attribute route + catch-all 404]
```

### Key Production Behaviors
- **Proxy Support:** `UseForwardedHeaders` processes `X-Forwarded-For` and `X-Forwarded-Proto` so HTTPS redirects and IP logging work behind MonsterASP / IIS reverse proxies.
- **Trusted Public URL (`PublicBaseUrlResolver`):** Rejects untrusted `Host` header spoofing in Production by requiring `App:PublicBaseUrl` (strict HTTPS origin).
- **OTP Startup Validation:** `OtpService` requires `Otp:SecretKey` (`>= 32` UTF-8 bytes, non-placeholder) in non-Development/Testing environments; missing/invalid values throw `InvalidOperationException` (HTTP 500).
- **Stripe Configuration:** `StripeConfiguration.ApiKey` is set from `Stripe:SecretKey`; `StripeWebhookVerifier` reads `Stripe:WebhookSecret` via `IOptions<StripeSettings>`.
- **Routing:** `default` route `{area=Customer}/{controller=Home}/{action=Home}/{id?}`, attribute route `POST /api/webhooks/stripe` (`StripeWebhookController`), and `catch-all` `{*url}` -> `Home/Error(404)`.
- **Startup Seeding:** `DbInitializer.InitializeAsync` runs inside a startup scope before `app.Run()`.
