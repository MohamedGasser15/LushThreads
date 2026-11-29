# ProductController Module Documentation (MVC — Admin Area)

---

## Overview

### Module Responsibility
`ProductController` (`LushThreads/Areas/Admin/Controllers/ProductController.cs`) manages catalog `Product` creation, editing, multi-size `Stock` management, product image upload/cropping, featured status toggling, and deletion.

### Business Objective
Enable administrators to maintain products, size-level inventory, and product imagery safely with server-side image validation and fallback protection.

---

## Dependencies & Responsibilities

| Dependency | Responsibility |
|---|---|
| `IProductService` | Executes product CRUD, stock updates, image persistence via `IProductImageStorage`, `MakeFeatured`, and `AdminActivity` logging |
| `UserManager<ApplicationUser>` | Resolves current admin user ID for audit attribution |

---

## Endpoints & Route Surface

**Area:** `[Area("Admin")]` · **Authorization:** `[Authorize(Roles = SD.Admin)]` · **CSRF Protection:** Global `AutoValidateAntiforgeryTokenAttribute` on all `POST` actions.

| Action | HTTP | Parameters | Purpose |
|---|---|---|---|
| `Index` | `GET` | — | Lists all catalog products with brand, category, and stock summary |
| `Upsert` | `GET` | `int id` (`0` = create) | Renders `ProductViewModel` with brand/category select lists and stock inputs |
| `Upsert` | `POST` | `ProductViewModel viewModel, IFormFile? file, string? croppedImageData` | Validates and saves product, size stocks, and uploaded/cropped image |
| `Delete` | `POST` | `int id` | Deletes product and cleans up stored local image |
| `MakeFeatured` | `POST` | `int id` | Toggles `IsFeatured` flag on product |

---

## Business Rules, Security & Design Decisions

- **Image Validation & Normalization (`LocalProductImageStorage`):** Uploaded files (`IFormFile`) and base64 cropped images (`croppedImageData`) are validated for allowed extensions/signatures and size limits, stored under `wwwroot/img/products/` with normalized `/img/products/...` paths, and cleaned up when replaced or deleted.
- **POST-Only Mutations:** Both `Delete` and `MakeFeatured` require `[HttpPost]` and anti-forgery token verification.
- **Stock Persistence:** Size quantities (`Stocks`) are saved atomically alongside the product in `ProductService`.
- **Deployment Note:** Uploaded product images live on the web root filesystem (`wwwroot/img/products/`), so hosting deployments must preserve that directory (see [Deployment Guide](../../../Deployment.md)).

---

## Database Interactions & Related Tests

- **Database Tables:** `Products`, `Stocks`, `Brands`, `Categories`, `AdminActivities`.
- **Related Tests:** `LushThreads.Tests/Services/ProductServiceTests.cs` and `LushThreads.Tests/Integration/ProductImageRegressionTests.cs`.
