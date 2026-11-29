# BaseController Module Documentation (MVC — Customer Area)

---

## Overview

### Module Responsibility
`BaseController` (`LushThreads/Areas/Customer/Controllers/BaseController.cs`) is a shared base controller for Customer-area controllers that mutate user identity, security, cart/checkout, or account settings. It centralizes email syntax validation, client request metadata extraction, and `DeviceToken` cookie persistence.

### Business Objective
Eliminate duplicated device-fingerprinting, IP-normalization, and HTTP-only cookie management across authenticated Customer controllers.

---

## Inheritance & Dependencies

```
BaseController : Controller (Areas/Customer/Controllers/BaseController.cs)
├── AccountController : BaseController    (tracks device on Login, 2FA, ExternalLogin)
├── CartController : BaseController       (uses _userManager for authenticated cart/checkout)
├── ProfileController : BaseController    (tracks device on security/password changes, device revocation)
└── SettingController : BaseController    (uses _userManager for preference and address updates)
```

*Note: `HomeController` inherits `Controller` directly, and `StripeWebhookController` inherits `ControllerBase`.*

| Dependency | Responsibility |
|---|---|
| `UserManager<ApplicationUser> _userManager` | Protected Identity manager exposed to subclasses |
| `IDeviceTrackingService _deviceTrackingService` | Normalizes client IPs, persists `UserDevice` + `SecurityActivity` records, and issues device tokens |

---

## Methods & Responsibilities

**Area:** `[Area("Customer")]` · Exposes **0 public HTTP route actions** (helpers only).

| Method | Visibility | Signature | Purpose |
|---|---|---|---|
| `IsValidEmail` | `public` | `bool IsValidEmail(string email)` | Validates email format via `System.Net.Mail.MailAddress` and TLD checks |
| `TrackUserDevice` | `public async` | `Task TrackUserDevice(ApplicationUser user)` | Reads client request metadata, calls `_deviceTrackingService.TrackUserDeviceAsync`, and persists `DeviceToken` cookie |
| `GetClientRequestInfo` | `protected` | `ClientRequestInfo GetClientRequestInfo()` | Extracts normalized IP, `User-Agent`, and existing `DeviceToken` cookie |
| `PersistDeviceTokenCookie` | `protected` | `void PersistDeviceTokenCookie(string? newToken)` | Sets `Response.Cookies["DeviceToken"]` when a new token is generated |

---

## Execution Flow (`TrackUserDevice`)

```mermaid
flowchart TD
    A[TrackUserDevice user] --> B[GetClientRequestInfo]
    B --> C[_deviceTrackingService.TrackUserDeviceAsync user, clientInfo]
    C --> D[PersistDeviceTokenCookie newToken]
    D --> E{newToken != null and != existing cookie?}
    E -->|Yes| F[Append DeviceToken cookie<br/>HttpOnly=true, Secure=true, SameSite=Lax, +1yr]
    E -->|No| G[No cookie write]
```

---

## Security & Architectural Notes

- **Trusted IP Forwarding:** `BaseController` uses `HttpContext.Connection.RemoteIpAddress`, which is populated safely by `app.UseForwardedHeaders()` configured in [`Program.cs`](../Program.md) rather than trusting raw `X-Forwarded-For` headers directly in controller code.
- **Hardened Device Cookie:** `DeviceToken` is written with `HttpOnly = true`, `Secure = true`, `SameSite = SameSiteMode.Lax`, and a 1-year expiration.
- **Clean Architecture Boundary:** HTTP-specific cookie and `HttpContext` reading stay in `BaseController` (Presentation layer), while IP normalization and device persistence live in [`DeviceTrackingService`](../ApplicationServices.md) (Application layer), keeping Application services testable without `HttpContext`.
