using LushThreads.Application.Interfaces;
using LushThreads.Application.ServiceInterfaces;
using LushThreads.Application.Services;
using LushThreads.Application.ViewModels.OrderAnalytics;
using LushThreads.Domain.Constants;
using LushThreads.Domain.Entites;
using LushThreads.Infrastructure.Data;
using LushThreads.Infrastructure.Persistence;
using LushThreads.Infrastructure.Persistence.Repository;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System.Data.Common;
using System.Diagnostics;
using Xunit.Abstractions;

namespace LushThreads.Tests
{
    /// <summary>
    /// Measures SQL query counts and execution times against an isolated SQL Server LocalDB
    /// with a representative dataset (50 products, 150 stocks, 200 orders, 400 order details).
    /// </summary>
    public class Phase3PerformanceBenchmarkTests : IAsyncLifetime
    {
        private readonly ITestOutputHelper _output;
        private readonly string _databaseName = $"LushThreads_Perf_{Guid.NewGuid():N}";
        private readonly SqlQueryCounterInterceptor _counter = new();

        private string ConnectionString =>
            $"Server=(localdb)\\MSSQLLocalDB;Database={_databaseName};Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True";

        public Phase3PerformanceBenchmarkTests(ITestOutputHelper output)
        {
            _output = output;
        }

        public async Task InitializeAsync()
        {
            await using var db = CreateDbContext();
            await db.Database.MigrateAsync();

            db.Users.Add(new ApplicationUser
            {
                Id = "perf-user-1",
                UserName = "perf1@test.local",
                NormalizedUserName = "PERF1@TEST.LOCAL",
                Email = "perf1@test.local",
                NormalizedEmail = "PERF1@TEST.LOCAL",
                Name = "Perf User",
                SecurityStamp = Guid.NewGuid().ToString()
            });
            await db.SaveChangesAsync();

            // Seed 50 products & 150 stock rows
            var products = Enumerable.Range(1, 50).Select(i => new Product
            {
                Product_Name = $"Perf Product {i}",
                Product_Description = "Benchmark product",
                Product_Price = 25m + i,
                Product_Color = i % 2 == 0 ? "Black" : "White",
                imgUrl = $"/img/perf{i}.png",
                IsFeatured = i % 3 == 0,
                DateAdded = DateTime.UtcNow.AddDays(-(i % 20)),
                Category_Id = (i % 3) + 1,
                brand_Id = (i % 3) + 1
            }).ToList();
            db.Products.AddRange(products);
            await db.SaveChangesAsync();

            var stocks = new List<Stock>();
            foreach (var p in products)
            {
                stocks.Add(new Stock { Product_Id = p.Product_Id, Size = "S", Quantity = 20 });
                stocks.Add(new Stock { Product_Id = p.Product_Id, Size = "M", Quantity = 20 });
                stocks.Add(new Stock { Product_Id = p.Product_Id, Size = "L", Quantity = 20 });
            }
            db.Stocks.AddRange(stocks);
            await db.SaveChangesAsync();

            // Seed 200 orders across 30 days & 400 order details
            var baseDate = DateTime.UtcNow.Date.AddDays(-29);
            var orders = Enumerable.Range(0, 200).Select(i => new OrderHeader
            {
                ApplicationUserId = "perf-user-1",
                OrderDate = baseDate.AddDays(i % 30).AddHours(i % 24),
                ShippingDate = baseDate.AddDays((i % 30) + 3),
                Subtotal = 100,
                ShippingFee = 10,
                Tax = 8,
                OrderTotal = 118,
                OrderStatus = i % 5 == 0 ? SD.StatusCancelled : SD.StatusApproved,
                PaymentStatus = SD.PaymentStatusApproved,
                Name = "Perf User",
                PhoneNumber = "555-0100",
                StreetAddress = "123 St",
                Country = "US",
                PostalCode = "10001"
            }).ToList();
            db.OrderHeaders.AddRange(orders);
            await db.SaveChangesAsync();

            var details = new List<OrderDetail>();
            for (int i = 0; i < orders.Count; i++)
            {
                var p1 = products[i % products.Count];
                var p2 = products[(i + 1) % products.Count];
                details.Add(new OrderDetail { OrderHeaderId = orders[i].Id, ProductId = p1.Product_Id, Size = "M", Count = 1, price = 50 });
                details.Add(new OrderDetail { OrderHeaderId = orders[i].Id, ProductId = p2.Product_Id, Size = "L", Count = 1, price = 50 });
            }
            db.OrderDetails.AddRange(details);
            await db.SaveChangesAsync();
        }

        public async Task DisposeAsync()
        {
            await using var db = CreateDbContext();
            await db.Database.EnsureDeletedAsync();
        }

        private ApplicationDbContext CreateDbContext()
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlServer(ConnectionString)
                .AddInterceptors(_counter)
                .Options;
            return new ApplicationDbContext(options);
        }

