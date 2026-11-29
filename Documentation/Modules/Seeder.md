# Seeder Reference (LushThreads.Seeder)

---

## Overview

`LushThreads.Seeder` is a standalone CLI database seeder (`net10.0`) that populates the SQL Server database via `ApplicationDbContext` with both real catalog data (`catalog.json`) and proportionally scaled demo users, orders, devices, payment methods, cart items, and activity logs without slowing down `LushThreads.Web` startup.

---

## Run Commands

```bash
# Default targets (2000 users, 300 products, 1500 orders, 1600 devices, 700 payment methods, 800 cart items)
dotnet run --project LushThreads.Seeder -c Release

# Custom user scale (proportional targets auto-computed)
dotnet run --project LushThreads.Seeder -- --users 5000

# Explicit overrides
dotnet run --project LushThreads.Seeder -- --users 2000 --products 300 --orders 1500
```

---

## Architecture & Execution Pipeline

```text
LushThreads.Seeder/
├── LushThreads.Seeder.csproj         # References Infrastructure, Application, Domain
├── Program.cs                        # CLI arg parsing, config loading, DI wiring
├── Services/
│   └── SeedEngine.cs                 # SeedOptions & multi-stage execution orchestrator
└── Data/
    ├── RoleAndAdminSeedData.cs       # Roles, Admin user, base catalog (catalog.json)
    ├── ProductBulkSeedData.cs        # Extra fashion products + Stock variants
    ├── UserBulkSeedData.cs           # Batched ApplicationUsers + UserRoles
    ├── OrderSeedData.cs              # OrderHeaders + OrderDetails across 365 days
    ├── EngagementSeedData.cs         # UserDevices, PaymentMethods, CartItems
    └── ActivitySeedData.cs           # AdminActivities + SecurityActivities
```

---

## Proportional Scaling (`SeedOptions.FromUserCount`)

| Table / Entity | Formula | Default (`--users 2000`) |
|---|---|---|
| `AspNetUsers` | `users` | **2,000** |
| `Products` | `products ?? Max(160, users * 0.15)` | **300** |
| `OrderHeaders` | `orders ?? Max(300, users * 0.75)` | **1,500** |
| `UserDevices` | `Max(200, users * 0.80)` | **1,600** |
| `PaymentMethods` | `Max(100, users * 0.35)` | **700** |
| `CartItems` | `Max(100, users * 0.40)` | **800** |
| `AdminActivities` | Fixed `50` if empty | **50** |
| `SecurityActivities` | Fixed `150` if empty | **150** |

---

## Technical Notes

1. **Pre-hashed Shared Password (`UserBulkSeedData.cs`):** Computes a single PBKDF2 hash once via `PasswordHasher<ApplicationUser>` for bulk demo users.
2. **Foreign-Key & Category Remapping (`CatalogSeeder.cs`):** Maps exported catalog IDs to newly inserted SQL Server identity keys and inserts parent categories before child categories.
3. **Configuration:** `LushThreads.Seeder/Program.cs` reads `appsettings.json`, `appsettings.Development.json`, and Environment Variables (no `AddUserSecrets`). Supply `ConnectionStrings__DefaultConnectionString` as an environment variable when running locally.
4. **Placeholder Fallback:** Seeded `catalog.json` image filenames that do not have corresponding binaries in `wwwroot/img/products/` fall back cleanly to `/img/placeholder.svg` in the storefront UI.
