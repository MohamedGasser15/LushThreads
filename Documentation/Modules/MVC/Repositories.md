# Repositories & Persistence (`LushThreads.Infrastructure`)

---

## Overview

`LushThreads.Infrastructure` implements `ApplicationDbContext` (EF Core `10.0.15` for SQL Server), the generic `Repository<T>`, `14` specialized repositories, `AppTransactionManager`, external provider adapters (`StripePaymentGateway`, `StripeWebhookVerifier`, `LocalProductImageStorage`, `EmailSender`), and database initialization (`DbInitializer`, `CatalogSeeder`).

---

## `ApplicationDbContext` Integrity & Indexing

- **Monetary Precision:** `decimal(18,2)` configured for `Product.Product_Price`, `OrderHeader` (`Subtotal`, `ShippingFee`, `Tax`, `OrderTotal`), and `OrderDetail.price`.
- **Relational Safeguards:** `DeleteBehavior.Restrict` on `OrderHeader.ApplicationUserId` and `OrderDetail.ProductId` prevents accidental deletion of users or products with historical orders.
- **Database Constraints & Indexes:**
  - `CK_Stocks_Quantity_NonNegative` (`[Quantity] >= 0`) and `IX_Stocks_ProductId_Size` (unique).
  - `CK_CartItems_Quantity_Positive` (`[Quantity] > 0`) and `IX_CartItems_UserId_ProductId_Size` (unique).
  - `IX_OrderHeaders_SessionId` (unique, filtered `WHERE [SessionId] IS NOT NULL`) and `IX_OrderHeaders_PaymentIntentId` (filtered).
  - `IX_OrderHeaders_OrderStatus`, `IX_OrderHeaders_UserId_OrderDate`, `IX_Products_IsFeatured_DateAdded`.
  - `IX_OtpVerifications_ExpiresAt`, `IX_OtpVerifications_UserId_Purpose_ConsumedAt_InvalidatedAt`.

---

## Repository Inventory (`LushThreads.Infrastructure/Persistence/Repository/`)

| Repository | Interface | Key Custom Operations |
|---|---|---|
| `Repository<T>` | `IRepository<T>` | `GetAllAsync` (filter, include, tracking, orderBy, skip/take), `GetAsync`, `CreateAsync`, `UpdateAsync`, `DeleteAsync`, `DeleteRangeAsync` |
| `OrderRepository` | `IOrderRepository` | `TryTransitionOrderStatusAsync` & `TryTransitionPaymentStatusAsync` (atomic SQL `ExecuteUpdateAsync` with change-tracker detachment), analytics aggregations (`GetSalesByDayOfWeekAsync` projecting `OrderDate` & `OrderTotal` from SQL before `DayOfWeek` grouping) |
| `StockRepository` | `IStockRepository` | `TryDeductStockAsync` (`Quantity >= count` atomic SQL update) and `RestoreStockAsync` |
| `OtpVerificationRepository` | `IOtpVerificationRepository` | Active OTP queries, prior-OTP invalidation, and attempt tracking |
| `RoleRepository` | `IRoleRepository` | `GetUserRolesMapAsync` (single-query `UserRoles ⋈ Roles` batch lookup) |
| `UserDeviceRepository` | `IUserDeviceRepository` | Active/inactive device queries and cleanup |
| `ProductRepository`, `BrandRepository`, `CategoryRepository`, `CartItemRepository`, `OrderDetailRepository`, `PaymentMethodRepository`, `AdminActivityRepository`, `SecurityActivityRepository`, `UserRepository` | Corresponding `I*Repository` | Entity-specific queries and CRUD |

---

## Transaction & Adapter Implementations

- **`AppTransactionManager`:** Implements `IAppTransactionManager` using `Database.BeginTransactionAsync` on relational SQL Server (and direct execution on InMemory test contexts).
- **`StripePaymentGateway` & `StripeWebhookVerifier`:** Wrap `Stripe.net 48.0.0` (`SessionService`, `PaymentIntentService`, `PaymentMethodService`, `RefundService`, `EventUtility.ConstructEvent`).
- **`LocalProductImageStorage`:** Validates and stores product images under `wwwroot/img/products/` using `SkiaSharp 4.158.0`.
- **`EmailSender`:** Sends transactional HTML emails via `MailKit 4.16.0`.