        [Fact]
        public async Task MeasureRepresentativeWorkflows_SqlQueryCountsAndTimings()
        {
            var endDate = DateTime.UtcNow.Date.AddDays(1);
            var startDate = endDate.AddDays(-30);

            // Warmup
            await using (var warmDb = CreateDbContext())
            {
                var orderRepo = new OrderRepository(warmDb, NullLogger<Repository<OrderHeader>>.Instance);
                await orderRepo.GetRevenueTrendAsync(startDate, endDate, new OrderAnalyticsFilter(), "day");
            }

            // 1. Revenue trend (30-day daily) - 3 repeated runs
            var trendTimes = new List<double>();
            int trendQueries = 0;
            for (int i = 0; i < 3; i++)
            {
                await using var db = CreateDbContext();
                var orderRepo = new OrderRepository(db, NullLogger<Repository<OrderHeader>>.Instance);
                _counter.Reset();
                var sw = Stopwatch.StartNew();
                var trend = await orderRepo.GetRevenueTrendAsync(startDate, endDate, new OrderAnalyticsFilter(), "day");
                sw.Stop();
                trendTimes.Add(sw.Elapsed.TotalMilliseconds);
                trendQueries = _counter.Count;
                Assert.NotEmpty(trend);
            }

            // 2. Customer paginated orders - 3 repeated runs
            var ordersTimes = new List<double>();
            int ordersQueries = 0;
            for (int i = 0; i < 3; i++)
            {
                await using var db = CreateDbContext();
                var profileSvc = new ProfileService(
                    TestHelpers.CreateUserManagerMock().Object,
                    new OrderRepository(db, NullLogger<Repository<OrderHeader>>.Instance),
                    new OrderDetailRepository(db, NullLogger<Repository<OrderDetail>>.Instance),
                    new StockRepository(db, NullLogger<Repository<Stock>>.Instance),
                    new Mock<IStripePaymentGateway>().Object,
                    new AppTransactionManager(db),
                    new Mock<IUserDeviceRepository>().Object,
                    new Mock<ISecurityActivityRepository>().Object,
                    new Mock<IAdminActivityService>().Object,
                    new Mock<IEmailSender>().Object,
                    new Mock<IEmailTemplateService>().Object,
                    new Mock<IOtpService>().Object,
                    NullLogger<ProfileService>.Instance);

                _counter.Reset();
                var sw = Stopwatch.StartNew();
                var (items, total) = await profileSvc.GetUserOrdersAsync("perf-user-1", 1, 10);
                sw.Stop();
                ordersTimes.Add(sw.Elapsed.TotalMilliseconds);
                ordersQueries = _counter.Count;
                Assert.Equal(200, total);
                Assert.Equal(10, items.Count());
            }

            // 3. Home page data - 3 repeated runs
            var homeTimes = new List<double>();
            int homeQueries = 0;
            for (int i = 0; i < 3; i++)
            {
                await using var db = CreateDbContext();
                var homeSvc = new HomeService(
                    new ProductRepository(db, NullLogger<Repository<Product>>.Instance),
                    new CategoryRepository(db, NullLogger<Repository<Category>>.Instance),
                    new BrandRepository(db, NullLogger<Repository<Brand>>.Instance),
                    NullLogger<HomeService>.Instance);

                _counter.Reset();
                var sw = Stopwatch.StartNew();
                var vm = await homeSvc.GetHomeViewModelAsync(null);
                sw.Stop();
                homeTimes.Add(sw.Elapsed.TotalMilliseconds);
                homeQueries = _counter.Count;
                Assert.NotNull(vm);
            }

            _output.WriteLine($"GetRevenueTrendAsync(30d): queries={trendQueries}, avgMs={trendTimes.Average():F2}");
            _output.WriteLine($"GetUserOrdersAsync(p1,10): queries={ordersQueries}, avgMs={ordersTimes.Average():F2}");
            _output.WriteLine($"GetHomeViewModelAsync: queries={homeQueries}, avgMs={homeTimes.Average():F2}");
        }

        private sealed class SqlQueryCounterInterceptor : DbCommandInterceptor
        {
            private int _count;
            public int Count => _count;
            public void Reset() => Interlocked.Exchange(ref _count, 0);

            public override InterceptionResult<DbDataReader> ReaderExecuting(
                DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
            {
                Interlocked.Increment(ref _count);
                return base.ReaderExecuting(command, eventData, result);
            }

            public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
                DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
                CancellationToken cancellationToken = default)
            {
                Interlocked.Increment(ref _count);
                return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
            }

            public override InterceptionResult<object> ScalarExecuting(
                DbCommand command, CommandEventData eventData, InterceptionResult<object> result)
            {
                Interlocked.Increment(ref _count);
                return base.ScalarExecuting(command, eventData, result);
            }

            public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
                DbCommand command, CommandEventData eventData, InterceptionResult<object> result,
                CancellationToken cancellationToken = default)
            {
                Interlocked.Increment(ref _count);
                return base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
            }
        }
    }
}
