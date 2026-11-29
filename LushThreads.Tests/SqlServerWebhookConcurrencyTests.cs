using LushThreads.Application.ServiceInterfaces;
using LushThreads.Application.Services;
using LushThreads.Application.ViewModels.OrderAnalytics;
using LushThreads.Domain.Constants;
using LushThreads.Domain.Entites;
using LushThreads.Infrastructure.Data;
using LushThreads.Infrastructure.Persistence;
using LushThreads.Infrastructure.Persistence.Repository;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace LushThreads.Tests
{
    /// <summary>
    /// Isolated SQL Server concurrency and relational regression tests for Stripe webhook recovery
    /// and analytics DayOfWeek projection.
    /// </summary>
    public class SqlServerWebhookConcurrencyTests : IAsyncLifetime
    {
        private readonly string _databaseName = $"LushThreads_WebhookTest_{Guid.NewGuid():N}";
        private string ConnectionString =>
            $"Server=(localdb)\\MSSQLLocalDB;Database={_databaseName};Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True";

        public async Task InitializeAsync()
        {
            await using var db = CreateDbContext();
            await db.Database.MigrateAsync();

            db.Users.Add(new ApplicationUser
            {
                Id = "wh-buyer-1",
                UserName = "whbuyer@test.local",
                NormalizedUserName = "WHBUYER@TEST.LOCAL",
                Email = "whbuyer@test.local",
                NormalizedEmail = "WHBUYER@TEST.LOCAL",
                Name = "Webhook Buyer",
                SecurityStamp = Guid.NewGuid().ToString()
            });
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
                .Options;
            return new ApplicationDbContext(options);
        }

        private CartService CreateCartService(ApplicationDbContext db, IStripePaymentGateway gateway)
        {
            return new CartService(
                new CartItemRepository(db, NullLogger<CartItemRepository>.Instance),
                new ProductRepository(db, NullLogger<ProductRepository>.Instance),
                new OrderRepository(db, NullLogger<OrderRepository>.Instance),
                new OrderDetailRepository(db, NullLogger<OrderDetailRepository>.Instance),
                new StockRepository(db, NullLogger<StockRepository>.Instance),
                new PaymentMethodRepository(db, NullLogger<PaymentMethodRepository>.Instance),
                gateway,
                new AppTransactionManager(db),
                NullLogger<CartService>.Instance);
        }

        private async Task<(int OrderId, int ProductId)> SeedPendingStripeOrderAsync(
            int stockQty,
            int orderQty,
            string sessionId,
            string paymentIntentId)
        {
            await using var db = CreateDbContext();
            var product = new Product
            {
                Product_Name = "Webhook Tee " + Guid.NewGuid().ToString("N")[..6],
                Product_Description = "Desc",
                Product_Price = 50m,
                Product_Color = "Black",
                imgUrl = "/img/p1.png",
                Category_Id = 1,
                brand_Id = 1
            };
            db.Products.Add(product);
            await db.SaveChangesAsync();

            db.Stocks.Add(new Stock { Product_Id = product.Product_Id, Size = "M", Quantity = stockQty });
            db.CartItems.Add(new CartItem { UserId = "wh-buyer-1", ProductId = product.Product_Id, Size = "M", Quantity = orderQty });

            var order = new OrderHeader
            {
                ApplicationUserId = "wh-buyer-1",
                OrderDate = DateTime.UtcNow,
                Subtotal = 50m * orderQty,
                ShippingFee = 0m,
                Tax = 0m,
                OrderTotal = 50m * orderQty,
                OrderStatus = SD.StatusPending,
                PaymentStatus = SD.PaymentStatusPending,
                SessionId = sessionId,
                PaymentIntentId = paymentIntentId
            };
            db.OrderHeaders.Add(order);
            await db.SaveChangesAsync();

            db.OrderDetails.Add(new OrderDetail
            {
                OrderHeaderId = order.Id,
                ProductId = product.Product_Id,
                Size = "M",
                Count = orderQty,
                price = 50m
            });
            await db.SaveChangesAsync();

            return (order.Id, product.Product_Id);
        }

        [Fact]
        public async Task ConcurrentDuplicateWebhooks_ApproveOnceAndDeductStockOnce()
        {
            var sessionId = "cs_dup_" + Guid.NewGuid().ToString("N")[..8];
            var piId = "pi_dup_" + Guid.NewGuid().ToString("N")[..8];
            var (orderId, productId) = await SeedPendingStripeOrderAsync(stockQty: 5, orderQty: 2, sessionId, piId);

            var gateway = new Mock<IStripePaymentGateway>();
            var ev = new StripeWebhookEventResult(
                "evt_dup", "checkout.session.completed", false, false,
                sessionId, "paid", "usd", 10000, piId, null,
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["orderId"] = orderId.ToString(),
                    ["userId"] = "wh-buyer-1"
                });

            var results = await Task.WhenAll(
                Task.Run(async () =>
                {
                    await using var db = CreateDbContext();
                    return await CreateCartService(db, gateway.Object).ConfirmOrderFromWebhookAsync(ev);
                }),
                Task.Run(async () =>
                {
                    await using var db = CreateDbContext();
                    return await CreateCartService(db, gateway.Object).ConfirmOrderFromWebhookAsync(ev);
                }));

            Assert.All(results, r => Assert.Equal(WebhookConfirmationOutcome.Handled, r.Outcome));

            await using var verifyDb = CreateDbContext();
            var stock = await verifyDb.Stocks.SingleAsync(s => s.Product_Id == productId && s.Size == "M");
            var order = await verifyDb.OrderHeaders.SingleAsync(o => o.Id == orderId);
            var cartCount = await verifyDb.CartItems.CountAsync(c => c.UserId == "wh-buyer-1" && c.ProductId == productId);

            Assert.Equal(3, stock.Quantity);
            Assert.Equal(SD.StatusApproved, order.OrderStatus);
            Assert.Equal(SD.PaymentStatusApproved, order.PaymentStatus);
            Assert.Equal(0, cartCount);
            gateway.Verify(g => g.CreateRefundAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task ConcurrentBrowserAndWebhookConfirmation_ApproveOnceWithoutDoubleDeductionOrRefund()
        {
            var sessionId = "cs_race_" + Guid.NewGuid().ToString("N")[..8];
            var piId = "pi_race_" + Guid.NewGuid().ToString("N")[..8];
            var (orderId, productId) = await SeedPendingStripeOrderAsync(stockQty: 4, orderQty: 2, sessionId, piId);

            var gateway = new Mock<IStripePaymentGateway>();
            gateway.Setup(g => g.GetCheckoutSessionAsync(sessionId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PaymentSessionDetails(
                    sessionId, "paid", "usd", 10000, piId, null,
                    new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["orderId"] = orderId.ToString(),
                        ["userId"] = "wh-buyer-1"
                    }));

            var ev = new StripeWebhookEventResult(
                "evt_race", "checkout.session.completed", false, false,
                sessionId, "paid", "usd", 10000, piId, null,
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["orderId"] = orderId.ToString(),
                    ["userId"] = "wh-buyer-1"
                });

            var browserTask = Task.Run(async () =>
            {
                await using var db = CreateDbContext();
                return await CreateCartService(db, gateway.Object).ConfirmOrderAsync(orderId, sessionId, "wh-buyer-1");
            });
            var webhookTask = Task.Run(async () =>
            {
                await using var db = CreateDbContext();
                return await CreateCartService(db, gateway.Object).ConfirmOrderFromWebhookAsync(ev);
            });

            var (browserRes, webhookRes) = (await browserTask, await webhookTask);

            Assert.True(browserRes.success);
            Assert.Equal(WebhookConfirmationOutcome.Handled, webhookRes.Outcome);

            await using var verifyDb = CreateDbContext();
            var stock = await verifyDb.Stocks.SingleAsync(s => s.Product_Id == productId && s.Size == "M");
            var order = await verifyDb.OrderHeaders.SingleAsync(o => o.Id == orderId);

            Assert.Equal(2, stock.Quantity);
            Assert.Equal(SD.StatusApproved, order.OrderStatus);
            gateway.Verify(g => g.CreateRefundAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task Webhook_InsufficientInventory_RollsBackAndIssuesCompensatingRefund()
        {
            var sessionId = "cs_oos_" + Guid.NewGuid().ToString("N")[..8];
            var piId = "pi_oos_" + Guid.NewGuid().ToString("N")[..8];
            var (orderId, productId) = await SeedPendingStripeOrderAsync(stockQty: 1, orderQty: 3, sessionId, piId);

            var gateway = new Mock<IStripePaymentGateway>();
            gateway.Setup(g => g.CreateRefundAsync(piId, $"refund-order-{orderId}-{piId}", It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PaymentRefundResult(true, false, "re_test_1", "succeeded", null));

            var ev = new StripeWebhookEventResult(
                "evt_oos", "checkout.session.completed", false, false,
                sessionId, "paid", "usd", 15000, piId, null,
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["orderId"] = orderId.ToString(),
                    ["userId"] = "wh-buyer-1"
                });

            await using var db = CreateDbContext();
            var result = await CreateCartService(db, gateway.Object).ConfirmOrderFromWebhookAsync(ev);

            Assert.Equal(WebhookConfirmationOutcome.Handled, result.Outcome);

            await using var verifyDb = CreateDbContext();
            var stock = await verifyDb.Stocks.SingleAsync(s => s.Product_Id == productId && s.Size == "M");
            var order = await verifyDb.OrderHeaders.SingleAsync(o => o.Id == orderId);

            Assert.Equal(1, stock.Quantity);
            Assert.Equal(SD.StatusCancelled, order.OrderStatus);
            Assert.Equal(SD.PaymentStatusRefunded, order.PaymentStatus);
            gateway.Verify(g => g.CreateRefundAsync(piId, $"refund-order-{orderId}-{piId}", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task OrderRepository_GetSalesByDayOfWeekAsync_ExecutesOnSqlServerWithoutTranslationError()
        {
            await using var db = CreateDbContext();
            var monday = new DateTime(2026, 11, 23, 14, 0, 0, DateTimeKind.Utc); // Monday
            var tuesday = new DateTime(2026, 11, 24, 10, 0, 0, DateTimeKind.Utc); // Tuesday

            db.OrderHeaders.AddRange(
                new OrderHeader { ApplicationUserId = "wh-buyer-1", OrderDate = monday, OrderTotal = 120m, OrderStatus = SD.StatusApproved, PaymentStatus = SD.PaymentStatusApproved },
                new OrderHeader { ApplicationUserId = "wh-buyer-1", OrderDate = monday.AddHours(2), OrderTotal = 80m, OrderStatus = SD.StatusApproved, PaymentStatus = SD.PaymentStatusApproved },
                new OrderHeader { ApplicationUserId = "wh-buyer-1", OrderDate = tuesday, OrderTotal = 50m, OrderStatus = SD.StatusCancelled, PaymentStatus = SD.PaymentStatusRefunded }
            );
            await db.SaveChangesAsync();

            var repo = new OrderRepository(db, NullLogger<OrderRepository>.Instance);
            var approvedOnly = await repo.GetSalesByDayOfWeekAsync(
                monday.AddDays(-1),
                tuesday.AddDays(1),
                new OrderAnalyticsFilter { OrderStatus = SD.StatusApproved });

            var mondayGroup = Assert.Single(approvedOnly, g => g.DayOfWeek == DayOfWeek.Monday);
            Assert.Equal(200m, mondayGroup.Revenue);
            Assert.Equal(2, mondayGroup.OrderCount);
            Assert.DoesNotContain(approvedOnly, g => g.DayOfWeek == DayOfWeek.Tuesday);
        }
    }
}
