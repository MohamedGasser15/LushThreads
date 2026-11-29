<div align="center">

  <img src="./Documentation/assets/lushthreads_readme_banner.jpg" alt="LushThreads E-Commerce Platform Banner" width="100%" style="border-radius: 14px; box-shadow: 0 12px 36px rgba(0,0,0,0.18);" />

  <br/><br/>

  [![.NET 10](https://img.shields.io/badge/.NET%2010.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com)
  [![ASP.NET Core MVC](https://img.shields.io/badge/ASP.NET%20Core%20MVC-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/apps/aspnet/mvc)
  [![SQL Server](https://img.shields.io/badge/Database-SQL%20Server%20%2B%20EF%20Core%2010-CC292B?style=for-the-badge&logo=microsoftsqlserver&logoColor=white)](https://www.microsoft.com/sql-server)
  [![xUnit Tests](https://img.shields.io/badge/Tests-181%20Passing-16A34A?style=for-the-badge&logo=xunit&logoColor=white)](#-testing)
  [![LushThreads CI/CD](https://github.com/MohamedGasser15/LushThreads/actions/workflows/ci.yml/badge.svg)](https://github.com/MohamedGasser15/LushThreads/actions/workflows/ci.yml)

  <p align="center">
    <b>Full-stack clothing e-commerce platform built with ASP.NET Core 10.0 MVC, EF Core 10, SQL Server, and Clean Architecture.</b><br/>
    Live Demo: <a href="https://lushthreads.runasp.net/">https://lushthreads.runasp.net/</a>
  </p>

  <p align="center">
    <a href="#-architecture-overview">Architecture</a> •
    <a href="#-main-features">Features</a> •
    <a href="#-technology-stack">Tech Stack</a> •
    <a href="#-local-setup--configuration">Setup</a> •
    <a href="#-testing">Testing</a> •
    <a href="./Documentation/Architecture.md">Architecture Docs</a> •
    <a href="./Documentation/CI-CD.md">CI/CD Guide</a> •
    <a href="./Documentation/Deployment.md">Deployment Guide</a>
  </p>

</div>

---

## 📋 Project Overview

**LushThreads** (`LushThreads.sln`) is an e-commerce web application separating customer shopping, authentication, and order management from an executive admin portal. It enforces Clean Architecture boundaries (`Domain ← Application ← Infrastructure ← Web`), transactional SQL Server inventory and order state transitions, Stripe Test Mode checkout with asynchronous webhook recovery, and a compiled Tailwind CSS v3 frontend.

---

## ✨ Main Features

- **Customer Storefront (`Areas/Customer`):**
  - Featured Products, New Arrivals carousel, paginated Shop grid (`pageSize = 18`), recursive Category/Brand filtering, Search, Quick View, and Size availability modals (`wwwroot/js/shared/storefront-modals.js`).
  - Persistent database cart, Cash on Delivery (COD), and **Stripe Checkout (Test Mode)** with `OrderPricingCalculator` (`$10` shipping, free `> $100`, `8%` tax).
  - Profile & Security Center: order history, customer cancellation, active device tracking/revocation, and dual shipping addresses.
- **Authentication, OTP & External OAuth:**
  - ASP.NET Core Identity with DB-backed HMAC-SHA256 `OtpVerification` codes (expiry, rate limiting, and attempt lockout) for email confirmation, 2FA, and password reset.
  - Popup **Google & Facebook OAuth** (`external-login-popup.js`) preserving the login page's `Remember Me` persistence preference across OAuth redirects and callbacks.
  - Protected Demo Admin policy (`DemoAccountPolicy`) preventing deletion, lockouts, role demotion, or credential changes on the demo admin account.
- **Stripe Webhook Recovery & Refunds:**
  - `POST /api/webhooks/stripe` verifies `Stripe-Signature` via `StripeWebhookVerifier` and shares the idempotent `ConfirmPaidCheckoutSessionAsync` pipeline with browser `OrderConfirmation`.
  - Handles browser-closed checkouts, concurrent webhook/browser races, `SessionId` persistence races (`503`), late-payment refunds after cancellation, and Admin **Retry Refund** recovery for `RefundFailed` / `RefundPending` orders.
- **Admin Portal (`Areas/Admin`):**
  - Multi-dashboard Chart.js analytics (`Financial`, `Order`, `Product`, `User`, `Marketing`), SkiaSharp-validated cropped product image uploads, stock matrix management, order lifecycle transitions, and `AdminActivity` audit logs.

---

## 🛠️ Technology Stack

| Layer / Area | Technology | Verified Version / Notes |
|---|---|---|
| **Framework** | ASP.NET Core MVC | `net10.0` (6 Customer + 7 Admin + 1 Webhook Controller) |
| **ORM & Database** | Entity Framework Core + SQL Server | `10.0.15`, Code-First Migrations, `CHECK` & unique constraints |
| **Identity & OAuth** | ASP.NET Core Identity + Google & Facebook OAuth | `10.0.15`, Roles (`Admin`, `User`), HMAC-SHA256 OTP |
| **Payments** | `Stripe.net` | `48.0.0` (Test Mode Checkout, Webhooks, Idempotent Refunds) |
| **Imaging & Email** | `SkiaSharp` + `MailKit` | `4.158.0` image validation/resizing + `4.16.0` SMTP emails |
| **Frontend** | Razor Views + Tailwind CSS CLI + Vanilla JS | `tailwindcss@3.4.17` (`tailwind.output.css`), SRI-pinned CDNs |
| **Testing** | `xUnit` + `Moq` + `WebApplicationFactory` + LocalDB | `181` passing tests, `0` compiler warnings, `0` build errors |

---

## 🏛️ Architecture Overview

Dependency direction flows strictly inward (`Web / Infrastructure → Application → Domain`) and is enforced by `ArchitectureTests`:

```text
LushThreads/
├── LushThreads.Domain/           # Entities, DomainConstants (SD), DemoAccountPolicy (zero ASP.NET/EF deps)
├── LushThreads.Application/      # Services, Contracts, OrderPricingCalculator, SafeBusinessError, ViewModels
├── LushThreads.Infrastructure/   # EF Core 10 DbContext, Repositories, Stripe.net, SkiaSharp, MailKit, Seeder
├── LushThreads/                  # ASP.NET Core 10 MVC Web App, Razor Views, Compiled Tailwind CSS, JS
├── LushThreads.Seeder/           # Standalone CLI database seeder (catalog.json + scaled demo data)
├── LushThreads.Tests/            # 181 xUnit unit, architecture, LocalDB concurrency & integration tests
└── Documentation/                # Architecture.md, Deployment.md & module documentation
```

For sequence diagrams, state machines, and security details, see [`Documentation/Architecture.md`](./Documentation/Architecture.md).

---

## 🚀 Local Setup & Configuration

### Prerequisites
- [.NET 10.0 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- SQL Server (LocalDB, Express, or Developer Edition)
- Node.js 20+ *(optional locally; only needed if editing Tailwind utilities)*

### Configure Local Secrets (`dotnet user-secrets`)
`appsettings.json` and `appsettings.Development.json` contain placeholder values only. Set your local secrets:

```bash
dotnet user-secrets set "ConnectionStrings:DefaultConnectionString" "Server=(localdb)\\MSSQLLocalDB;Database=LushThreads;Trusted_Connection=True;TrustServerCertificate=True;" --project LushThreads/LushThreads.Web.csproj
dotnet user-secrets set "Otp:SecretKey" "<32+-byte-random-base64-secret>" --project LushThreads/LushThreads.Web.csproj
dotnet user-secrets set "App:PublicBaseUrl" "https://localhost:7196" --project LushThreads/LushThreads.Web.csproj
dotnet user-secrets set "Stripe:SecretKey" "sk_test_..." --project LushThreads/LushThreads.Web.csproj
dotnet user-secrets set "Stripe:PublishKey" "pk_test_..." --project LushThreads/LushThreads.Web.csproj
dotnet user-secrets set "Stripe:WebhookSecret" "whsec_..." --project LushThreads/LushThreads.Web.csproj
```

Optional SMTP & OAuth keys (`GoogleSMTP:*`, `Google:*`, `Facebook:*`) and full key reference are documented in [`Documentation/Deployment.md`](./Documentation/Deployment.md).

### Database Setup & Run

```bash
dotnet restore LushThreads.sln
dotnet ef database update --project LushThreads.Infrastructure --startup-project LushThreads
dotnet run --project LushThreads
```

Optional CLI Seeder (populates catalog and scaled demo analytics):

```bash
dotnet run --project LushThreads.Seeder -c Release
```

---

## 🧪 Testing

Run the full Release build and automated test suite (`181` passing tests, `0` warnings, `0` errors):

```bash
dotnet build LushThreads.sln -c Release --no-incremental
dotnet test LushThreads.Tests/LushThreads.Tests.csproj -c Release --no-build
```

- **Included in `181` automated tests:** Unit tests (Moq), `ArchitectureTests`, `WebApplicationFactory` integration tests (`SecurityIntegrationTests`, `Phase6FrontendTests`, `StabilizationCoverageTests`, `ExternalLoginPersistenceTests`), and isolated SQL Server LocalDB concurrency/regression tests (`SqlServerOrderConcurrencyTests`, `SqlServerOtpIntegrationTests`, `SqlServerWebhookConcurrencyTests`, `PaymentSafetyRegressionTests`).
- **Mocked / Isolated vs. Live:** Stripe API, SMTP, and OAuth provider calls in `LushThreads.Tests` use mocks or isolated test doubles; live external provider round-trips require real credentials or Stripe CLI (`stripe listen --forward-to https://localhost:7196/api/webhooks/stripe`).

---

## ☁️ Deployment Overview

- **Live Deployment:** [`https://lushthreads.runasp.net/`](https://lushthreads.runasp.net/) (MonsterASP / IIS, Node-free using precompiled `wwwroot/css/tailwind.output.css`).
- **Stripe Webhook Endpoint:** `https://lushthreads.runasp.net/api/webhooks/stripe` (`checkout.session.completed`, `checkout.session.async_payment_succeeded`).
- See [`Documentation/Deployment.md`](./Documentation/Deployment.md) for required production variables, `Otp:SecretKey` generation, migration steps, `SkipExtraFilesOnServer` image preservation, and troubleshooting.

---

## ⚠️ Known Limitations

- **Stripe Test Mode:** Configured for Stripe Test Mode (`sk_test_` / `pk_test_` / `whsec_`) for portfolio demonstration.
- **Seeded Catalog Media:** Sample product filenames from `catalog.json` without physical binaries on disk fall back cleanly to `/img/placeholder.svg`; admin uploads via `/Admin/Product/Upsert` persist under `wwwroot/img/products/`.
- **External OAuth Providers:** Google and Facebook OAuth are registered in `PresentationContainer.cs`; `Microsoft` keys in `appsettings.json` are inactive placeholders.
- **Test Coverage Scope:** Automated tests verify business logic, SQL Server concurrency, and security boundaries (`Web` Razor views rely primarily on browser/manual verification).

---

## 📚 Documentation Index

- [`Documentation/Architecture.md`](./Documentation/Architecture.md) — Clean Architecture, Mermaid diagrams, OTP, OAuth persistence, Stripe webhook & refund recovery, image pipeline, and DB integrity
- [`Documentation/Deployment.md`](./Documentation/Deployment.md) — Configuration reference, `Otp:SecretKey` generation, MonsterASP deployment checklist, Stripe webhook setup, and troubleshooting
- [`Documentation/Modules/README.md`](./Documentation/Modules/README.md) — Detailed controller, service, repository, and test module index
