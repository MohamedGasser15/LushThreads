using LushThreads.Application.Interfaces;
using LushThreads.Application.ServiceInterfaces;
using LushThreads.Application.Services;
using LushThreads.Domain.Constants;
using LushThreads.Domain.Entites;
using LushThreads.Infrastructure.Data;
using LushThreads.Infrastructure.Persistence;
using LushThreads.Infrastructure.Persistence.Repository;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System.Net;

namespace LushThreads.Tests
{
    public class PaymentSafetyRegressionTests : IClassFixture<SecurityIntegrationTests.TestWebAppFactory>, IAsyncLifetime
    {
        private readonly SecurityIntegrationTests.TestWebAppFactory _factory;
        private readonly string _databaseName = $"LushThreads_PaySafety_{Guid.NewGuid():N}";
        private string ConnectionString =>
            $"Server=(localdb)\\MSSQLLocalDB;Database={_databaseName};Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True";

        public PaymentSafetyRegressionTests(SecurityIntegrationTests.TestWebAppFactory factory)
        {
            _factory = factory;
        }

        public async Task InitializeAsync()
        {
            await using var db = CreateDbContext();
            await db.Database.MigrateAsync();

            db.Users.Add(new ApplicationUser
            {
                Id = "ps-buyer-1",
                UserName = "psbuyer@test.local",
                NormalizedUserName = "PSBUYER@TEST.LOCAL",
                Email = "psbuyer@test.local",
                NormalizedEmail = "PSBUYER@TEST.LOCAL",
                Name = "Safety Buyer",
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

        private OrderService CreateOrderService(ApplicationDbContext db, IStripePaymentGateway gateway)
        {
            var store = new Mock<IUserStore<ApplicationUser>>();
            var userManager = new Mock<UserManager<ApplicationUser>>(store.Object, null!, null!, null!, null!, null!, null!, null!, null!);
            return new OrderService(
                new OrderRepository(db, NullLogger<OrderRepository>.Instance),
                new OrderDetailRepository(db, NullLogger<OrderDetailRepository>.Instance),
                new StockRepository(db, NullLogger<StockRepository>.Instance),
                gateway,
                new AppTransactionManager(db),
                new Mock<IAdminActivityService>().Object,
                new Mock<IEmailSender>().Object,
                new Mock<IEmailTemplateService>().Object,
                userManager.Object,
                NullLogger<OrderService>.Instance);
        }

        private async Task<(int OrderId, int ProductId)> SeedOrderAsync(
            string orderStatus,
            string paymentStatus,
            string? sessionId,
            string? paymentIntentId,
            int stockQty = 5)
        {
            await using var db = CreateDbContext();
            var product = new Product
            {
                Product_Name = "Safety Tee " + Guid.NewGuid().ToString("N")[..6],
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

            var order = new OrderHeader
            {
                ApplicationUserId = "ps-buyer-1",
                OrderDate = DateTime.UtcNow,
                Subtotal = 100m,
                ShippingFee = 0m,
                Tax = 0m,
                OrderTotal = 100m,
                OrderStatus = orderStatus,
                PaymentStatus = paymentStatus,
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
                Count = 2,
                price = 50m
            });
            await db.SaveChangesAsync();

            return (order.Id, product.Product_Id);
        }

        private static StripeWebhookEventResult CreateEvent(int orderId, string sessionId, string piId, long amount = 10000, string currency = "usd", string userId = "ps-buyer-1")
            => new(
                "evt_" + Guid.NewGuid().ToString("N")[..8],
                "checkout.session.completed",
                false,
                false,
                sessionId,
                "paid",
                currency,
                amount,
                piId,
                "cus_1",
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["orderId"] = orderId.ToString(),
                    ["userId"] = userId
                });

        [Fact]
        public async Task ValidPaidWebhookAfterLocalCancellation_ReconcilesWithRefundWithoutReapprovingOrTouchingStock()
        {
            var sid = "cs_late_" + Guid.NewGuid().ToString("N")[..8];
            var pi = "pi_late_" + Guid.NewGuid().ToString("N")[..8];
            var (orderId, productId) = await SeedOrderAsync(SD.StatusCancelled, SD.PaymentStatusRejected, sid, pi, stockQty: 5);

            var gateway = new Mock<IStripePaymentGateway>();
            gateway.Setup(g => g.CreateRefundAsync(pi, $"refund-order-{orderId}-{pi}", It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PaymentRefundResult(true, false, "re_late_1", "succeeded", null));

            await using var db = CreateDbContext();
            var res = await CreateCartService(db, gateway.Object).ConfirmOrderFromWebhookAsync(CreateEvent(orderId, sid, pi));

            Assert.Equal(WebhookConfirmationOutcome.Handled, res.Outcome);

            await using var verifyDb = CreateDbContext();
            var order = await verifyDb.OrderHeaders.SingleAsync(o => o.Id == orderId);
            var stock = await verifyDb.Stocks.SingleAsync(s => s.Product_Id == productId && s.Size == "M");

            Assert.Equal(SD.StatusCancelled, order.OrderStatus);
            Assert.Equal(SD.PaymentStatusRefunded, order.PaymentStatus);
            Assert.Equal(5, stock.Quantity);
            gateway.Verify(g => g.CreateRefundAsync(pi, $"refund-order-{orderId}-{pi}", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task InvalidPaymentBindingOnCancelledOrder_RejectedWithoutRefund()
        {
            var sid = "cs_inv_" + Guid.NewGuid().ToString("N")[..8];
            var pi = "pi_inv_" + Guid.NewGuid().ToString("N")[..8];
            var (orderId, _) = await SeedOrderAsync(SD.StatusCancelled, SD.PaymentStatusRejected, sid, pi);

            var gateway = new Mock<IStripePaymentGateway>();
            await using var db = CreateDbContext();
            var res = await CreateCartService(db, gateway.Object).ConfirmOrderFromWebhookAsync(CreateEvent(orderId, sid, pi, amount: 9999));

            Assert.Equal(WebhookConfirmationOutcome.ValidationRejected, res.Outcome);
            gateway.Verify(g => g.CreateRefundAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task DuplicateAndConcurrentLatePaymentWebhooks_RefundExactlyOnceAndPreserveStock()
        {
            var sid = "cs_duplate_" + Guid.NewGuid().ToString("N")[..8];
            var pi = "pi_duplate_" + Guid.NewGuid().ToString("N")[..8];
            var (orderId, productId) = await SeedOrderAsync(SD.StatusCancelled, SD.PaymentStatusRejected, sid, pi, stockQty: 7);

            var gateway = new Mock<IStripePaymentGateway>();
            gateway.Setup(g => g.CreateRefundAsync(pi, $"refund-order-{orderId}-{pi}", It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PaymentRefundResult(true, false, "re_dup_1", "succeeded", null));

            var ev = CreateEvent(orderId, sid, pi);
            var concurrentResults = await Task.WhenAll(
                Task.Run(async () => { await using var db = CreateDbContext(); return await CreateCartService(db, gateway.Object).ConfirmOrderFromWebhookAsync(ev); }),
                Task.Run(async () => { await using var db = CreateDbContext(); return await CreateCartService(db, gateway.Object).ConfirmOrderFromWebhookAsync(ev); }));

            Assert.All(concurrentResults, r => Assert.Equal(WebhookConfirmationOutcome.Handled, r.Outcome));

            // Subsequent duplicate delivery
            await using var dupDb = CreateDbContext();
            var third = await CreateCartService(dupDb, gateway.Object).ConfirmOrderFromWebhookAsync(ev);
            Assert.Equal(WebhookConfirmationOutcome.Handled, third.Outcome);

            await using var verifyDb = CreateDbContext();
            var stock = await verifyDb.Stocks.SingleAsync(s => s.Product_Id == productId && s.Size == "M");
            Assert.Equal(7, stock.Quantity);
            gateway.Verify(g => g.CreateRefundAsync(pi, $"refund-order-{orderId}-{pi}", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task TemporaryRefundFailure_SetsRefundFailed_AndRetryRefundSucceedsWithoutDuplicateOrStockChange()
        {
            var sid = "cs_tmpfail_" + Guid.NewGuid().ToString("N")[..8];
            var pi = "pi_tmpfail_" + Guid.NewGuid().ToString("N")[..8];
            var (orderId, productId) = await SeedOrderAsync(SD.StatusCancelled, SD.PaymentStatusPending, sid, pi, stockQty: 6);

            var gateway = new Mock<IStripePaymentGateway>();
            gateway.SetupSequence(g => g.CreateRefundAsync(pi, $"refund-order-{orderId}-{pi}", It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PaymentRefundResult(false, false, null, "failed", "Temporary Stripe outage"))
                .ReturnsAsync(new PaymentRefundResult(true, false, "re_retry_1", "succeeded", null));

            await using var db1 = CreateDbContext();
            var whResult = await CreateCartService(db1, gateway.Object).ConfirmOrderFromWebhookAsync(CreateEvent(orderId, sid, pi));
            Assert.Equal(WebhookConfirmationOutcome.TransientFailure, whResult.Outcome);

            await using var dbCheck = CreateDbContext();
            var failedOrder = await dbCheck.OrderHeaders.SingleAsync(o => o.Id == orderId);
            Assert.Equal(SD.PaymentStatusRefundFailed, failedOrder.PaymentStatus);

            // Admin RetryRefundAsync succeeds
            await using var db2 = CreateDbContext();
            var retried = await CreateOrderService(db2, gateway.Object).RetryRefundAsync(orderId, "admin-1", "127.0.0.1");
            Assert.True(retried);

            // Repeated RetryRefundAsync is rejected without calling Stripe again
            await using var db3 = CreateDbContext();
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                CreateOrderService(db3, gateway.Object).RetryRefundAsync(orderId, "admin-1", "127.0.0.1"));

            await using var verifyDb = CreateDbContext();
            var finalOrder = await verifyDb.OrderHeaders.SingleAsync(o => o.Id == orderId);
            var stock = await verifyDb.Stocks.SingleAsync(s => s.Product_Id == productId && s.Size == "M");
            Assert.Equal(SD.StatusCancelled, finalOrder.OrderStatus);
            Assert.Equal(SD.PaymentStatusRefunded, finalOrder.PaymentStatus);
            Assert.Equal(6, stock.Quantity);
            gateway.Verify(g => g.CreateRefundAsync(pi, $"refund-order-{orderId}-{pi}", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
        }

        [Fact]
        public async Task ConcurrentRefundRetries_AndRefundPendingRecovery_WorkWithoutDuplicateRefunds()
        {
            var pi = "pi_pend_" + Guid.NewGuid().ToString("N")[..8];
            var (orderId, _) = await SeedOrderAsync(SD.StatusCancelled, SD.PaymentStatusRefundPending, "cs_pend_" + Guid.NewGuid().ToString("N")[..8], pi);

            var gateway = new Mock<IStripePaymentGateway>();
            gateway.Setup(g => g.CreateRefundAsync(pi, $"refund-order-{orderId}-{pi}", It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PaymentRefundResult(true, false, "re_pend_1", "succeeded", null));

            var t1 = Task.Run(async () => { await using var db = CreateDbContext(); return await CreateOrderService(db, gateway.Object).RetryRefundAsync(orderId, "admin-1", "127.0.0.1"); });
            var t2 = Task.Run(async () => { await using var db = CreateDbContext(); return await CreateOrderService(db, gateway.Object).RetryRefundAsync(orderId, "admin-1", "127.0.0.1"); });

            var outcomes = await Task.WhenAll(
                t1.ContinueWith(t => t.IsCompletedSuccessfully && t.Result),
                t2.ContinueWith(t => t.IsCompletedSuccessfully && t.Result));

            Assert.Single(outcomes, ok => ok);
            gateway.Verify(g => g.CreateRefundAsync(pi, $"refund-order-{orderId}-{pi}", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task RetryRefund_PendingAndFailedProviderResponses_PersistCorrectState()
        {
            var pi = "pi_prov_" + Guid.NewGuid().ToString("N")[..8];
            var (orderId, _) = await SeedOrderAsync(SD.StatusCancelled, SD.PaymentStatusRefundFailed, "cs_prov_" + Guid.NewGuid().ToString("N")[..8], pi);

            var gateway = new Mock<IStripePaymentGateway>();
            gateway.SetupSequence(g => g.CreateRefundAsync(pi, $"refund-order-{orderId}-{pi}", It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PaymentRefundResult(false, true, "re_p", "pending", null))
                .ReturnsAsync(new PaymentRefundResult(false, false, null, "failed", "Provider error"));

            await using var db1 = CreateDbContext();
            var pendingRes = await CreateOrderService(db1, gateway.Object).RetryRefundAsync(orderId, "admin-1", "127.0.0.1");
            Assert.False(pendingRes);

            await using var dbCheck1 = CreateDbContext();
            Assert.Equal(SD.PaymentStatusRefundPending, (await dbCheck1.OrderHeaders.SingleAsync(o => o.Id == orderId)).PaymentStatus);

            await using var db2 = CreateDbContext();
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                CreateOrderService(db2, gateway.Object).RetryRefundAsync(orderId, "admin-1", "127.0.0.1"));

            await using var dbCheck2 = CreateDbContext();
            Assert.Equal(SD.PaymentStatusRefundFailed, (await dbCheck2.OrderHeaders.SingleAsync(o => o.Id == orderId)).PaymentStatus);
        }

        [Fact]
        public async Task WebhookBeforeSessionIdPersistence_ReturnsTransientFailure_ThenSucceedsAfterPersistence()
        {
            var sid = "cs_race_persist_" + Guid.NewGuid().ToString("N")[..8];
            var pi = "pi_race_persist_" + Guid.NewGuid().ToString("N")[..8];
            var (orderId, productId) = await SeedOrderAsync(SD.StatusPending, SD.PaymentStatusPending, sessionId: null, paymentIntentId: null, stockQty: 5);

            var gateway = new Mock<IStripePaymentGateway>();
            var ev = CreateEvent(orderId, sid, pi);

            // 1. Arrives before SessionId persisted -> 503 TransientFailure, no approval, no stock change
            await using var db1 = CreateDbContext();
            var first = await CreateCartService(db1, gateway.Object).ConfirmOrderFromWebhookAsync(ev);
            Assert.Equal(WebhookConfirmationOutcome.TransientFailure, first.Outcome);

            // 2. SessionId is persisted
            await using (var dbUpdate = CreateDbContext())
            {
                var order = await dbUpdate.OrderHeaders.SingleAsync(o => o.Id == orderId);
                order.SessionId = sid;
                order.PaymentIntentId = pi;
                await dbUpdate.SaveChangesAsync();
            }

            // 3. Stripe retries -> Handled, Approved, stock deducted once
            await using var db2 = CreateDbContext();
            var retry = await CreateCartService(db2, gateway.Object).ConfirmOrderFromWebhookAsync(ev);
            Assert.Equal(WebhookConfirmationOutcome.Handled, retry.Outcome);

            // 4. Non-empty mismatched SessionId is still rejected (400)
            await using var db3 = CreateDbContext();
            var mismatched = await CreateCartService(db3, gateway.Object).ConfirmOrderFromWebhookAsync(CreateEvent(orderId, "cs_wrong_999", pi));
            Assert.Equal(WebhookConfirmationOutcome.ValidationRejected, mismatched.Outcome);

            await using var verifyDb = CreateDbContext();
            var finalOrder = await verifyDb.OrderHeaders.SingleAsync(o => o.Id == orderId);
            var stock = await verifyDb.Stocks.SingleAsync(s => s.Product_Id == productId && s.Size == "M");
            Assert.Equal(SD.StatusApproved, finalOrder.OrderStatus);
            Assert.Equal(3, stock.Quantity);
        }

        [Fact]
        public async Task RetryRefundEndpoint_RequiresAdminAuthAndAntiforgeryToken()
        {
            // Unauthenticated -> 302 redirect to Customer Login
            var unauthClient = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            using var form1 = new FormUrlEncodedContent(new Dictionary<string, string> { ["id"] = "1" });
            var unauthResp = await unauthClient.PostAsync("/Admin/Order/RetryRefund/1", form1);
            Assert.Equal(HttpStatusCode.Redirect, unauthResp.StatusCode);
            Assert.StartsWith("/Customer/Account/Login", unauthResp.Headers.Location!.AbsolutePath, StringComparison.OrdinalIgnoreCase);

            // Authenticated Demo Admin WITHOUT antiforgery token -> 400 Bad Request
            var adminClient = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            var loginPage = await adminClient.GetStringAsync("/Customer/Account/Login");
            var match = System.Text.RegularExpressions.Regex.Match(loginPage, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""");
            using var loginForm = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = SD.DemoAdminEmail,
                ["Password"] = "Admin1234@",
                ["__RequestVerificationToken"] = match.Groups[1].Value
            });
            var loginResp = await adminClient.PostAsync("/Customer/Account/Login", loginForm);
            Assert.Equal(HttpStatusCode.Redirect, loginResp.StatusCode);

            using var noTokenForm = new FormUrlEncodedContent(new Dictionary<string, string> { ["id"] = "1" });
            var missingTokenResp = await adminClient.PostAsync("/Admin/Order/RetryRefund/1", noTokenForm);
            Assert.Equal(HttpStatusCode.BadRequest, missingTokenResp.StatusCode);
        }
    }
}
