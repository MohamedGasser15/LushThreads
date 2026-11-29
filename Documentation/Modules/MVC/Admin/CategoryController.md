# CategoryController Module Documentation (MVC — Admin Area)

---

## Overview

### Module Responsibility
`CategoryController` (`LushThreads/Areas/Admin/Controllers/CategoryController.cs`) manages hierarchical product `Category` entities (parent categories and child categories via `ParentCategoryId`).

### Business Objective
Enable administrators to organize the storefront's two-level category taxonomy while preventing invalid hierarchy references, over-posting, and unsafe deletions.

---

## Dependencies & Responsibilities

| Dependency | Responsibility |
|---|---|
| `ICategoryService` | Executes category CRUD, parent-category lookup lists, hierarchy validation, and `AdminActivity` logging |
| `UserManager<ApplicationUser>` | Resolves the current admin user ID for audit attribution |

---

## Endpoints & Route Surface

**Area:** `[Area("Admin")]` · **Authorization:** `[Authorize(Roles = SD.Admin)]` · **CSRF Protection:** Global `AutoValidateAntiforgeryTokenAttribute` on all `POST` actions.

| Action | HTTP | Parameters | Purpose |
|---|---|---|---|
| `Index` | `GET` | — | Lists all categories with parent relationships |
| `Upsert` | `GET` | `int id` (`0` = create) | Renders create/edit form with parent category dropdown |
| `Upsert` | `POST` | `[Bind("Category_Id,Category_Name,ParentCategoryId")] Category obj` | Creates or updates category and logs admin activity |
| `Delete` | `POST` | `int id` | Deletes category via POST with anti-forgery validation |

---

## Security & Design Decisions

- **Over-Posting Protection:** `Upsert` POST uses `[Bind("Category_Id,Category_Name,ParentCategoryId")]`.
- **POST-Only Deletion:** `Delete` is `[HttpPost]`-only and validated by global anti-forgery middleware.
- **Referential Integrity:** Self-referencing `ParentCategoryId` and `Products.CategoryId` use `DeleteBehavior.Restrict` in `ApplicationDbContext` to protect catalog integrity.

---

## Database Interactions & Related Tests

- **Database Tables:** `Categories`, `AdminActivities`.
- **Related Tests:** `LushThreads.Tests/Services/CategoryServiceTests.cs` and `LushThreads.Tests/Integration/SecurityRegressionTests.cs`.
