# UserController Module Documentation (MVC — Admin Area)

---

## Overview

### Module Responsibility
`UserController` (`LushThreads/Areas/Admin/Controllers/UserController.cs`) manages customer and admin user accounts: listing users with their roles, editing user name/role assignments, locking/unlocking accounts, and deleting users.

### Business Objective
Provide user administration capabilities while enforcing strict safeguards on the seeded Demo Admin account (`DemoAccountPolicy`).

---

## Dependencies & Responsibilities

| Dependency | Responsibility |
|---|---|
| `IUserService` | Retrieves users with roles (`RoleRepository.GetUserRolesMapAsync`), updates user profiles/roles, locks/unlocks accounts, deletes users, and logs `AdminActivity` |
| `UserManager<ApplicationUser>` | Resolves the acting admin user ID for audit attribution |

---

## Endpoints & Route Surface

**Area:** `[Area("Admin")]` · **Authorization:** `[Authorize(Roles = SD.Admin)]` · **CSRF Protection:** Global `AutoValidateAntiforgeryTokenAttribute` on all `POST` actions.

| Action | HTTP | Parameters | Purpose |
|---|---|---|---|
| `Index` | `GET` | — | Lists all users and their assigned roles |
| `Edit` | `GET` | `string userId` | Renders `EditUserViewModel` (`Name`, `Email`, `RoleId`, `RoleList`) |
| `Edit` | `POST` | `EditUserViewModel viewModel` | Updates user name and role assignment |
| `Delete` | `POST` | `string userId` | Deletes a user account (subject to `DemoAccountPolicy`) |
| `LockUnlock` | `POST` | `string userId` | Toggles `LockoutEnd` on a user account (subject to `DemoAccountPolicy`) |

---

## Business Rules, Security & Design Decisions

- **Demo Admin Protection (`DemoAccountPolicy`):** The seeded demo admin account (`admin@lushthreads.com` / `SD.DemoAdminEmail`) is protected against deletion, locking, or role/privilege tampering.
- **N+1 Query Elimination:** `UserService.GetAllUsersAsync` uses `IRoleRepository.GetUserRolesMapAsync` to fetch user-role mappings in bulk rather than querying `UserManager.GetRolesAsync` per user in a loop.
- **POST-Only Mutations:** `Delete` and `LockUnlock` require `[HttpPost]` with global anti-forgery validation.

---

## Database Interactions & Related Tests

- **Database Tables:** `AspNetUsers`, `AspNetRoles`, `AspNetUserRoles`, `AdminActivities`.
- **Related Tests:** `LushThreads.Tests/Services/UserServiceTests.cs` and `LushThreads.Tests/Integration/SecurityRegressionTests.cs`.
