using LushThreads.Application.ServiceInterfaces;
using LushThreads.Application.Services;
using LushThreads.Domain.Constants;
using LushThreads.Domain.Entites;
using LushThreads.Infrastructure.Data;
using LushThreads.Infrastructure.Persistence;
using LushThreads.Infrastructure.Persistence.Repository;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System.Collections.Concurrent;

namespace LushThreads.Tests
{
    /// <summary>
    /// Verifies relational transactions, atomic ExecuteUpdateAsync stock/order operations,
    /// tracked-entity detachment, and concurrency guarantees against an isolated LocalDB SQL Server database.
    /// </summary>
    public class SqlServerOrderConcurrencyTests : IAsyncLifetime
    {
        private readonly string _databaseName = $"LushThreads_OrderTest_{Guid.NewGuid():N}";
        private string ConnectionString =>
            $"Server=(localdb)\\MSSQLLocalDB;Database={_databaseName};Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True";

        public async Task InitializeAsync()
        {
            await using var db = CreateDbContext();
            await db.Database.MigrateAsync();

            db.Users.Add(new ApplicationUser
            {
                Id = "sql-buyer-1",
                UserName = "buyer1@test.local",
                NormalizedUserName = "BUYER1@TEST.LOCAL",
                Email = "buyer1@test.local",
                NormalizedEmail = "BUYER1@TEST.LOCAL",
                Name = "Buyer One",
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

        private async Task<(int ProductId, int SecondProductId)> SeedTwoProductsAsync(int stock1, int stock2)
        {
            await using var db = CreateDbContext();
            var p1 = new Product
            {
                Product_Name = "Limited Tee " + Guid.NewGuid().ToString("N")[..6],
                Product_Description = "Desc",
                Product_Price = 50m,
                Product_Color = "Black",
                imgUrl = "/img/p1.png",
                Category_Id = 1,
                brand_Id = 1
            };
            var p2 = new Product
            {
                Product_Name = "Limited Shorts " + Guid.NewGuid().ToString("N")[..6],
                Product_Description = "Desc",
                Product_Price = 40m,
                Product_Color = "Blue",
                imgUrl = "/img/p2.png",
                Category_Id = 3,
                brand_Id = 1
            };
            db.Products.AddRange(p1, p2);
            await db.SaveChangesAsync();

            db.Stocks.AddRange(
                new Stock { Product_Id = p1.Product_Id, Size = "M", Quantity = stock1 },
                new Stock { Product_Id = p2.Product_Id, Size = "L", Quantity = stock2 });
            await db.SaveChangesAsync();

            return (p1.Product_Id, p2.Product_Id);
        }

        private static CartService CreateCartService(ApplicationDbContext db, IStripePaymentGateway stripe)
        {
            return new CartService(
                new CartItemRepository(db, NullLogger<Repository<CartItem>>.Instance),
                new ProductRepository(db, NullLogger<Repository<Product>>.Instance),
                new OrderRepository(db, NullLogger<Repository<OrderHeader>>.Instance),
                new OrderDetailRepository(db, NullLogger<Repository<OrderDetail>>.Instance),
                new StockRepository(db, NullLogger<Repository<Stock>>.Instance),
                new PaymentMethodRepository(db, NullLogger<Repository<PaymentMethod>>.Instance),
                stripe,
                new AppTransactionManager(db),
                NullLogger<CartService>.Instance);
        }

        private static OrderService CreateOrderService(ApplicationDbContext db, IStripePaymentGateway stripe)
        {
            return new OrderService(
                new OrderRepository(db, NullLogger<Repository<OrderHeader>>.Instance),
                new OrderDetailRepository(db, NullLogger<Repository<OrderDetail>>.Instance),
                new StockRepository(db, NullLogger<Repository<Stock>>.Instance),
                stripe,
                new AppTransactionManager(db),
                new Mock<IAdminActivityService>().Object,
                new Mock<IEmailSender>().Object,
                new Mock<IEmailTemplateService>().Object,
                TestHelpers.CreateUserManagerMock().Object,
                NullLogger<OrderService>.Instance);
        }

        [Fact]
        public async Task SqlServer_ConcurrentLastItemPurchases_NeverOversell_AndRefundLosers()
        {
            var (prodId, _) = await SeedTwoProductsAsync(stock1: 1, stock2: 0);
            var orderIds = new List<int>();

            await using (var setupDb = CreateDbContext())
            {
                for (int i = 0; i < 5; i++)
                {
                    var oh = new OrderHeader
                    {
                        ApplicationUserId = "sql-buyer-1",
                        OrderTotal = 68.00m,
                        Subtotal = 50.00m,
                        ShippingFee = 10.00m,
                        Tax = 8.00m,
                        OrderStatus = SD.StatusPending,
                        PaymentStatus = SD.PaymentStatusPending,
                        SessionId = $"cs_last_{prodId}_{i}",
                        Name = "Buyer",
                        PhoneNumber = "123",
                        StreetAddress = "St",
                        Country = "US",
                        PostalCode = "10001"
                    };
                    setupDb.OrderHeaders.Add(oh);
                    await setupDb.SaveChangesAsync();
                    setupDb.OrderDetails.Add(new OrderDetail
                    {
                        OrderHeaderId = oh.Id,
                        ProductId = prodId,
                        Size = "M",
                        Count = 1,
                        price = 50
                    });
                    await setupDb.SaveChangesAsync();
                    orderIds.Add(oh.Id);
                }
            }

            var refundedIntents = new ConcurrentBag<string>();
            var stripe = new Mock<IStripePaymentGateway>();
            stripe.Setup(s => s.GetCheckoutSessionAsync(It.IsAny<string>(), default))
                .ReturnsAsync((string sid, CancellationToken _) =>
                    new PaymentSessionDetails(sid, "paid", "usd", 6800, $"pi_{sid}", null, new Dictionary<string, string>()));
            stripe.Setup(s => s.CreateRefundAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), default))
                .Callback<string, string, string, CancellationToken>((pi, _, _, _) => refundedIntents.Add(pi))
                .ReturnsAsync(new PaymentRefundResult(true, false, "re_ok", "succeeded", null));

            var results = await Task.WhenAll(orderIds.Select(async oid =>
            {
                await using var db = CreateDbContext();
                var svc = CreateCartService(db, stripe.Object);
                return await svc.ConfirmOrderAsync(oid, $"cs_last_{prodId}_{orderIds.IndexOf(oid)}", "sql-buyer-1");
            }));

            Assert.Equal(1, results.Count(r => r.success));
            Assert.Equal(4, results.Count(r => !r.success));
            Assert.Equal(4, refundedIntents.Count);

            await using var verifyDb = CreateDbContext();
            var stock = await verifyDb.Stocks.SingleAsync(s => s.Product_Id == prodId && s.Size == "M");
            Assert.Equal(0, stock.Quantity);
        }

        [Fact]
        public async Task SqlServer_ConcurrentSameOrderConfirmation_DeductsOnce_AndNeverRefundsWinner()
        {
            var (prodId, _) = await SeedTwoProductsAsync(stock1: 5, stock2: 0);
            int orderId;
            await using (var setupDb = CreateDbContext())
            {
                var oh = new OrderHeader
                {
                    ApplicationUserId = "sql-buyer-1",
                    OrderTotal = 68.00m,
                    OrderStatus = SD.StatusPending,
                    PaymentStatus = SD.PaymentStatusPending,
                    SessionId = $"cs_same_{prodId}",
                    Name = "Buyer",
                    PhoneNumber = "123",
                    StreetAddress = "St",
                    Country = "US",
                    PostalCode = "10001"
                };
                setupDb.OrderHeaders.Add(oh);
                await setupDb.SaveChangesAsync();
                setupDb.OrderDetails.Add(new OrderDetail { OrderHeaderId = oh.Id, ProductId = prodId, Size = "M", Count = 2, price = 50 });
                await setupDb.SaveChangesAsync();
                orderId = oh.Id;
            }

            var stripe = new Mock<IStripePaymentGateway>();
            stripe.Setup(s => s.GetCheckoutSessionAsync($"cs_same_{prodId}", default))
                .ReturnsAsync(new PaymentSessionDetails($"cs_same_{prodId}", "paid", "usd", 6800, $"pi_same_{prodId}", null, new Dictionary<string, string>()));

            var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(async _ =>
            {
                await using var db = CreateDbContext();
                var svc = CreateCartService(db, stripe.Object);
                return await svc.ConfirmOrderAsync(orderId, $"cs_same_{prodId}", "sql-buyer-1");
            }));

            Assert.All(results, r => Assert.True(r.success));
            stripe.Verify(s => s.CreateRefundAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), default), Times.Never);

