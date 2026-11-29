# AnalyticsController Module Documentation (MVC — Admin Area)

---

## Overview

### Module Responsibility
`AnalyticsController` (`LushThreads/Areas/Admin/Controllers/AnalyticsController.cs`) serves the administrative analytics hub: overview dashboard (`Index`), user growth analytics (`UserDashboard`, `GetUserGrowthData`), order & sales analytics (`OrderDashboard`, `GetOrderAnalyticsData`), product inventory/performance analytics (`ProductDashboard`), and placeholder views for Marketing, Financial, and Reports dashboards.

### Business Objective
Give administrators actionable visibility into customer acquisition, order revenue trends, fulfillment pipelines, and stock health directly after admin login.

---

## Dependencies & Responsibilities

| Dependency | Responsibility |
|---|---|
| `IUserAnalyticsService` | Computes user registration, verification, and growth time-series metrics |
| `IOrderAnalyticsService` | Computes order volume, revenue, status breakdown, top products, and day-of-week sales distribution |
| `IProductAnalyticsService` | Computes catalog totals, low-stock alerts, out-of-stock counts, and category/brand breakdowns |

---

## Endpoints & Route Surface

**Area:** `[Area("Admin")]` · **Authorization:** `[Authorize(Roles = SD.Admin)]`

| Action | HTTP | Route / Parameters | Purpose |
|---|---|---|---|
| `Index` | `GET` | `/Admin/Analytics/Index` | Renders main analytics hub (post-login destination for `SD.Admin`) |
| `UserDashboard` | `GET` | `int? days` (defaults to `30`) | Renders user analytics dashboard |
| `GetUserGrowthData` | `GET` | `int days` | Returns JSON user growth time-series |
| `OrderDashboard` | `GET` | `[HttpGet("orders")]`, `[FromQuery] int days = 30` | Renders order analytics dashboard |
| `GetOrderAnalyticsData` | `GET` | `[HttpGet("orders/data")]`, `[FromQuery] OrderAnalyticsFilter filter` | Returns JSON order analytics payload for dynamic date/status filtering |
| `ProductDashboard` | `GET` | `int days = 30` | Renders product & stock analytics dashboard |
| `MarketingDashboard` | `GET` | — | Renders marketing dashboard view |
| `FinancialDashboard` | `GET` | — | Renders financial dashboard view |
| `ReportsDashboard` | `GET` | — | Renders reports dashboard view |

---

## Request & Execution Flow

```mermaid
flowchart TD
    A[GET /orders or /orders/data] --> B[Build OrderAnalyticsFilter StartDate, EndDate, Days]
    B --> C[IOrderAnalyticsService.GetOrderAnalyticsAsync]
    C --> D[OrderRepository.GetSalesByDayOfWeekAsync<br/>SQL projection of OrderDate & OrderTotal]
    D --> E[In-memory DayOfWeek grouping]
    E --> F[Return OrderDashboard View or JSON]
```

---

## Business Rules, Performance & Design Decisions

- **EF Core SQL Translation Fix (`GetSalesByDayOfWeekAsync`):** `OrderRepository.GetSalesByDayOfWeekAsync` projects only `(OrderDate, OrderTotal)` from SQL Server and performs `.DayOfWeek` grouping in memory, avoiding EF Core SQL translation exceptions on `DateTime.DayOfWeek`.
- **Attribute Routing on Order Analytics:** `OrderDashboard` and `GetOrderAnalyticsData` use `[HttpGet("orders")]` and `[HttpGet("orders/data")]` explicitly alongside conventional Admin area routing for the other dashboards.
- **Limitation:** `MarketingDashboard`, `FinancialDashboard`, and `ReportsDashboard` currently return static/placeholder views without dedicated backend analytics services.

---

## Database Interactions & Related Tests

- **Database Tables:** Read-only aggregations across `AspNetUsers`, `OrderHeaders`, `OrderDetails`, `Products`, `Stocks`, `Categories`, and `Brands`.
- **Related Tests:** `LushThreads.Tests/Services/OrderAnalyticsServiceTests.cs`, `LushThreads.Tests/Services/ProductAnalyticsServiceTests.cs`, `LushThreads.Tests/Services/UserAnalyticsServiceTests.cs`.
