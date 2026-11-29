# BrandController Module Documentation (MVC — Admin Area)

---

## Overview

### Module Responsibility
`BrandController` (`LushThreads/Areas/Admin/Controllers/BrandController.cs`) manages CRUD operations for product `Brand` entities in the Admin catalog.

### Business Objective
Allow administrators to create, rename, and safely delete product brands while recording audit logs and enforcing CSRF and role protections.

---

## Dependencies & Responsibilities

| Dependency | Responsibility |
|---|---|
| `IBrandService` | Executes brand queries, create/update persistence, deletion checks, and `AdminActivity` logging |
| `UserManager<ApplicationUser>` | Resolves the current admin user ID for audit attribution |

---

## Endpoints & Route Surface

**Area:** `[Area("Admin")]` · **Authorization:** `[Authorize(Roles = SD.Admin)]` · **CSRF Protection:** Global `AutoValidateAntiforgeryTokenAttribute` on all `POST` actions.

| Action | HTTP | Parameters | Purpose |
|---|---|---|---|
| `Index` | `GET` | — | Lists all brands |
| `Upsert` | `GET` | `int id` (`0` = create) | Renders create/edit form |
| `Upsert` | `POST` | `[Bind("Brand_Id,Brand_Name")] Brand obj` | Creates or updates brand and logs admin activity |
| `Delete` | `POST` | `int id` | Deletes brand (via POST form/AJAX with anti-forgery token) |

---

## Security & Design Decisions

- **Over-Posting Protection:** `Upsert` POST explicitly uses `[Bind("Brand_Id,Brand_Name")]` to restrict bound model properties.
- **POST-Only Deletion:** `Delete` requires `[HttpPost]` (never `GET`) and is protected by global `AutoValidateAntiforgeryTokenAttribute`.
- **Referential Integrity:** Foreign keys between `Products` and `Brands` use `DeleteBehavior.Restrict` in `ApplicationDbContext`, preventing accidental deletion of brands with active products.

---

## Database Interactions & Related Tests

- **Database Tables:** `Brands`, `AdminActivities`.
- **Related Tests:** `LushThreads.Tests/Services/BrandServiceTests.cs` and `LushThreads.Tests/Integration/SecurityRegressionTests.cs`.
