# AccountController Module Documentation (MVC — Customer Area)

---

## Overview

### Module Responsibility
`AccountController` (`LushThreads/Areas/Customer/Controllers/AccountController.cs`) orchestrates the customer authentication, registration, password recovery, Two-Factor Authentication (2FA), and External OAuth (Google & Facebook) flows. It acts as a thin MVC orchestration layer over `IAccountService`, ASP.NET Core Identity's `SignInManager<ApplicationUser>`, `IEmailTemplateService`, `IEmailSender`, `IPublicBaseUrlResolver`, and `BaseController` device tracking.

### Business Objective
Provide a low-friction storefront onboarding experience (popup-based Google/Facebook OAuth, email OTP verification) while enforcing brute-force protection (`"auth"` rate-limiting policy), cryptographic OTP validation (`OtpService`), role-aware post-login routing, and persistent authentication cookies only when the user opts into **Remember Me**.

---

## Dependencies & Responsibilities

| Dependency | Responsibility |
|---|---|
| `BaseController` (`_userManager`, `_deviceTrackingService`) | Inherits `IsValidEmail`, `TrackUserDevice`, `GetClientRequestInfo`, and `PersistDeviceTokenCookie` |
| `IAccountService` | Validates credentials, manages registration, generates/verifies HMAC-SHA256 OTPs via `IOtpService`, handles 2FA and password resets, and manages external login provisioning/linking |
| `SignInManager<ApplicationUser>` | Issues authentication cookies (`SignInAsync`, `ExternalLoginSignInAsync`, `ConfigureExternalAuthenticationProperties`, `GetExternalLoginInfoAsync`, `SignOutAsync`) |
| `IEmailTemplateService` | Builds HTML email bodies for email confirmation, 2FA OTP, and password reset codes |
| `IEmailSender` | Dispatches emails via MailKit SMTP (or configured sender) |
| `IPublicBaseUrlResolver` | Resolves trusted public base URLs for callback links without trusting spoofed `Host` headers |
| `ILogger<AccountController>` | Logs authentication failures, OAuth callback anomalies, and exceptions |

---

## Endpoints & Route Surface

**Area:** `[Area("Customer")]` · **Class Authorization:** `[AllowAnonymous]` · **CSRF Protection:** Global `AutoValidateAntiforgeryTokenAttribute` validates all `POST` actions.

| Action | HTTP | Rate Limit | Key Parameters | Behavior |
|---|---|---|---|---|
| `Login` | `GET` / `POST` | `[EnableRateLimiting("auth")]` on POST | `LoginViewModel`, `returnUrl?` | Validates credentials; redirects to `Enter2FACode` if 2FA enabled, else signs in with `model.RememberMe` and routes via `GetPostLoginRedirectUrlAsync` |
| `Enter2FACode` | `GET` | — | — | Renders 6-digit 2FA OTP prompt using `TempData["2FAUserId"]` |
| `Verify2FA` | `POST` | `[EnableRateLimiting("auth")]` | `string code` | Verifies 2FA OTP, calls `SignInManager.SignInAsync(user, isPersistent: rememberMe)`, tracks device, and redirects |
| `Register` | `GET` / `POST` | `[EnableRateLimiting("auth")]` on POST | `RegisterViewModel` | Creates unconfirmed user, sends email OTP, and redirects to `VerifyEmailCode` |
| `VerifyEmailCode` | `GET` / `POST` | `[EnableRateLimiting("auth")]` on POST | `string code` (POST) | Verifies registration OTP via `OtpPurpose.EmailConfirmation`, confirms email, and redirects to `EmailConfirmationSuccess` |
| `ResendEmailCode` | `POST` | `[EnableRateLimiting("auth")]` | — | Re-issues email confirmation OTP (enforces cooldown in `OtpService`) |
| `EmailConfirmationSuccess` | `GET` | — | — | Displays confirmation success view |
| `ForgotPassword` | `GET` / `POST` | `[EnableRateLimiting("auth")]` on POST | `ForgotPasswordViewModel` | Generates password reset OTP without revealing account non-existence |
| `VerifyResetCode` | `GET` / `POST` | `[EnableRateLimiting("auth")]` on POST | `string code` (POST) | Validates `OtpPurpose.PasswordReset` token and stores verified state in `TempData` |
| `ResendResetCode` | `POST` | `[EnableRateLimiting("auth")]` | — | Re-issues password reset OTP |
| `ResetPassword` | `GET` / `POST` | `[EnableRateLimiting("auth")]` on POST | `ResetPasswordViewModel` | Resets password via Identity token and redirects to `ResetPasswordConfirmation` |
| `ResetPasswordConfirmation` | `GET` | — | — | Displays password reset confirmation view |
| `ExternalLogin` | `POST` | — | `provider`, `returnUrl?`, `isPopup`, `rememberMe` | Issues OAuth `ChallengeResult` and encodes `isPopup` + `rememberMe` in `ExternalLoginCallback` query parameters |
| `ExternalLoginCallback` | `GET` | — | `returnUrl?`, `remoteError?`, `isPopup`, `rememberMe` | Handles OAuth callback for existing or newly provisioned external users, preserves `rememberMe` across direct sign-in and 2FA, and returns popup `postMessage` or standard redirect |
| `Logout` | `POST` | — | — | Calls `SignInManager.SignOutAsync()` and redirects to Home |

