# LushThreads — Configuration, Deployment & Verification Guide

This guide documents exact configuration keys, secret generation, MonsterASP deployment using `site23310-WebDeploy.pubxml`, Stripe webhook setup, and troubleshooting.

---

## 1. Configuration Keys Reference

| Key | Required in Production? | Purpose & Notes |
|---|---|---|
| `ConnectionStrings:DefaultConnectionString` | **Mandatory** | SQL Server connection string. |
| `App:PublicBaseUrl` | **Mandatory** | Exact HTTPS public origin (e.g., `https://lushthreads.runasp.net`) used for Stripe callbacks, password reset links, and email confirmation links. |
| `Otp:SecretKey` | **Mandatory** | HMAC-SHA256 signing secret (`>= 32` UTF-8 bytes, non-placeholder) for DB-backed OTPs. |
| `Stripe:SecretKey` | **Mandatory** (for card payments) | Stripe API secret key (`sk_test_...` for Test Mode). |
| `Stripe:PublishKey` | **Mandatory** (for card payments) | Stripe publishable key (`pk_test_...`). |
| `Stripe:WebhookSecret` | **Mandatory** (for webhook recovery) | Stripe webhook signing secret (`whsec_...`) for `POST /api/webhooks/stripe`. |
| `GoogleSMTP:Host`, `Port`, `Username`, `Password`, `EnableSsl` | **Mandatory** (for email/OTP) | MailKit SMTP settings (`smtp.gmail.com`, port `587`, SSL `true`, 16-char App Password). |
| `Google:ClientId`, `Google:ClientSecret` | Optional | Enables Google OAuth login (`PresentationContainer.cs`). |
| `Facebook:ClientId`, `Facebook:ClientSecret` | Optional | Enables Facebook OAuth login (`PresentationContainer.cs`). |
| `Otp:ResendCooldownSeconds`, `MaxRequestsPerWindow`, `RequestWindowMinutes`, `MaxFailedAttempts` | Optional (Defaults: `60`, `5`, `15`, `5`) | OTP rate-limiting and lockout thresholds. |
| `App:SeedDemoAdmin`, `App:DemoAdminPassword` | Optional (Dev seeding) | Controls local Demo Admin seeding (`admin@example.com`). |

*(Note: `Microsoft:ClientId` / `Microsoft:ClientSecret` in `appsettings.json` are unused placeholders; only Google and Facebook schemes are registered.)*

### Why an Invalid `Otp:SecretKey` Causes an HTTP 500 Startup Failure
In `LushThreads.Application/Services/OtpService.cs`, `OtpService` validates `Otp:SecretKey` at construction time. In `Development` or `Testing`, a missing/short key logs a warning and falls back to an ephemeral per-process key. In **Production** (or any non-Dev/Test environment), a missing, placeholder (`YOUR_...`), or `< 32`-byte `Otp:SecretKey` throws `InvalidOperationException`, causing requests to fail with HTTP 500 on startup.

Generate a cryptographically random 32+ byte secret:

```bash
# OpenSSL / Linux / macOS / Git Bash
openssl rand -base64 32
```

```powershell
# PowerShell
[Convert]::ToBase64String((1..32 | ForEach-Object { Get-Random -Maximum 256 }))
```

---

## 2. Local Secret Setup (`dotnet user-secrets`)

```bash
dotnet user-secrets set "ConnectionStrings:DefaultConnectionString" "Server=(localdb)\\MSSQLLocalDB;Database=LushThreads;Trusted_Connection=True;TrustServerCertificate=True;" --project LushThreads/LushThreads.Web.csproj
dotnet user-secrets set "Otp:SecretKey" "<generated-32-byte-base64-secret>" --project LushThreads/LushThreads.Web.csproj
dotnet user-secrets set "App:PublicBaseUrl" "https://localhost:7196" --project LushThreads/LushThreads.Web.csproj
dotnet user-secrets set "Stripe:SecretKey" "sk_test_..." --project LushThreads/LushThreads.Web.csproj
dotnet user-secrets set "Stripe:PublishKey" "pk_test_..." --project LushThreads/LushThreads.Web.csproj
dotnet user-secrets set "Stripe:WebhookSecret" "whsec_..." --project LushThreads/LushThreads.Web.csproj
```

---

## 3. Stripe Test Mode Webhook Setup

- **Live Deployed Endpoint:** `https://lushthreads.runasp.net/api/webhooks/stripe`
- **Required Events:**
  - `checkout.session.completed`
  - `checkout.session.async_payment_succeeded`
- **Dashboard Setup:** In **Stripe Dashboard (Test Mode) -> Developers -> Webhooks -> Add endpoint**, enter `https://lushthreads.runasp.net/api/webhooks/stripe`, select the two events above, and copy the signing secret (`whsec_...`) into `Stripe__WebhookSecret` on the host.
- **Local CLI Forwarding:**
  ```bash
  stripe listen --forward-to https://localhost:7196/api/webhooks/stripe --events checkout.session.completed,checkout.session.async_payment_succeeded
  ```

---

## 4. MonsterASP Deployment Checklist (`site23310-WebDeploy.pubxml`)

