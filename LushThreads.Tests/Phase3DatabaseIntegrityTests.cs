using LushThreads.Application.Interfaces;
using LushThreads.Application.ServiceInterfaces;
using LushThreads.Application.Services;
using LushThreads.Domain.Constants;
using LushThreads.Domain.Entites;
using LushThreads.Infrastructure.Data;
using LushThreads.Infrastructure.Persistence;
using LushThreads.Infrastructure.Persistence.Repository;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace LushThreads.Tests
{
    /// <summary>
    /// Verifies Phase 3 SQL Server schema constraints, unique indexes, DeleteBehavior.Restrict,
    /// decimal(18,2) precision, and non-destructive upgrade compatibility from pre-Phase-3 migrations.
    /// </summary>
    public class Phase3DatabaseIntegrityTests : IAsyncLifetime
    {
        private readonly string _databaseName = $"LushThreads_Phase3Db_{Guid.NewGuid():N}";
        private string ConnectionString =>
            $"Server=(localdb)\\MSSQLLocalDB;Database={_databaseName};Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True";

        public async Task InitializeAsync()
        {
            await using var db = CreateDbContext();
            await db.Database.MigrateAsync();

            db.Users.Add(new ApplicationUser
            {
                Id = "p3-user-1",
                UserName = "p3@test.local",
                NormalizedUserName = "P3@TEST.LOCAL",
                Email = "p3@test.local",
                NormalizedEmail = "P3@TEST.LOCAL",
                Name = "Phase 3 User",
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

        [Fact]
        public async Task SqlServer_CheckConstraints_RejectNegativeStockAndNonPositiveCartQuantity()
        {
            await using var db = CreateDbContext();

            db.Stocks.Add(new Stock { Product_Id = 1, Size = "S", Quantity = -1 });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            db.ChangeTracker.Clear();

            db.CartItems.Add(new CartItem { UserId = "p3-user-1", ProductId = 1, Size = "S", Quantity = 0 });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        [Fact]
        public async Task SqlServer_UniqueIndexes_RejectDuplicateStockSize_CartSku_AndSessionId()
        {
            await using var db = CreateDbContext();

            db.Stocks.Add(new Stock { Product_Id = 1, Size = "XL", Quantity = 5 });
            await db.SaveChangesAsync();

            db.Stocks.Add(new Stock { Product_Id = 1, Size = "XL", Quantity = 3 });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            db.ChangeTracker.Clear();

            db.CartItems.Add(new CartItem { UserId = "p3-user-1", ProductId = 1, Size = "XL", Quantity = 1 });
            await db.SaveChangesAsync();

            db.CartItems.Add(new CartItem { UserId = "p3-user-1", ProductId = 1, Size = "XL", Quantity = 2 });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            db.ChangeTracker.Clear();

            // Two COD orders with null SessionId are allowed
            db.OrderHeaders.Add(new OrderHeader
            {
                ApplicationUserId = "p3-user-1",
                OrderTotal = 50m,
                SessionId = null,
                Name = "A", PhoneNumber = "1", StreetAddress = "S", Country = "US", PostalCode = "1"
            });
            db.OrderHeaders.Add(new OrderHeader
            {
                ApplicationUserId = "p3-user-1",
                OrderTotal = 60m,
                SessionId = null,
                Name = "B", PhoneNumber = "1", StreetAddress = "S", Country = "US", PostalCode = "1"
            });
            await db.SaveChangesAsync();

            // Duplicate non-null SessionId is rejected
            db.OrderHeaders.Add(new OrderHeader
            {
                ApplicationUserId = "p3-user-1",
                OrderTotal = 70m,
                SessionId = "cs_unique_1",
                Name = "C", PhoneNumber = "1", StreetAddress = "S", Country = "US", PostalCode = "1"
            });
            await db.SaveChangesAsync();

            db.OrderHeaders.Add(new OrderHeader
            {
                ApplicationUserId = "p3-user-1",
                OrderTotal = 80m,
                SessionId = "cs_unique_1",
                Name = "D", PhoneNumber = "1", StreetAddress = "S", Country = "US", PostalCode = "1"
            });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        [Fact]
        public async Task SqlServer_DeleteBehaviorRestrict_ProtectsHistoricalOrderData()
        {
            await using var db = CreateDbContext();
            var product = new Product
            {
                Product_Name = "Restrict Test",
                Product_Description = "Desc",
                Product_Price = 42.50m,
                Product_Color = "Black",
                imgUrl = "/img/r.png",
                Category_Id = 1,
                brand_Id = 1
            };
            db.Products.Add(product);
            await db.SaveChangesAsync();

            var order = new OrderHeader
            {
                ApplicationUserId = "p3-user-1",
                OrderTotal = 42.50m,
                Subtotal = 42.50m,
                ShippingFee = 0m,
                Tax = 0m,
                OrderStatus = SD.StatusApproved,
                Name = "P3", PhoneNumber = "1", StreetAddress = "S", Country = "US", PostalCode = "1"
            };
            db.OrderHeaders.Add(order);
            await db.SaveChangesAsync();

            db.OrderDetails.Add(new OrderDetail
            {
                OrderHeaderId = order.Id,
                ProductId = product.Product_Id,
                Count = 1,
                Size = "M",
                price = 42.50m
            });
            await db.SaveChangesAsync();

            // Attempting to delete referenced product or user from a fresh DbContext must fail at SQL Server (Restrict)
            await using (var deleteDb = CreateDbContext())
            {
                deleteDb.Products.Remove(new Product { Product_Id = product.Product_Id });
                await Assert.ThrowsAsync<DbUpdateException>(() => deleteDb.SaveChangesAsync());
            }

            await using (var deleteUserDb = CreateDbContext())
            {
                var user = await deleteUserDb.Users.SingleAsync(u => u.Id == "p3-user-1");
                deleteUserDb.Users.Remove(user);
                await Assert.ThrowsAsync<DbUpdateException>(() => deleteUserDb.SaveChangesAsync());
            }
        }

        [Fact]
        public async Task SqlServer_UpgradeFromPrePhase3Migration_PreservesExistingFinancialRecords()
        {
            var upgradeDbName = $"LushThreads_Upgrade_{Guid.NewGuid():N}";
            var upgradeConn = $"Server=(localdb)\\MSSQLLocalDB;Database={upgradeDbName};Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True";
            var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(upgradeConn).Options;

            try
            {
                await using (var db = new ApplicationDbContext(options))
                {
                    // Migrate ONLY up to Phase 1/2 baseline (before Phase 3 migration)
                    var migrator = db.GetService<IMigrator>();
                    await migrator.MigrateAsync("20261129122113_Add_OtpVerifications_Table");

                    // Insert representative pre-Phase-3 data (user via EF + order with float columns via SQL)
                    db.Users.Add(new ApplicationUser
                    {
                        Id = "upg-u1",
                        UserName = "upg@test.local",
                        NormalizedUserName = "UPG@TEST.LOCAL",
                        Email = "upg@test.local",
                        NormalizedEmail = "UPG@TEST.LOCAL",
                        Name = "Upgrade User",
                        EmailConfirmed = true,
                        SecurityStamp = Guid.NewGuid().ToString()
                    });
                    await db.SaveChangesAsync();

                    await db.Database.ExecuteSqlRawAsync(@"
                        INSERT INTO OrderHeaders (ApplicationUserId, OrderDate, ShippingDate, OrderTotal, Subtotal, ShippingFee, Tax, OrderStatus, PaymentStatus, PaymentDate, PaymentDueDate, PhoneNumber, StreetAddress, Country, PostalCode, Name)
                        VALUES ('upg-u1', '2026-11-01', '2026-11-04', 118.45, 100.42, 10.00, 8.03, 'Approved', 'Approved', '2026-11-01', '2026-11-08', '555', '123 St', 'US', '10001', 'Upgrade User');
                    ");
                }

                // Upgrade to latest Phase 3 migration
                await using (var upgradedDb = new ApplicationDbContext(options))
                {
                    await upgradedDb.Database.MigrateAsync();

                    var order = await upgradedDb.OrderHeaders.AsNoTracking().SingleAsync(o => o.ApplicationUserId == "upg-u1");
                    Assert.Equal(118.45m, order.OrderTotal);
                    Assert.Equal(100.42m, order.Subtotal);
                    Assert.Equal(10.00m, order.ShippingFee);
                    Assert.Equal(8.03m, order.Tax);
                }
            }
            finally
            {
                await using var cleanupDb = new ApplicationDbContext(options);
                await cleanupDb.Database.EnsureDeletedAsync();
            }
        }

        [Fact]
        public async Task SqlServer_ConcurrentCartAdditions_HandleUniqueIndexGracefully()
        {
            int prodId;
            await using (var setupDb = CreateDbContext())
            {
                var p = new Product
                {
                    Product_Name = "Concurrent Cart Prod",
                    Product_Description = "Desc",
                    Product_Price = 20m,
                    Product_Color = "Black",
                    imgUrl = "/img/c.png",
                    Category_Id = 1,
                    brand_Id = 1
                };
                setupDb.Products.Add(p);
                await setupDb.SaveChangesAsync();
                setupDb.Stocks.Add(new Stock { Product_Id = p.Product_Id, Size = "M", Quantity = 10 });
                await setupDb.SaveChangesAsync();
                prodId = p.Product_Id;
            }

            var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(async _ =>
            {
                await using var db = CreateDbContext();
                var svc = new CartService(
                    new CartItemRepository(db, NullLogger<Repository<CartItem>>.Instance),
                    new ProductRepository(db, NullLogger<Repository<Product>>.Instance),
                    new OrderRepository(db, NullLogger<Repository<OrderHeader>>.Instance),
                    new OrderDetailRepository(db, NullLogger<Repository<OrderDetail>>.Instance),
                    new StockRepository(db, NullLogger<Repository<Stock>>.Instance),
                    new PaymentMethodRepository(db, NullLogger<Repository<PaymentMethod>>.Instance),
                    new Mock<IStripePaymentGateway>().Object,
                    new AppTransactionManager(db),
                    NullLogger<CartService>.Instance);
                return await svc.AddToCartAsync("p3-user-1", prodId, 1, "M");
            }));

            Assert.All(results, r => Assert.True(r.success));

            await using var verifyDb = CreateDbContext();
            var cartItems = await verifyDb.CartItems.Where(c => c.UserId == "p3-user-1" && c.ProductId == prodId).ToListAsync();
            Assert.Single(cartItems);
            Assert.InRange(cartItems[0].Quantity, 1, 5);
        }

        [Fact]
        public async Task ProductService_And_UserService_BlockDeletionWithOrderHistory_PreservingStocksAndDevices()
        {
            await using var db = CreateDbContext();
            var product = new Product
            {
                Product_Name = "Protected Prod",
                Product_Description = "Desc",
                Product_Price = 30m,
                Product_Color = "Red",
                imgUrl = "/img/p.png",
                Category_Id = 1,
                brand_Id = 1
            };
            db.Products.Add(product);
            await db.SaveChangesAsync();
            db.Stocks.Add(new Stock { Product_Id = product.Product_Id, Size = "S", Quantity = 4 });
            db.UserDevices.Add(new UserDevice { UserId = "p3-user-1", DeviceToken = "tok-1", DeviceName = "PC" });

            var order = new OrderHeader
            {
                ApplicationUserId = "p3-user-1",
                OrderTotal = 30m,
                Name = "P3", PhoneNumber = "1", StreetAddress = "S", Country = "US", PostalCode = "1"
            };
            db.OrderHeaders.Add(order);
            await db.SaveChangesAsync();
            db.OrderDetails.Add(new OrderDetail { OrderHeaderId = order.Id, ProductId = product.Product_Id, Count = 1, Size = "S", price = 30m });
            await db.SaveChangesAsync();

            var prodSvc = new ProductService(
                new ProductRepository(db, NullLogger<Repository<Product>>.Instance),
                new BrandRepository(db, NullLogger<Repository<Brand>>.Instance),
                new CategoryRepository(db, NullLogger<Repository<Category>>.Instance),
                new StockRepository(db, NullLogger<Repository<Stock>>.Instance),
                new Mock<IProductImageStorage>().Object,
                new Mock<IAdminActivityService>().Object,
                NullLogger<ProductService>.Instance,
                new OrderDetailRepository(db, NullLogger<Repository<OrderDetail>>.Instance));

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                prodSvc.DeleteProductAsync(product.Product_Id, "admin-1", "127.0.0.1"));
            Assert.True(await db.Stocks.AnyAsync(s => s.Product_Id == product.Product_Id));

            var userMgr = TestHelpers.CreateUserManagerMock();
            userMgr.Setup(m => m.FindByIdAsync("p3-user-1")).ReturnsAsync(new ApplicationUser { Id = "p3-user-1", Email = "p3@test.local" });
            var userSvc = new UserService(
                userMgr.Object,
                TestHelpers.CreateRoleManagerMock().Object,
                new Mock<IRoleRepository>().Object,
                new UserDeviceRepository(db, NullLogger<Repository<UserDevice>>.Instance),
                new Mock<IAdminActivityService>().Object,
                NullLogger<UserService>.Instance,
                new OrderRepository(db, NullLogger<Repository<OrderHeader>>.Instance));

            Assert.False(await userSvc.DeleteUserAsync("p3-user-1", "admin-1", "127.0.0.1"));
            Assert.True(await db.UserDevices.AnyAsync(d => d.UserId == "p3-user-1"));
        }
    }
}
