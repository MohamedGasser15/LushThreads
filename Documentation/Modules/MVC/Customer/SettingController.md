# SettingController Module Documentation (MVC — Customer Area)

---

## Overview

### Module Responsibility
`SettingController` (`LushThreads/Areas/Customer/Controllers/SettingController.cs`) manages persistent customer preferences (language, currency, default payment method, preferred carriers) and dual-slot shipping address management (Primary `StreetAddress` and Secondary `StreetAddress2`), plus Shipping, Notifications, and Privacy informational views.

### Business Objective
Persist customer shopping and checkout defaults across sessions so preferences and addresses are pre-selected during checkout.

---

## Dependencies & Responsibilities

| Dependency | Responsibility |
|---|---|
| `BaseController` (`_userManager`, `_deviceTrackingService`) | Resolves the authenticated `userId` via `_userManager.GetUserId(User)` |
| `ISettingService` | Reads and updates user preference fields and primary/secondary shipping addresses |
| `IAdminActivityService` | Logs account setting audit entries |

---

## Endpoints & Route Surface

**Area:** `[Area("Customer")]` · **Authorization:** `[Authorize]` · **CSRF Protection:** Global `AutoValidateAntiforgeryTokenAttribute` validates all `POST` actions.

| Action | HTTP | Parameters | Behavior |
|---|---|---|---|
| `Index` | `GET` | — | Renders `Setting/Index.cshtml` for the authenticated user |
| `ChangeLanguage` | `POST` | `string PreferredLanguage` | Updates `PreferredLanguage` |
| `ChangeCurrency` | `POST` | `string Currency` | Updates `Currency` |
| `ChangePayment` | `POST` | `string PaymentMethod` | Updates `PaymentMehtod` *(entity column name)* |
| `ChangePreferredCarriers` | `POST` | `string PreferredCarriers` | Updates `PreferredCarriers` |
| `UpdatePrimaryAddress` | `POST` | `string addressValue` | Updates `StreetAddress` for the authenticated user |
| `UpdateSecondaryAddress` | `POST` | `string addressValue` | Updates `StreetAddress2` for the authenticated user |
| `SetPrimaryAddress` | `POST` | — | Swaps `StreetAddress` and `StreetAddress2` for the authenticated user |
| `DeleteSecondaryAddress` | `POST` | — | Clears `StreetAddress2` for the authenticated user |
| `Shipping` | `GET` | — | Renders `Setting/Shipping.cshtml` |
| `Notifications` | `GET` | — | Renders `Setting/Notifications.cshtml` |
| `Privacy` | `GET` | — | Renders `Setting/Privacy.cshtml` |

---

## Request & Execution Flows

```mermaid
flowchart LR
    A[POST Preference or Address Action] --> B[Resolve userId from _userManager.GetUserId User]
    B --> C[SettingService updates ApplicationUser]
    C --> D[Log Activity via IAdminActivityService]
    D --> E[Redirect Setting/Index or Setting/Shipping]
```

---

## Security & Design Decisions

- **IDOR Prevention:** Address mutation actions (`UpdatePrimaryAddress`, `UpdateSecondaryAddress`, `SetPrimaryAddress`, `DeleteSecondaryAddress`) do **not** accept a `userId` parameter from form/query inputs; they derive the target user exclusively from `_userManager.GetUserId(User)`.
- **Global Anti-Forgery Enforcement:** All `POST` preference and address mutations are automatically protected by the global `AutoValidateAntiforgeryTokenAttribute` filter configured in [`Program.cs`](../Program.md).

---

## Database Interactions & Error Handling

- **Database Tables:** Reads/updates `AspNetUsers` (`PreferredLanguage`, `Currency`, `PaymentMehtod`, `PreferredCarriers`, `StreetAddress`, `StreetAddress2`, `SelectedAddress`) and writes `AdminActivities`.
- **Error Handling:** Missing authenticated user returns `Challenge()`; service validation failures surface via `TempData["Error"]`.

---

## Related Automated Tests

- `LushThreads.Tests/Services/SettingServiceTests.cs` — Verifies preference updates and dual-address swap/deletion logic.
- `LushThreads.Tests/Integration/SecurityRegressionTests.cs` — Verifies anti-forgery and authenticated ownership enforcement.