1. **Verify Runtime & Bitness:** Confirm `.NET 10.0` IIS Hosting Bundle is active on MonsterASP and match the IIS application pool bitness (`win-x64` vs `win-x86`) with `libSkiaSharp.dll` (or publish self-contained if required).
2. **Backup Database & Uploaded Media:** Take a verified SQL Server `.bak` backup and download `wwwroot/img/products/` via FTP/SFTP before upgrading.
3. **Check Hosted Migration History & Apply Migrations:**
   Query `SELECT MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId` on the hosted database, generate a reviewed idempotent SQL script if upgrading an existing database (`dotnet ef migrations script <last-hosted-migration-id> --idempotent --project LushThreads.Infrastructure --startup-project LushThreads -o migrate_to_latest.sql`), enable `app_offline.htm` during incompatible constraint/index upgrades, and apply the script before routing traffic.
4. **Configure Production Environment Variables:** Set `ASPNETCORE_ENVIRONMENT=Production` and all mandatory keys (`ConnectionStrings__DefaultConnectionString`, `App__PublicBaseUrl`, `Otp__SecretKey`, `Stripe__SecretKey`, `Stripe__PublishKey`, `Stripe__WebhookSecret`, `GoogleSMTP__*`, and OAuth secrets) in MonsterASP Application Settings (never in committed files).
5. **Precompiled Frontend (Node-Free):** Run `cd LushThreads && npm ci && npm run build:css` locally when CSS changes; MonsterASP does not require Node.js.
6. **Publish & Preserve Uploaded Images:** Publish `LushThreads.Web` (`Release | Any CPU`) via Visual Studio `site23310-WebDeploy.pubxml`. Keep `SkipExtraFilesOnServer = true` so existing uploaded product images in `wwwroot/img/products/` are **not** deleted during publish.

---

## 5. Troubleshooting Common Startup & Deployment Issues

- **HTTP 500 immediately after startup:** Verify `Otp:SecretKey` is set in Production (`>= 32` UTF-8 bytes, not `YOUR_OTP_SECRET_KEY`), `App:PublicBaseUrl` is a valid `https://` origin, and `ConnectionStrings:DefaultConnectionString` is reachable.
- **External OAuth login fails or redirects to wrong host:** Verify `App:PublicBaseUrl` matches `https://lushthreads.runasp.net` and that Google/Facebook OAuth redirect URIs include `/signin-google` and `/signin-facebook`.
- **Stripe webhook returns `400` or `500`:** `500` indicates missing/placeholder `Stripe:WebhookSecret`; `400` indicates mismatched `Stripe:WebhookSecret`, stale timestamp (> 300s), or livemode mismatch (`sk_test_` vs live event).
- **Product images in `Shop` or `New Arrivals` show placeholder:** Ensure `wwwroot/js/shared/storefront-modals.js` is published (`normalizeSafeImageUrl` normalizes `\img\products\...` backslash paths) and hard-refresh browser cache (`Ctrl+F5`).

---

## 6. Verification & Test Scope

- **Automated Release Suite (`181/181` passing, `0` warnings, `0` errors):** Covers unit tests (`Moq`), `ArchitectureTests`, `WebApplicationFactory` integration tests (`SecurityIntegrationTests`, `Phase6FrontendTests`, `StabilizationCoverageTests`, `ExternalLoginPersistenceTests`), and isolated SQL Server LocalDB concurrency/migration tests (`SqlServerOrderConcurrencyTests`, `SqlServerOtpIntegrationTests`, `SqlServerWebhookConcurrencyTests`, `PaymentSafetyRegressionTests`).
- **Automated Browser Checks:** Headless Chrome (`playwright-core`) verified local storefront rendering, image fallback/normalization, cart, COD checkout, Stripe redirect initiation, analytics dashboards, and logout cookie invalidation.
- **Manual Live-Provider Verification:** Live SMTP email delivery, live Google/Facebook OAuth round-trips, and live Stripe CLI/Dashboard webhook deliveries require real provider credentials and manual confirmation on the deployed host.

---

## 7. CI/CD & MonsterASP Automated Deployment

- **CI/CD Pipeline:** [`.github/workflows/ci.yml`](../.github/workflows/ci.yml) runs on `windows-latest` for pushes/PRs to `master` and `workflow_dispatch`. It compiles Tailwind CSS, validates JS syntax, scans npm/NuGet vulnerabilities, builds in `Release` (`TreatWarningsAsErrors=true`), verifies no pending EF Core model changes, runs all **181** tests against isolated **SQL Server LocalDB** instances, packages a sanitized `lushthreads-release` artifact, and—on `master`—installs `webdeploy` via Chocolatey if needed and deploys that exact validated artifact to the GitHub `production` Environment via `msdeploy.exe` (`WMSVC`).
- **Production Protection:** Deployment enforces strict TLS validation (no `-allowUntrusted`), preserves `wwwroot/img/products/` and server-side configuration (`-enableRule:DoNotDeleteRule` + `-skip` rules), safely restarts IIS (`-enableRule:AppOffline`), and verifies `https://lushthreads.runasp.net/` returns HTTP `200`.
- **Database Migration Gate:** Automated deployment **never** executes EF Core migrations and enforces a persistent, fail-closed gate comparing the latest repository migration in `LushThreads.Infrastructure/Migrations/` against the GitHub Variable `PRODUCTION_APPLIED_MIGRATION` (unless explicitly overridden via `workflow_dispatch` with `confirm_migrations_applied=true` after manual SQL script application). See the [CI/CD Guide](CI-CD.md) for required GitHub Secrets, Environment approval setup, and data-safe rollback steps.
