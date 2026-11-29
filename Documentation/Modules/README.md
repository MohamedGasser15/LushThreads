# LushThreads Documentation — Modules

Per-controller, layer-by-layer, source-verified documentation for the **LushThreads** solution (`LushThreads.sln`, 6 projects, `.NET 10.0`). Every module guide explains responsibilities, dependencies, request flows, business rules, security controls, design patterns, and automated test coverage for technical study and interview preparation.

---

## Structure

```text
Documentation/
├── Architecture.md                         # Clean Architecture, Mermaid diagrams, OTP, OAuth, Stripe & DB integrity
├── Deployment.md                           # Configuration reference, Otp:SecretKey, MonsterASP & Stripe webhook guide
├── assets/
│   └── lushthreads_readme_banner.jpg       # Repository showcase banner
└── Modules/
    ├── README.md                           # This master index
    ├── MVC/
    │   ├── Customer/                       # 7 controllers — Areas/Customer/Controllers/
    │   │   ├── AccountController.md        # Auth, 2FA, OTP, Forgot/Reset Password, Popup OAuth (Google/Facebook)
    │   │   ├── BaseController.md           # Verified email check, DeviceToken cookie, IP & client info helpers
    │   │   ├── CartController.md           # Cart CRUD, OrderPricingCalculator, COD & Stripe Hosted Checkout
    │   │   ├── HomeController.md           # Home, 18/page Shop, Quick View, Category/Brand, Search, Error
    │   │   ├── ProfileController.md        # Profile, Security, Devices, Orders, Customer Cancellation
    │   │   ├── SettingController.md        # Preferences & dual shipping addresses
    │   │   └── StripeWebhookController.md  # POST /api/webhooks/stripe signature-verified payment recovery
    │   ├── Admin/                          # 7 controllers — Areas/Admin/Controllers/
    │   │   ├── ActivityController.md       # Admin audit feed
    │   │   ├── AnalyticsController.md      # Admin landing hub, User/Order/Product/Marketing/Financial dashboards
    │   │   ├── BrandController.md          # Brand CRUD
    │   │   ├── CategoryController.md       # Self-referencing Category CRUD
    │   │   ├── OrderController.md          # Order lifecycle, tracking, Stripe refunds & RetryRefund
    │   │   ├── ProductController.md        # Product CRUD, SkiaSharp cropped upload & Stocks matrix
    │   │   └── UserController.md           # User list, role edit, delete & lockout (with Demo Admin protection)
    │   ├── DomainEntities.md               # 13 persisted entities + ErrorViewModel + SD & DemoAccountPolicy
    │   ├── Repositories.md                 # ApplicationDbContext, Repository<T>, 14 repo classes, DbInitializer, CatalogSeeder
    │   ├── ApplicationServices.md          # 18 Application services, contracts, ServiceContainer DI
    │   ├── Common.md                       # ViewModels, 16 JS modules, 12 CSS files (Tailwind v3), Area layouts & modals
    │   └── Program.md                      # Program.cs, 3 DI containers, middleware pipeline, cookies, rate limiting
    ├── Seeder.md                           # LushThreads.Seeder — SeedEngine, 5 seeders, proportional targets
    └── Tests.md                            # LushThreads.Tests — 181 passing tests across 39 files
```

---

## MVC — Customer Area (7 Controllers)

| Controller | Actions | Base Class | Auth Guard | Anti-Forgery Protection | Module Doc |
|---|---:|---|---|---|---|
| `AccountController` | 21 | `BaseController` | `[AllowAnonymous]` (except `Logout`) | Global `AutoValidateAntiforgeryToken` (+ `"auth"` rate limiter) | [`MVC/Customer/AccountController.md`](./MVC/Customer/AccountController.md) |
| `BaseController` | 0 (helpers) | `Controller` | — | — | [`MVC/Customer/BaseController.md`](./MVC/Customer/BaseController.md) |
| `CartController` | 11 | `BaseController` | `[Authorize]` | Global `AutoValidateAntiforgeryToken` | [`MVC/Customer/CartController.md`](./MVC/Customer/CartController.md) |
| `HomeController` | 12 | `Controller` | Public `GET` | — (read-only `GET`) | [`MVC/Customer/HomeController.md`](./MVC/Customer/HomeController.md) |
| `ProfileController` | 24 | `BaseController` | `[Authorize]` | Global `AutoValidateAntiforgeryToken` | [`MVC/Customer/ProfileController.md`](./MVC/Customer/ProfileController.md) |
| `SettingController` | 12 | `BaseController` | `[Authorize]` | Global `AutoValidateAntiforgeryToken` (`GetUserId(User)` enforced) | [`MVC/Customer/SettingController.md`](./MVC/Customer/SettingController.md) |
| `StripeWebhookController` | 1 | `ControllerBase` | `[AllowAnonymous]` | `[IgnoreAntiforgeryToken]` (verified via `Stripe-Signature`) | [`MVC/Customer/StripeWebhookController.md`](./MVC/Customer/StripeWebhookController.md) |

