# ProfileController Module Documentation (MVC — Customer Area)

---

## Overview

### Module Responsibility
`ProfileController` (`LushThreads/Areas/Customer/Controllers/ProfileController.cs`) provides the authenticated customer self-service hub for personal profile editing, email re-verification, password changes, Two-Factor Authentication (2FA) enrollment/removal, active device management, paginated order history with self-cancellation, saved payment method viewing, and customer support contact.

### Business Objective
Empower customers to manage identity details, security posture, active sessions, and order cancellations (including Stripe refunds) safely without administrator intervention.

---

## Dependencies & Responsibilities

| Dependency | Responsibility |
|---|---|
| `BaseController` (`_userManager`, `_deviceTrackingService`) | Resolves current authenticated user and tracks `DeviceToken` on security updates |
| `IProfileService` | Executes profile field updates, OTP-backed email verification & 2FA setup, password changes, device revocation, paginated order history, and customer order cancellation/refunds |
| `IEmailSender` | Sends security notifications (email verification, 2FA OTP, password change alerts) |
| `IEmailTemplateService` | Generates HTML email bodies for profile security workflows |
| `IPublicBaseUrlResolver` | Resolves trusted base URLs for email links |
| `ILogger<ProfileController>` | Logs profile mutations and refund/security errors |

---

## Endpoints & Route Surface

**Area:** `[Area("Customer")]` · **Authorization:** `[Authorize]` · **CSRF Protection:** Global `AutoValidateAntiforgeryTokenAttribute` validates all `POST` actions.

| Action | HTTP | Parameters | Purpose |
|---|---|---|---|
| `Index` | `GET` | — | Renders `Profile/Index.cshtml` with the current user's `ProfileViewModel` |
| `UpdateName` | `POST` | `ProfileViewModel` | Updates customer full name |
| `UpdateEmail` | `POST` | `ProfileViewModel` | Updates email and resets `EmailConfirmed = false` |
| `UpdatePhone` | `POST` | `ProfileViewModel` | Updates phone number |
| `UpdateAddress` | `POST` | `ProfileViewModel` | Updates primary street address |
| `UpdatePostalCode` | `POST` | `ProfileViewModel` | Updates postal code |
| `UpdateCountry` | `POST` | `ProfileViewModel` | Updates country |
| `Security` | `GET` | — | Renders Security Center (email verification status, password, 2FA toggle) |
| `SendEmailVerificationCode` | `POST` | — | Generates OTP via `OtpService` and sends verification email |
| `VerifyEmailCode` | `GET` / `POST` | `string code` (POST) | Verifies profile email OTP and marks `EmailConfirmed = true` |
| `ChangePassword` | `GET` / `POST` | `ChangePasswordViewModel` | Verifies current password, enforces strong password rules, updates password, and sends security alert email |
| `Enable2FA` | `GET` | — | Initiates 2FA setup OTP and renders `Enable2FA.cshtml` |
| `Verify2FACode` | `POST` | `string code` | Verifies 2FA setup OTP and enables `TwoFactorEnabled` |
| `Disable2FA` | `POST` | — | Disables 2FA on the current account |
| `Resend2FACode` | `POST` | — | Re-issues 2FA setup OTP |
| `ManageDevices` | `GET` | — | Lists tracked `UserDevices` and marks the current `DeviceToken` session |
| `RemoveDevice` | `POST` | `string deviceId` | Revokes a specific non-current device |
| `RemoveInactiveDevices` | `POST` | — | Revokes all devices except the current `DeviceToken` session |
| `Orders` | `GET` | `int page = 1`, `int pageSize = 5` | Displays paginated customer order history |
| `CancelOrder` | `POST` | `int id` | Cancels customer-owned eligible order, restores stock, and initiates Stripe refund when paid |
| `Payments` | `GET` | — | Displays saved tokenized `PaymentMethods` (`CardBrand`, `Last4`, expiry) |
| `ContactUs` | `GET` | — | Renders customer support contact view |

---

## Request & Execution Flows

### Customer Order Self-Cancellation Flow

```mermaid
flowchart TD
    A[POST /Customer/Profile/CancelOrder id] --> B[ProfileService.CancelCustomerOrderAsync userId, orderId]
    B --> C{User owns order & status cancellable?}
    C -->|No| D[Return failure -> TempData Error]
    C -->|Yes| E{Paid via Stripe?}
    E -->|Yes| F[Issue Stripe Refund via IPaymentGateway]
    E -->|No COD| G[Transition to Cancelled & Restore Stock]
    F -->|Succeeded| G
    F -->|Failed| H[Transition to RefundFailed / RefundPending]
    G --> I[Redirect Profile/Orders]
    H --> I
```

---

## Business Rules, Security & Design Decisions

- **Active Desktop & Mobile Sidebar:** `_ProfileLayout.cshtml` renders the profile navigation sidebar visibly on desktop viewports (`md:flex` / sticky sidebar) alongside a slide-over drawer on mobile viewports.
- **OTP Security:** Profile email verification and 2FA enrollment codes are backed by [`OtpService`](../ApplicationServices.md) (DB-persisted HMAC-SHA256 hashes with TTL and attempt limits), not plaintext `TempData` codes.
- **Self-Device Protection:** `RemoveDevice` and `RemoveInactiveDevices` prevent deleting the active `DeviceToken` session.
- **Order Ownership & Safe Errors:** `CancelOrder` enforces strict user ownership (`orderHeader.ApplicationUserId == userId`), executes inside `IAppTransactionManager`, and surfaces safe user-facing error messages via `SafeBusinessError` without leaking raw Stripe or SQL exception details.

---

## Database Interactions & Error Handling

- **Database Tables:** `AspNetUsers`, `OtpVerifications`, `UserDevices`, `SecurityActivities`, `OrderHeaders`, `OrderDetails`, `Stocks`, `PaymentMethods`.
- **Error Handling:** Validation and business rule errors use `ModelState` and `TempData["Error"]`; success confirmations use `TempData["Success"]`.

---

## Related Automated Tests

- `LushThreads.Tests/Services/ProfileServiceTests.cs` — Verifies profile updates, 2FA/email OTP flows, device revocation, and customer order cancellation/refunds.
- `LushThreads.Tests/Integration/SecurityRegressionTests.cs` — Verifies `[Authorize]` and anti-forgery enforcement on profile mutations.
