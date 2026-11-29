# ActivityController Module Documentation (MVC — Admin Area)

---

## Overview

### Module Responsibility
`ActivityController` (`LushThreads/Areas/Admin/Controllers/ActivityController.cs`) renders the administrative audit trail (`AdminActivities`), displaying chronological records of admin and user account actions.

### Business Objective
Provide administrators with a centralized audit log of catalog mutations, order transitions, user management actions, and account preference updates.

---

## Dependencies & Responsibilities

| Dependency | Responsibility |
|---|---|
| `IAdminActivityService` | Retrieves ordered `AdminActivity` records with associated user navigation properties |
| `UserManager<ApplicationUser>` | Verifies the current authenticated admin user context |

---

## Endpoints & Route Surface

**Area:** `[Area("Admin")]` · **Authorization:** `[Authorize(Roles = SD.Admin)]`

| Action | HTTP | Parameters | Purpose |
|---|---|---|---|
| `Index` | `GET` | — | Verifies current admin user and renders all `AdminActivity` entries |

---

## Request & Execution Flow

```mermaid
flowchart LR
    A[GET /Admin/Activity/Index] --> B[UserManager.GetUserAsync User]
    B -->|Null| C[404 NotFound]
    B -->|Valid| D[IAdminActivityService.GetAllActivitiesAsync]
    D --> E[Render Activity/Index.cshtml]
```

---

## Security & Design Decisions

- **Role-Based Access Control:** Enforced at the class level via `[Authorize(Roles = SD.Admin)]`.
- **Read-Only Surface:** `ActivityController` exposes no mutation endpoints; audit entries are written internally by services (`BrandService`, `CategoryService`, `ProductService`, `OrderService`, `SettingService`, `UserService`) via `IAdminActivityService`.

---

## Database Interactions & Related Tests

- **Database Tables:** Reads `AdminActivities` joined with `AspNetUsers`.
- **Related Tests:** `LushThreads.Tests/Services/AdminActivityServiceTests.cs` and `LushThreads.Tests/Integration/SecurityRegressionTests.cs` (verifying non-admin access rejection).