---

## MVC — Admin Area (7 Controllers)

| Controller | Actions | Auth Guard | Anti-Forgery & Mutation Guard | Highlights | Module Doc |
|---|---:|---|---|---|---|
| `ActivityController` | 1 | `[Authorize(Roles = SD.Admin)]` | Read-only `GET` | Chronological `AdminActivity` viewer | [`MVC/Admin/ActivityController.md`](./MVC/Admin/ActivityController.md) |
| `AnalyticsController` | 9 | `[Authorize(Roles = SD.Admin)]` | Read-only `GET` | Admin landing (`/orders` `DayOfWeek` projection fixed) + Chart.js dashboards | [`MVC/Admin/AnalyticsController.md`](./MVC/Admin/AnalyticsController.md) |
| `BrandController` | 4 | `[Authorize(Roles = SD.Admin)]` | `[HttpPost]` + Global Anti-Forgery | Brand CRUD with `AdminActivity` logging | [`MVC/Admin/BrandController.md`](./MVC/Admin/BrandController.md) |
| `CategoryController` | 4 | `[Authorize(Roles = SD.Admin)]` | `[HttpPost]` + Global Anti-Forgery | Self-referencing Category CRUD with parent/child guards | [`MVC/Admin/CategoryController.md`](./MVC/Admin/CategoryController.md) |
| `OrderController` | 11 | `[Authorize(Roles = SD.Admin)]` | `[HttpPost]` + Global Anti-Forgery | Fulfillment transitions, Stripe refunds & `RetryRefund` | [`MVC/Admin/OrderController.md`](./MVC/Admin/OrderController.md) |
| `ProductController` | 5 | `[Authorize(Roles = SD.Admin)]` | `[HttpPost]` + Global Anti-Forgery | SkiaSharp image validation/storage + `Stocks` matrix | [`MVC/Admin/ProductController.md`](./MVC/Admin/ProductController.md) |
| `UserController` | 5 | `[Authorize(Roles = SD.Admin)]` | `[HttpPost]` + Global Anti-Forgery | Single-query `GetUserRolesMapAsync`, lockout, `DemoAccountPolicy` | [`MVC/Admin/UserController.md`](./MVC/Admin/UserController.md) |

---

## Clean Architecture Layers, Tooling & Quality (8 Files)

| Document | Scope Covered | Module Doc |
|---|---|---|
| Domain Model | 13 persisted entities (`OtpVerification` added), `ErrorViewModel`, `SD`, `DemoAccountPolicy` | [`MVC/DomainEntities.md`](./MVC/DomainEntities.md) |
| Persistence & Seed | `ApplicationDbContext`, `Repository<T>`, 14 specialized repos, `AppTransactionManager`, `DbInitializer`, `CatalogSeeder` | [`MVC/Repositories.md`](./MVC/Repositories.md) |
| Business Logic | 18 Application services, gateway/storage abstractions, `OrderPricingCalculator`, `SafeBusinessError`, `ServiceContainer` | [`MVC/ApplicationServices.md`](./MVC/ApplicationServices.md) |
| UI & Contracts | ViewModels, 16 JS modules (`storefront-modals.js`, `external-login-popup.js`), 12 CSS files (compiled Tailwind v3) | [`MVC/Common.md`](./MVC/Common.md) |
| Host & Pipeline | `Program.cs`, 3 DI containers, `PublicBaseUrlResolver`, `ConfigureApplicationCookie`, `"auth"` rate limiter | [`MVC/Program.md`](./MVC/Program.md) |
| CLI Seeder | `LushThreads.Seeder`: `SeedEngine`, `--users`/`--products`/`--orders`, proportional targets | [`Seeder.md`](./Seeder.md) |
| Test Suite | `LushThreads.Tests`: **181 passing tests** across 39 files (`xUnit`, `Moq`, LocalDB concurrency, `WebApplicationFactory`) | [`Tests.md`](./Tests.md) |

---

## Current Limitations & Architectural Notes

1. **Legacy Entity Naming Preserved for EF Compatibility:** `LushThreads.Domain/Entites/` folder name, `ApplicationUser.PaymentMehtod`, `Product.brand_Id`, and `OrderDetail.price` are intentionally preserved to avoid breaking existing database mappings and Razor bindings.
2. **Stripe Test Mode:** Payment processing and webhook verification target Stripe Test Mode (`sk_test_` / `pk_test_` / `whsec_`).
3. **Unused OAuth Keys in Schema:** `appsettings.json` includes placeholder `Microsoft` keys, while only Google and Facebook OAuth are registered in `PresentationContainer.cs`.
4. **Live Provider Verification:** Automated tests mock Stripe/SMTP/OAuth; live provider delivery is verified manually against the hosted environment (`https://lushthreads.runasp.net/`).