            await using var verifyDb = CreateDbContext();
            var stock = await verifyDb.Stocks.SingleAsync(s => s.Product_Id == prodId && s.Size == "M");
            Assert.Equal(3, stock.Quantity); // 5 - 2 = 3 (deducted once)
        }

        [Fact]
        public async Task SqlServer_ConcurrentOrderApproval_AndConcurrentCancellation_ExecuteOnce()
        {
            var (prodId, _) = await SeedTwoProductsAsync(stock1: 10, stock2: 0);
            int orderId;
            await using (var setupDb = CreateDbContext())
            {
                var oh = new OrderHeader
                {
                    ApplicationUserId = "sql-buyer-1",
                    OrderTotal = 68.00m,
                    OrderStatus = SD.StatusPending,
                    PaymentStatus = SD.PaymentStatusApproved,
                    SessionId = $"cs_conc_{prodId}",
                    PaymentIntentId = $"pi_conc_{prodId}",
                    Name = "Buyer",
                    PhoneNumber = "123",
                    StreetAddress = "St",
                    Country = "US",
                    PostalCode = "10001"
                };
                setupDb.OrderHeaders.Add(oh);
                await setupDb.SaveChangesAsync();
                setupDb.OrderDetails.Add(new OrderDetail { OrderHeaderId = oh.Id, ProductId = prodId, Size = "M", Count = 3, price = 50 });
                await setupDb.SaveChangesAsync();
                orderId = oh.Id;
            }

            var stripe = new Mock<IStripePaymentGateway>();
            stripe.Setup(s => s.CreateRefundAsync($"pi_conc_{prodId}", It.IsAny<string>(), "requested_by_customer", default))
                .ReturnsAsync(new PaymentRefundResult(true, false, "re_conc", "succeeded", null));

            // 5 concurrent approvals -> 1 succeeds, 4 fail
            var approveOutcomes = await Task.WhenAll(Enumerable.Range(0, 5).Select(async _ =>
            {
                await using var db = CreateDbContext();
                var svc = CreateOrderService(db, stripe.Object);
                try
                {
                    await svc.ApproveOrderAsync(orderId, "admin-1", "127.0.0.1");
                    return true;
                }
                catch
                {
                    return false;
                }
            }));

            Assert.Equal(1, approveOutcomes.Count(x => x));

            await using (var checkDb = CreateDbContext())
            {
                var stockAfterApprove = await checkDb.Stocks.SingleAsync(s => s.Product_Id == prodId && s.Size == "M");
                Assert.Equal(7, stockAfterApprove.Quantity); // 10 - 3
            }

            // 5 concurrent cancellations -> 1 succeeds, 4 fail, refund & restore happen once
            var cancelOutcomes = await Task.WhenAll(Enumerable.Range(0, 5).Select(async _ =>
            {
                await using var db = CreateDbContext();
                var svc = CreateOrderService(db, stripe.Object);
                try
                {
                    await svc.CancelOrderAsync(orderId, "admin-1", "127.0.0.1");
                    return true;
                }
                catch
                {
                    return false;
                }
            }));

            Assert.Equal(1, cancelOutcomes.Count(x => x));
            stripe.Verify(s => s.CreateRefundAsync($"pi_conc_{prodId}", It.IsAny<string>(), "requested_by_customer", default), Times.Once);

            await using var finalDb = CreateDbContext();
            var stockAfterCancel = await finalDb.Stocks.SingleAsync(s => s.Product_Id == prodId && s.Size == "M");
            Assert.Equal(10, stockAfterCancel.Quantity); // Restored once
        }

        [Fact]
        public async Task SqlServer_MultiItemTransactionRollback_PreservesFirstItemStockOnSecondItemFailure()
        {
            var (p1, p2) = await SeedTwoProductsAsync(stock1: 5, stock2: 0);
            int orderId;
            await using (var setupDb = CreateDbContext())
            {
                var oh = new OrderHeader
                {
                    ApplicationUserId = "sql-buyer-1",
                    OrderTotal = 100.00m,
                    OrderStatus = SD.StatusPending,
                    PaymentStatus = SD.PaymentStatusDelayedPayment,
                    Name = "Buyer",
                    PhoneNumber = "123",
                    StreetAddress = "St",
                    Country = "US",
                    PostalCode = "10001"
                };
                setupDb.OrderHeaders.Add(oh);
                await setupDb.SaveChangesAsync();
                setupDb.OrderDetails.AddRange(
                    new OrderDetail { OrderHeaderId = oh.Id, ProductId = p1, Size = "M", Count = 2, price = 50 },
                    new OrderDetail { OrderHeaderId = oh.Id, ProductId = p2, Size = "L", Count = 1, price = 40 });
                await setupDb.SaveChangesAsync();
                orderId = oh.Id;
            }

            await using (var db = CreateDbContext())
            {
                var svc = CreateOrderService(db, new Mock<IStripePaymentGateway>().Object);
                await Assert.ThrowsAsync<InvalidOperationException>(() => svc.ApproveOrderAsync(orderId, "admin-1", "127.0.0.1"));
            }

            await using var verifyDb = CreateDbContext();
            var s1 = await verifyDb.Stocks.SingleAsync(s => s.Product_Id == p1 && s.Size == "M");
            var order = await verifyDb.OrderHeaders.SingleAsync(o => o.Id == orderId);
            Assert.Equal(5, s1.Quantity);
            Assert.Equal(SD.StatusPending, order.OrderStatus);
        }

        [Fact]
        public async Task SqlServer_TrackedEntities_DoNotOverwriteExecuteUpdateAsyncOnSaveChanges()
        {
            var (prodId, _) = await SeedTwoProductsAsync(stock1: 8, stock2: 0);
            int orderId;

            await using (var setupDb = CreateDbContext())
            {
                var oh = new OrderHeader
                {
                    ApplicationUserId = "sql-buyer-1",
                    OrderTotal = 50,
                    OrderStatus = SD.StatusPending,
                    PaymentStatus = SD.PaymentStatusPending,
                    Name = "Buyer",
                    PhoneNumber = "123",
                    StreetAddress = "St",
                    Country = "US",
                    PostalCode = "10001"
                };
                setupDb.OrderHeaders.Add(oh);
                await setupDb.SaveChangesAsync();
                orderId = oh.Id;
            }

            await using (var db = CreateDbContext())
            {
                // Track both entities in the same DbContext before ExecuteUpdateAsync
                var trackedStock = await db.Stocks.FirstAsync(s => s.Product_Id == prodId && s.Size == "M");
                var trackedOrder = await db.OrderHeaders.FirstAsync(o => o.Id == orderId);
                Assert.Equal(8, trackedStock.Quantity);
                Assert.Equal(SD.StatusPending, trackedOrder.OrderStatus);

                var stockRepo = new StockRepository(db, NullLogger<Repository<Stock>>.Instance);
                var orderRepo = new OrderRepository(db, NullLogger<Repository<OrderHeader>>.Instance);

                Assert.True(await stockRepo.TryDeductStockAsync(prodId, "M", 3));
                Assert.True(await orderRepo.TryTransitionOrderStatusAsync(orderId, SD.StatusPending, SD.StatusApproved, SD.PaymentStatusApproved));

                // Subsequent SaveChangesAsync must NOT overwrite the atomic updates with stale tracked values
                await db.SaveChangesAsync();
            }

            await using var verifyDb = CreateDbContext();
            var finalStock = await verifyDb.Stocks.SingleAsync(s => s.Product_Id == prodId && s.Size == "M");
            var finalOrder = await verifyDb.OrderHeaders.SingleAsync(o => o.Id == orderId);
            Assert.Equal(5, finalStock.Quantity);
            Assert.Equal(SD.StatusApproved, finalOrder.OrderStatus);
        }
    }
}
