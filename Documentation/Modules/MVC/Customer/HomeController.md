# HomeController Module Documentation (MVC — Customer Area)

---

## Overview

### Module Responsibility
`HomeController` (`LushThreads/Areas/Customer/Controllers/HomeController.cs`) serves the public storefront experience: landing page showcases, paginated shop catalog, product details, Quick View JSON endpoints, category/brand filtering, keyword search, static About/Contact pages, and global HTTP status/exception error handling (`/Home/Error/{statusCode?}`).

### Business Objective
Deliver fast, unauthenticated product discovery and modal-driven Quick View/Add-to-Cart interactions while displaying the live cart badge count for signed-in users.

---

## Dependencies & Responsibilities

| Dependency | Responsibility |
|---|---|
| `ILogger<HomeController>` | Logs storefront errors and diagnostics |
| `IHomeService` | Queries featured/new-arrival products, recursive subcategory trees, paginated shop results, product details, and live stock sizes |
| `ICartService` | Resolves the current authenticated user's cart item count for navbar badge rendering |

---

## Endpoints & Route Surface

**Area:** `[Area("Customer")]` · **Authorization:** Public (`[AllowAnonymous]` behavior by default; no `[Authorize]` attribute).

| Action | HTTP | Parameters | Purpose |
|---|---|---|---|
| `Home` | `GET` | `int? categoryId = null` | Renders Home showcase with featured & new-arrival products and static category/brand highlights |
| `Shop` | `GET` | `int? categoryId = null`, `int page = 1`, `int pageSize = 18` | Renders paginated product catalog (supports recursive parent/child category filtering) |
| `Details` | `GET` | `int id` | Renders Product Details view with gallery, sizes, and related items |
| `GetProductDetails` | `GET` | `int productId` | Returns JSON metadata for the Quick View modal |
| `GetProductSizes` | `GET` | `int productId` | Returns JSON list of available sizes (`Quantity > 0`) for the Quick View / Size Selection modals |
| `ShopByCategory` | `GET` | `string category` | Renders catalog filtered by top-level category slug |
| `ShopByChildCategory` | `GET` | `string category` | Renders catalog filtered by child category slug |
| `ShopByBrand` | `GET` | `string brand` | Renders catalog filtered by brand slug |
| `Search` | `GET` | `string searchTerm` | Renders keyword search results |
| `About` | `GET` | — | Renders static About page |
| `Contact` | `GET` | — | Renders static Contact page |
| `Error` | `GET` | `int? statusCode = null` | Global error/status-code view (`400`, `403`, `404`, `500`) with `[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]` |

---

## Request & Execution Flows

### Quick View & Image Fallback Flow

```mermaid
flowchart TD
    A[User clicks Quick View on Product Card] --> B[storefront-modals.js fetches GetProductDetails & GetProductSizes]
    B --> C[normalizeSafeImageUrl validates /img/... or https://... URL]
    C -->|Missing or Invalid| D[Fallback to /img/placeholder.svg]
    C -->|Valid| E[Render modal image, size pills & AddToCart form]
```

---

## Business Rules, Security & Design Decisions

- **Pagination Grid Alignment:** `Shop` defaults to `pageSize = 18` so 6-column desktop (`3x6`), 3-column tablet (`6x3`), and 2-column mobile (`9x2`) grids align cleanly without orphan slots.
- **Image Fallback & Safe URL Normalization:** Product views and `wwwroot/js/storefront-modals.js` (`normalizeSafeImageUrl`) validate image paths and fall back to `/img/placeholder.svg` when a product has no image or a missing file, preventing broken-image icons or `javascript:` URL injection.
- **Shared Modal Partial:** `_ProductModalsPartial.cshtml` and `wwwroot/js/storefront-modals.js` eliminate duplicate inline Quick View and Size Selection scripts across `Home.cshtml`, `shop.cshtml`, `Search.cshtml`, `ShopByBrand.cshtml`, and `ShopByCategory.cshtml`.
- **Clean Architecture Boundary:** `HomeController` delegates all catalog and cart queries to `IHomeService` and `ICartService` rather than injecting `IRepository<T>` directly.

---

## Database Interactions & Error Handling

- **Database Tables:** Read-only queries against `Products`, `Categories`, `Brands`, `Stocks`, and `CartItems` via Application services.
- **Error Handling:** Production unhandled exceptions (`UseExceptionHandler("/Home/Error")`), HTTP status re-execution (`UseStatusCodePagesWithReExecute("/Home/Error/{0}")`), and unmatched catch-all routes route to `HomeController.Error`, which renders `Error.cshtml` with `Activity.Current?.Id ?? HttpContext.TraceIdentifier` and no-cache headers.

---

## Related Automated Tests

- `LushThreads.Tests/Services/HomeServiceTests.cs` — Verifies recursive category filtering, pagination, search, and product detail queries.
- `LushThreads.Tests/Integration/ProductImageRegressionTests.cs` — Verifies placeholder fallback and image path handling on storefront views.