---

## Request & Execution Flows

### 1. Normal Email/Password Login & 2FA Flow

```mermaid
flowchart TD
    A[POST /Customer/Account/Login] --> B[AccountService.ValidateLoginAsync]
    B -->|Invalid| C[ModelState Error -> Login View]
    B -->|TwoFactorEnabled| D[InitiateTwoFactorLoginAsync + Send 2FA Email]
    D --> E[TempData 2FAUserId + RememberMe -> Enter2FACode]
    E --> F[POST Verify2FA]
    F --> G[SignInManager.SignInAsync isPersistent=rememberMe]
    B -->|Valid & No 2FA| H[SignInManager.SignInAsync isPersistent=model.RememberMe]
    G --> I[TrackUserDevice + GetPostLoginRedirectUrlAsync]
    H --> I
    I -->|IsInRole Admin| J[Redirect /Admin/Analytics/Index]
    I -->|Customer| K[LocalRedirect returnUrl or /]
```

### 2. External OAuth Login & RememberMe Persistence Flow

```mermaid
flowchart TD
    A[Login/Register UI: #RememberMe checkbox] --> B[external-login-popup.js forwards rememberMe]
    B --> C[POST ExternalLogin provider, returnUrl, isPopup, rememberMe]
    C --> D[ChallengeResult -> ExternalLoginCallback?isPopup&rememberMe]
    D --> E{Existing External Login?}
    E -->|Yes| F[ExternalLoginSignInAsync isPersistent=rememberMe]
    E -->|No| G[Find/Create User + AddLoginAsync]
    G --> H{user.TwoFactorEnabled?}
    H -->|Yes| I[TempData 2FAUserId + RememberMe -> Enter2FACode]
    H -->|No| J[SignInManager.SignInAsync user, isPersistent=rememberMe]
    F --> K{SignInResult}
    K -->|RequiresTwoFactor| I
    K -->|Succeeded| L[TrackUserDevice -> PopupCallbackResult / Redirect]
    J --> L
```

> **Why RememberMe is passed explicitly:** ASP.NET Core Identity's `ExternalLoginSignInAsync(provider, key, isPersistent, bypassTwoFactor)` defaults to session cookies unless `isPersistent` is explicitly `true`. Passing `rememberMe` through `ExternalLogin` → `ExternalLoginCallback` (and storing it in `TempData["RememberMe"]` when 2FA is required) ensures external OAuth users get the exact same persistent vs. session cookie behavior as email/password users.

---

## Business Rules, Security & Design Decisions

- **Cryptographic OTP Verification:** All registration, 2FA, and password-reset codes are generated and verified by [`OtpService`](../ApplicationServices.md) using HMAC-SHA256 hashes persisted in `OtpVerifications` (with 5-minute TTL, max 5 failed attempts, and resend cooldown), never stored in plaintext or `System.Random`.
- **Rate Limiting:** Sensitive `POST` endpoints (`Login`, `Verify2FA`, `Register`, `VerifyEmailCode`, `ResendEmailCode`, `ForgotPassword`, `VerifyResetCode`, `ResendResetCode`, `ResetPassword`) are decorated with `[EnableRateLimiting("auth")]` (10 requests/minute per IP returning HTTP `429`).
- **Role-Aware Redirect & Open-Redirect Prevention:** `GetPostLoginRedirectUrlAsync` routes `SD.Admin` users to `/Admin/Analytics/Index` and validates `returnUrl` with `Url.IsLocalUrl(returnUrl)` before redirecting.
- **Account Enumeration Resistance:** `ForgotPassword` displays the verification flow consistently without disclosing whether an email address exists.
- **Popup OAuth Bridge:** When `isPopup == true`, `ExternalLoginCallback` returns a lightweight HTML script that invokes `window.opener.postMessage(...)` (checked against `window.location.origin` by [`external-login-popup.js`](../Common.md)) and closes the popup window.
- **Registered Providers:** Only **Google** and **Facebook** OAuth providers are registered in [`Program.cs`](../Program.md) when their configuration keys are present.

---

## Database Interactions & Error Handling

- **Database Tables:** Reads/writes `AspNetUsers`, `AspNetUserRoles`, `AspNetUserLogins`, `OtpVerifications`, `UserDevices`, and `SecurityActivities`.
- **Error Handling:** Validation and business rule errors are surfaced through `ModelState` and `TempData["Error"]`; unexpected exceptions are logged via `ILogger<AccountController>` and return safe user-facing messages.

---

## Related Automated Tests

- `LushThreads.Tests/Integration/ExternalLoginPersistenceTests.cs` — Verifies persistent vs. session authentication cookies for existing external users, newly registered external users, and 2FA-enabled external logins, plus `Logout` invalidation.
- `LushThreads.Tests/Services/AccountServiceTests.cs` & `LushThreads.Tests/Services/OtpServiceTests.cs` — Verifies login, registration, OTP hashing, expiration, lockout/attempt limits, and password reset behavior.
- `LushThreads.Tests/Integration/SecurityRegressionTests.cs` — Verifies anti-forgery enforcement and rate limiting on auth endpoints.
