# Domain Entities & Constants (`LushThreads.Domain`)

---

## Overview

`LushThreads.Domain` is the innermost Clean Architecture layer (`net10.0`), containing **13 persisted domain entities**, `ErrorViewModel`, `SD`, and `DemoAccountPolicy`. It has zero ASP.NET Core MVC, EF Core, Stripe, or SkiaSharp dependencies (only `Microsoft.Extensions.Identity.Stores` for `IdentityUser`).

---

## Persisted Entities (`LushThreads.Domain/Entites/`)

| Entity | Table | Key Constraints & Notes |
|---|---|---|
| `ApplicationUser` | `AspNetUsers` | Extends `IdentityUser`; includes `Name`, `StripeCustomerId`, `StreetAddress`, `StreetAddress2`, `Country`, `PostalCode`, `PreferredLanguage`, `Currency`, `PaymentMehtod` (legacy spelling preserved), `PreferredCarriers`, `SelectedAddress`, `CreatedDate` |
| `Product` | `Products` | `Product_Id`, `Product_Name`, `Product_Description`, `Product_Price` (`decimal(18,2)`), `imgUrl`, `Product_Color`, `Product_Rating`, `IsFeatured`, `DateAdded`, `NewArrivalDurationDays`, `Category_Id`, `brand_Id`; computed `IsNewArrival` |
| `Stock` | `Stocks` | `Stock_Id`, `Product_Id`, `Size` (`nvarchar(32)`), `Quantity` (`CHECK >= 0`), `RowVersion` (optimistic concurrency), unique index `(Product_Id, Size)` |
| `Brand` | `Brands` | `Brand_Id`, `Brand_Name` |
| `Category` | `Categories` | `Category_Id`, `Category_Name`, self-referencing `ParentCategoryId` |
| `CartItem` | `CartItems` | `Id`, `UserId`, `ProductId`, `Size` (`nvarchar(32)`), `Quantity` (`CHECK > 0`), unique index `(UserId, ProductId, Size)`; computed `Total` |
| `OrderHeader` | `OrderHeaders` | `Id`, `ApplicationUserId` (`DeleteBehavior.Restrict`), `Subtotal`/`ShippingFee`/`Tax`/`OrderTotal` (`decimal(18,2)`), `OrderStatus`, `PaymentStatus`, `SessionId` (unique filtered index), `PaymentIntentId` (filtered index), shipping & tracking fields |
| `OrderDetail` | `OrderDetails` | `Id`, `OrderHeaderId`, `ProductId` (`DeleteBehavior.Restrict`), `Count`, `price` (`decimal(18,2)`), `Size` (`nvarchar(32)`) |
| `PaymentMethod` | `PaymentMethods` | Masked card metadata (`StripePaymentMethodId`, `StripeCustomerId`, `CardBrand`, `Last4`, `ExpMonth`, `ExpYear`, billing details) |
| `OtpVerification` | `OtpVerifications` | `Id`, `UserId`, `Purpose` (`OtpPurpose`), `CodeHash` (HMAC-SHA256), `ExpiresAt`, `CreatedAt`, `ConsumedAt`, `InvalidatedAt`, `FailedAttempts` |
| `UserDevice` | `UserDevices` | `Id`, `UserId`, `DeviceToken`, `DeviceName`, `Browser`, `OS`, `DeviceType`, `IpAddress`, `Location`, `FirstLoginDate`, `LastLoginDate` |
| `AdminActivity` | `AdminActivities` | `Id`, `UserId`, `ActivityType`, `Description`, `IpAddress`, `ActivityDate` |
| `SecurityActivity` | `SecurityActivities` | `Id`, `UserId`, `ActivityType`, `Description`, `IpAddress`, `ActivityDate` |

---

## Constants & Policies (`LushThreads.Domain/Constants/`)

- **`SD`:** Defines roles (`Admin`, `User`), order statuses (`Pending`, `Approved`, `InProcess`, `Shipped`, `Delivered`, `Cancelled`, `Refunded`), and payment statuses (`Pending`, `Approved`, `DelayedPayment`, `Rejected`, `RefundPending`, `RefundFailed`, `Refunded`, `PaymentReviewRequired`).
- **`DemoAccountPolicy`:** Identifies the protected demo admin (`admin@example.com`) and defines `DemoAdminProtectedMessage` enforced across `AccountService`, `ProfileService`, and `UserService`.
