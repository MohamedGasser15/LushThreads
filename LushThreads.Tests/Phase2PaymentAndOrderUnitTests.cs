using LushThreads.Application.Helpers;
using LushThreads.Application.Interfaces;
using LushThreads.Application.ServiceInterfaces;
using LushThreads.Application.Services;
using LushThreads.Application.ViewModels.Cart;
using LushThreads.Domain.Constants;
using LushThreads.Domain.Entites;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System.Linq.Expressions;

namespace LushThreads.Tests
{
    public class Phase2PaymentAndOrderUnitTests
    {
        private static IAppTransactionManager NoOpTxManager()
        {
            var mock = new Mock<IAppTransactionManager>();
            mock.Setup(m => m.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task>>(), It.IsAny<CancellationToken>()))
                .Returns<Func<CancellationToken, Task>, CancellationToken>((fn, ct) => fn(ct));
            mock.Setup(m => m.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<OrderHeader>>>(), It.IsAny<CancellationToken>()))
                .Returns<Func<CancellationToken, Task<OrderHeader>>, CancellationToken>((fn, ct) => fn(ct));
            return mock.Object;
        }

        private static CartService CreateCartService(
            Mock<ICartItemRepository>? cartRepo = null,
            Mock<IProductRepository>? prodRepo = null,
            Mock<IOrderRepository>? orderRepo = null,
            Mock<IOrderDetailRepository>? detailRepo = null,
            Mock<IStockRepository>? stockRepo = null,
            Mock<IPaymentMethodRepository>? pmRepo = null,
            Mock<IStripePaymentGateway>? stripe = null)
        {
            return new CartService(
                (cartRepo ?? new Mock<ICartItemRepository>()).Object,
                (prodRepo ?? new Mock<IProductRepository>()).Object,
                (orderRepo ?? new Mock<IOrderRepository>()).Object,
                (detailRepo ?? new Mock<IOrderDetailRepository>()).Object,
                (stockRepo ?? new Mock<IStockRepository>()).Object,
                (pmRepo ?? new Mock<IPaymentMethodRepository>()).Object,
                (stripe ?? new Mock<IStripePaymentGateway>()).Object,
                NoOpTxManager(),
                NullLogger<CartService>.Instance);
        }

        [Theory]
        [InlineData(100.00, 1, 100.00, 10.00, 8.00, 118.00)]  // Exactly at threshold -> still pays $10 shipping
        [InlineData(100.01, 1, 100.01, 0.00, 8.00, 108.01)]   // Just above threshold -> free shipping
        [InlineData(33.33, 1, 33.33, 10.00, 2.67, 46.00)]     // MidpointRounding.AwayFromZero on tax (2.6664 -> 2.67)
        [InlineData(12.50, 2, 25.00, 10.00, 2.00, 37.00)]
        public void OrderPricingCalculator_BoundariesAndRounding_AreExact(
            decimal unitPrice, int qty, decimal expectedSub, decimal expectedShip, decimal expectedTax, decimal expectedTotal)
        {
            var items = new List<CartItem>
            {
                new()
                {
                    Quantity = qty,
                    Product = new Product { Product_Price = unitPrice }
                }
            };

            var totals = OrderPricingCalculator.Calculate(items);

            Assert.Equal(expectedSub, totals.Subtotal);
            Assert.Equal(expectedShip, totals.ShippingFee);
            Assert.Equal(expectedTax, totals.Tax);
            Assert.Equal(expectedTotal, totals.Total);
            Assert.Equal((long)(expectedTotal * 100m), OrderPricingCalculator.ToMinorUnits(totals.Total));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        [InlineData(-50)]
        [InlineData(1001)]
        public async Task AddToCart_RejectsZeroNegativeAndExcessiveQuantities(int badQty)
        {
            var sut = CreateCartService();
            var result = await sut.AddToCartAsync("u-1", 1, badQty, "M");
            Assert.False(result.success);
        }

        [Fact]
        public async Task AddToCart_RejectsCumulativeQuantityExceedingStock_AndOverflow()
        {
            var prodRepo = new Mock<IProductRepository>();
            prodRepo.Setup(r => r.GetAsync(It.IsAny<Expression<Func<Product, bool>>>(), "Stocks", false, default))
                .ReturnsAsync(new Product
                {
                    Product_Id = 1,
                    Stocks = new List<Stock> { new() { Product_Id = 1, Size = "M", Quantity = 3 } }
                });

            var cartRepo = new Mock<ICartItemRepository>();
            cartRepo.Setup(r => r.GetAsync(It.IsAny<Expression<Func<CartItem, bool>>>(), null, false, default))
                .ReturnsAsync(new CartItem { Id = 10, ProductId = 1, UserId = "u-1", Size = "M", Quantity = 2 });

            var sut = CreateCartService(cartRepo: cartRepo, prodRepo: prodRepo);

            var overStock = await sut.AddToCartAsync("u-1", 1, 2, "M"); // 2 + 2 > 3
            Assert.False(overStock.success);

            var overflow = await sut.AddToCartAsync("u-1", 1, int.MaxValue, "M");
            Assert.False(overflow.success);
        }

        [Fact]
        public async Task ConfirmOrder_RejectsCrossOrderSessionReuse_CurrencyAndAmountMismatch()
        {
            var orderRepo = new Mock<IOrderRepository>();
            orderRepo.Setup(r => r.GetAsync(It.IsAny<Expression<Func<OrderHeader, bool>>>(), null, false, default))
                .ReturnsAsync(new OrderHeader
                {
                    Id = 20,
                    ApplicationUserId = "u-1",
                    OrderStatus = SD.StatusPending,
                    PaymentStatus = SD.PaymentStatusPending,
                    SessionId = "cs_order_20",
                    OrderTotal = 118.00m
                });

            var detailRepo = new Mock<IOrderDetailRepository>();
            detailRepo.Setup(r => r.GetAllAsync(It.IsAny<Expression<Func<OrderDetail, bool>>>(), "Product", false, null, null, null, default))
                .ReturnsAsync(new List<OrderDetail>());

            var stripe = new Mock<IStripePaymentGateway>();
            var sut = CreateCartService(orderRepo: orderRepo, detailRepo: detailRepo, stripe: stripe);

            // Cross-order session_id
            var crossOrder = await sut.ConfirmOrderAsync(20, "cs_order_19_attacker", "u-1");
            Assert.False(crossOrder.success);

            // Currency mismatch
            stripe.Setup(s => s.GetCheckoutSessionAsync("cs_order_20", default))
                .ReturnsAsync(new PaymentSessionDetails("cs_order_20", "paid", "eur", 11800, "pi_1", "cus_1", new Dictionary<string, string>()));
            var badCurrency = await sut.ConfirmOrderAsync(20, "cs_order_20", "u-1");
            Assert.False(badCurrency.success);

            // Amount mismatch
            stripe.Setup(s => s.GetCheckoutSessionAsync("cs_order_20", default))
                .ReturnsAsync(new PaymentSessionDetails("cs_order_20", "paid", "usd", 100, "pi_1", "cus_1", new Dictionary<string, string>()));
            var badAmount = await sut.ConfirmOrderAsync(20, "cs_order_20", "u-1");
            Assert.False(badAmount.success);
        }

        [Theory]
        [InlineData("Approved")]
        [InlineData("Processing")]
        [InlineData("Shipped")]
        [InlineData("Delivered")]
        public async Task ConfirmOrder_IsIdempotent_AfterProgressingToLaterStatuses(string currentOrderStatus)
        {
            var orderRepo = new Mock<IOrderRepository>();
            orderRepo.Setup(r => r.GetAsync(It.IsAny<Expression<Func<OrderHeader, bool>>>(), null, false, default))
                .ReturnsAsync(new OrderHeader
                {
                    Id = 25,
                    ApplicationUserId = "u-1",
                    OrderStatus = currentOrderStatus,
                    PaymentStatus = SD.PaymentStatusApproved,
                    SessionId = "cs_25"
                });

            var detailRepo = new Mock<IOrderDetailRepository>();
            detailRepo.Setup(r => r.GetAllAsync(It.IsAny<Expression<Func<OrderDetail, bool>>>(), "Product", false, null, null, null, default))
                .ReturnsAsync(new List<OrderDetail> { new() { ProductId = 1, Size = "M", Count = 1 } });

            var stripe = new Mock<IStripePaymentGateway>();
            var stockRepo = new Mock<IStockRepository>();
            var sut = CreateCartService(orderRepo: orderRepo, detailRepo: detailRepo, stockRepo: stockRepo, stripe: stripe);

            var res = await sut.ConfirmOrderAsync(25, "cs_25", "u-1");

            Assert.True(res.success);
            stripe.Verify(s => s.GetCheckoutSessionAsync(It.IsAny<string>(), default), Times.Never);
            stockRepo.Verify(s => s.TryDeductStockAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<int>(), default), Times.Never);
        }

        [Fact]
        public async Task ConfirmOrder_AcceptsHistoricalSessionWithoutMetadata_WhenSessionIdMatchesOrder()
        {
            var orderRepo = new Mock<IOrderRepository>();
            orderRepo.Setup(r => r.GetAsync(It.IsAny<Expression<Func<OrderHeader, bool>>>(), null, false, default))
                .ReturnsAsync(new OrderHeader
                {
                    Id = 30,
                    ApplicationUserId = "u-1",
                    OrderStatus = SD.StatusPending,
                    PaymentStatus = SD.PaymentStatusPending,
                    SessionId = "cs_legacy_30",
                    OrderTotal = 50.00m,
                    OrderDate = new DateTime(2025, 1, 1)
                });
            orderRepo.Setup(r => r.TryTransitionOrderStatusAsync(30, SD.StatusPending, SD.StatusApproved, SD.PaymentStatusApproved, It.IsAny<DateTime?>(), null, "cs_legacy_30", "pi_30", default))
                .ReturnsAsync(true);

            var detailRepo = new Mock<IOrderDetailRepository>();
            detailRepo.Setup(r => r.GetAllAsync(It.IsAny<Expression<Func<OrderDetail, bool>>>(), "Product", false, null, null, null, default))
                .ReturnsAsync(new List<OrderDetail> { new() { ProductId = 1, Size = "M", Count = 1 } });

            var stockRepo = new Mock<IStockRepository>();
            stockRepo.Setup(s => s.TryDeductStockAsync(1, "M", 1, default)).ReturnsAsync(true);

            var cartRepo = new Mock<ICartItemRepository>();
            cartRepo.Setup(c => c.GetAllAsync(It.IsAny<Expression<Func<CartItem, bool>>>(), null, false, null, null, null, default))
                .ReturnsAsync(new List<CartItem>());

            var stripe = new Mock<IStripePaymentGateway>();
            stripe.Setup(s => s.GetCheckoutSessionAsync("cs_legacy_30", default))
                .ReturnsAsync(new PaymentSessionDetails("cs_legacy_30", "paid", "usd", 5000, "pi_30", null, new Dictionary<string, string>()));

            var sut = CreateCartService(cartRepo: cartRepo, orderRepo: orderRepo, detailRepo: detailRepo, stockRepo: stockRepo, stripe: stripe);
            var res = await sut.ConfirmOrderAsync(30, "cs_legacy_30", "u-1");

            Assert.True(res.success);
        }

        [Fact]
        public async Task ConfirmOrder_PreservesNewCartItemsAddedDuringActiveCheckout()
        {
            var orderRepo = new Mock<IOrderRepository>();
            orderRepo.Setup(r => r.GetAsync(It.IsAny<Expression<Func<OrderHeader, bool>>>(), null, false, default))
                .ReturnsAsync(new OrderHeader
                {
                    Id = 31,
                    ApplicationUserId = "u-1",
                    OrderStatus = SD.StatusPending,
                    PaymentStatus = SD.PaymentStatusPending,
                    SessionId = "cs_31",
                    OrderTotal = 50.00m
                });
            orderRepo.Setup(r => r.TryTransitionOrderStatusAsync(31, SD.StatusPending, SD.StatusApproved, SD.PaymentStatusApproved, It.IsAny<DateTime?>(), null, "cs_31", "pi_31", default))
                .ReturnsAsync(true);

            var detailRepo = new Mock<IOrderDetailRepository>();
            detailRepo.Setup(r => r.GetAllAsync(It.IsAny<Expression<Func<OrderDetail, bool>>>(), "Product", false, null, null, null, default))
                .ReturnsAsync(new List<OrderDetail> { new() { ProductId = 1, Size = "M", Count = 1 } });

            var stockRepo = new Mock<IStockRepository>();
            stockRepo.Setup(s => s.TryDeductStockAsync(1, "M", 1, default)).ReturnsAsync(true);

            var checkedOutItem = new CartItem { Id = 1, UserId = "u-1", ProductId = 1, Size = "M", Quantity = 3 }; // User added 2 more during checkout!
            var brandNewItem = new CartItem { Id = 2, UserId = "u-1", ProductId = 2, Size = "L", Quantity = 1 };

            var cartRepo = new Mock<ICartItemRepository>();
            cartRepo.Setup(c => c.GetAllAsync(It.IsAny<Expression<Func<CartItem, bool>>>(), null, false, null, null, null, default))
                .ReturnsAsync(new List<CartItem> { checkedOutItem, brandNewItem });

            var stripe = new Mock<IStripePaymentGateway>();
            stripe.Setup(s => s.GetCheckoutSessionAsync("cs_31", default))
                .ReturnsAsync(new PaymentSessionDetails("cs_31", "paid", "usd", 5000, "pi_31", null,
                    new Dictionary<string, string> { ["orderId"] = "31", ["userId"] = "u-1" }));

            var sut = CreateCartService(cartRepo: cartRepo, orderRepo: orderRepo, detailRepo: detailRepo, stockRepo: stockRepo, stripe: stripe);
            var res = await sut.ConfirmOrderAsync(31, "cs_31", "u-1");

            Assert.True(res.success);
            Assert.Equal(2, checkedOutItem.Quantity); // Decremented by 1, 2 preserved
            cartRepo.Verify(c => c.UpdateAsync(checkedOutItem, default), Times.Once);
            cartRepo.Verify(c => c.DeleteAsync(brandNewItem, default), Times.Never);
        }

        [Fact]
        public async Task ProcessOrder_HandlesStripeSessionCreatedWhenLocalPersistenceFails()
        {
            var cartRepo = new Mock<ICartItemRepository>();
            cartRepo.Setup(c => c.GetAllAsync(It.IsAny<Expression<Func<CartItem, bool>>>(), "Product,Product.Stocks", false, null, null, null, default))
                .ReturnsAsync(new List<CartItem>
                {
                    new()
                    {
                        Id = 1,
                        ProductId = 1,
                        UserId = "u-1",
                        Size = "M",
                        Quantity = 1,
                        Product = new Product
                        {
                            Product_Id = 1,
                            Product_Name = "Tee",
                            Product_Price = 50m,
                            Stocks = new List<Stock> { new() { Product_Id = 1, Size = "M", Quantity = 5 } }
                        }
                    }
                });

            var orderRepo = new Mock<IOrderRepository>();
            orderRepo.Setup(o => o.CreateAsync(It.IsAny<OrderHeader>(), default))
                .Callback<OrderHeader, CancellationToken>((oh, _) => oh.Id = 99)
                .Returns(Task.CompletedTask);
            orderRepo.Setup(o => o.UpdateAsync(It.IsAny<OrderHeader>(), default))
                .ThrowsAsync(new InvalidOperationException("DB write failed"));

            var stripe = new Mock<IStripePaymentGateway>();
            stripe.Setup(s => s.CreateCheckoutSessionAsync(It.IsAny<PaymentSessionCreateRequest>(), default))
                .ReturnsAsync(new PaymentSessionResult("cs_99", "pi_99", "https://checkout.stripe.test/99"));

            var sut = CreateCartService(cartRepo: cartRepo, orderRepo: orderRepo, stripe: stripe);
            var vm = new CartViewModel
            {
                OrderHeader = new OrderHeader
                {
                    Name = "Test",
                    PhoneNumber = "123",
                    StreetAddress = "St",
                    Country = "US",
                    PostalCode = "12345"
                }
            };

            var result = await sut.ProcessOrderAsync("u-1", vm, "credit", "https://localhost");

            Assert.False(result.success);
            orderRepo.Verify(o => o.TryTransitionOrderStatusAsync(
                99, SD.StatusPending, SD.StatusCancelled, SD.PaymentStatusPaymentReviewRequired,
                null, null, null, null, default), Times.Once);
        }

        [Fact]
        public async Task OrderService_RejectsUnpaidCreditOrderApproval_AndAllowsProcessingTransitions()
        {
            var orderRepo = new Mock<IOrderRepository>();
            orderRepo.Setup(o => o.GetOrderWithUserAsync(10)).ReturnsAsync(new OrderHeader
            {
                Id = 10,
                OrderStatus = SD.StatusPending,
                PaymentStatus = SD.PaymentStatusPending,
                SessionId = "cs_unpaid_10"
            });

            var sut = new OrderService(
                orderRepo.Object,
                new Mock<IOrderDetailRepository>().Object,
                new Mock<IStockRepository>().Object,
                new Mock<IStripePaymentGateway>().Object,
                NoOpTxManager(),
                new Mock<IAdminActivityService>().Object,
                new Mock<IEmailSender>().Object,
                new Mock<IEmailTemplateService>().Object,
                TestHelpers.CreateUserManagerMock().Object,
                NullLogger<OrderService>.Instance);

            await Assert.ThrowsAsync<InvalidOperationException>(() => sut.ApproveOrderAsync(10, "admin-1", "127.0.0.1"));

            Assert.True(OrderStatusTransitions.CanStartProcessing(SD.StatusApproved));
            Assert.True(OrderStatusTransitions.CanShip(SD.StatusInProcess));
            Assert.True(OrderStatusTransitions.CanCancel(SD.StatusInProcess));
            Assert.True(OrderStatusTransitions.WasStockDeducted(SD.StatusInProcess));
            Assert.False(OrderStatusTransitions.CanApprove(SD.StatusApproved));
            Assert.False(OrderStatusTransitions.CanCancel(SD.StatusShipped));
            Assert.False(OrderStatusTransitions.CanCancel(SD.StatusDelivered));
        }

        [Fact]
        public async Task OrderService_RefundFailure_AllowsSafeRetryWithoutDuplicateRefund()
        {
            var order = new OrderHeader
            {
                Id = 44,
                OrderStatus = SD.StatusApproved,
                PaymentStatus = SD.PaymentStatusApproved,
                PaymentIntentId = "pi_44"
            };

            var orderRepo = new Mock<IOrderRepository>();
            orderRepo.Setup(o => o.GetOrderWithUserAsync(44)).ReturnsAsync(order);
            orderRepo.Setup(o => o.GetOrderDetailsAsync(44)).ReturnsAsync(new List<OrderDetail>
            {
                new() { ProductId = 1, Size = "M", Count = 2 }
            });
            orderRepo.Setup(o => o.TryTransitionPaymentStatusAsync(44, SD.PaymentStatusApproved, SD.PaymentStatusRefundPending, null, default))
                .Callback(() => order.PaymentStatus = SD.PaymentStatusRefundPending)
                .ReturnsAsync(true);
            orderRepo.Setup(o => o.TryTransitionPaymentStatusAsync(44, SD.PaymentStatusRefundPending, SD.PaymentStatusRefundFailed, null, default))
                .Callback(() => order.PaymentStatus = SD.PaymentStatusRefundFailed)
                .ReturnsAsync(true);
            orderRepo.Setup(o => o.TryTransitionPaymentStatusAsync(44, SD.PaymentStatusRefundFailed, SD.PaymentStatusRefundPending, null, default))
                .Callback(() => order.PaymentStatus = SD.PaymentStatusRefundPending)
                .ReturnsAsync(true);
            orderRepo.Setup(o => o.TryTransitionOrderStatusAsync(44, SD.StatusApproved, SD.StatusCancelled, SD.PaymentStatusRefunded, null, null, null, null, default))
                .ReturnsAsync(true);

            var stockRepo = new Mock<IStockRepository>();
            stockRepo.Setup(s => s.RestoreStockAsync(1, "M", 2, default)).ReturnsAsync(true);

            var stripe = new Mock<IStripePaymentGateway>();
            stripe.SetupSequence(s => s.CreateRefundAsync("pi_44", "refund-order-44-pi_44", "requested_by_customer", default))
                .ReturnsAsync(new PaymentRefundResult(false, false, null, "failed", "Transient Stripe error"))
                .ReturnsAsync(new PaymentRefundResult(true, false, "re_44", "succeeded", null));

            var sut = new OrderService(
                orderRepo.Object,
                new Mock<IOrderDetailRepository>().Object,
                stockRepo.Object,
                stripe.Object,
                NoOpTxManager(),
                new Mock<IAdminActivityService>().Object,
                new Mock<IEmailSender>().Object,
                new Mock<IEmailTemplateService>().Object,
                TestHelpers.CreateUserManagerMock().Object,
                NullLogger<OrderService>.Instance);

            // First attempt fails on Stripe refund -> status is RefundFailed, stock NOT restored yet
            await Assert.ThrowsAsync<InvalidOperationException>(() => sut.CancelOrderAsync(44, "admin-1", "127.0.0.1"));
            Assert.Equal(SD.PaymentStatusRefundFailed, order.PaymentStatus);
            stockRepo.Verify(s => s.RestoreStockAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<int>(), default), Times.Never);

            // Safe retry succeeds with same idempotency key and restores stock once
            await sut.CancelOrderAsync(44, "admin-1", "127.0.0.1");
            Assert.Equal(SD.StatusCancelled, order.OrderStatus);
            Assert.Equal(SD.PaymentStatusRefunded, order.PaymentStatus);
            stockRepo.Verify(s => s.RestoreStockAsync(1, "M", 2, default), Times.Once);
        }

        [Fact]
        public async Task ConfirmOrder_RejectsMissingMetadataOnNewlyCreatedOrder()
        {
            var orderRepo = new Mock<IOrderRepository>();
            orderRepo.Setup(r => r.GetAsync(It.IsAny<Expression<Func<OrderHeader, bool>>>(), null, false, default))
                .ReturnsAsync(new OrderHeader
                {
                    Id = 60,
                    ApplicationUserId = "u-1",
                    OrderStatus = SD.StatusPending,
                    PaymentStatus = SD.PaymentStatusPending,
                    SessionId = "cs_new_60",
                    OrderTotal = 50.00m,
                    OrderDate = DateTime.Now
                });

            var detailRepo = new Mock<IOrderDetailRepository>();
            detailRepo.Setup(r => r.GetAllAsync(It.IsAny<Expression<Func<OrderDetail, bool>>>(), "Product", false, null, null, null, default))
                .ReturnsAsync(new List<OrderDetail>());

            var stripe = new Mock<IStripePaymentGateway>();
            stripe.Setup(s => s.GetCheckoutSessionAsync("cs_new_60", default))
                .ReturnsAsync(new PaymentSessionDetails("cs_new_60", "paid", "usd", 5000, "pi_60", null, new Dictionary<string, string>()));

            var sut = CreateCartService(orderRepo: orderRepo, detailRepo: detailRepo, stripe: stripe);
            var res = await sut.ConfirmOrderAsync(60, "cs_new_60", "u-1");

            Assert.False(res.success);
        }

        [Fact]
        public async Task OrderService_CodApproval_PreservesDelayedPaymentStatus()
        {
            var order = new OrderHeader
            {
                Id = 70,
                OrderStatus = SD.StatusPending,
                PaymentStatus = SD.PaymentStatusDelayedPayment,
                SessionId = null
            };
            var orderRepo = new Mock<IOrderRepository>();
            orderRepo.Setup(o => o.GetOrderWithUserAsync(70)).ReturnsAsync(order);
            orderRepo.Setup(o => o.GetOrderDetailsWithProductAsync(70)).ReturnsAsync(new List<OrderDetail>());
            orderRepo.Setup(o => o.TryTransitionOrderStatusAsync(70, SD.StatusPending, SD.StatusApproved, SD.PaymentStatusDelayedPayment, null, null, null, null, default))
                .ReturnsAsync(true);

            var sut = new OrderService(
                orderRepo.Object,
                new Mock<IOrderDetailRepository>().Object,
                new Mock<IStockRepository>().Object,
                new Mock<IStripePaymentGateway>().Object,
                NoOpTxManager(),
                new Mock<IAdminActivityService>().Object,
                new Mock<IEmailSender>().Object,
                new Mock<IEmailTemplateService>().Object,
                TestHelpers.CreateUserManagerMock().Object,
                NullLogger<OrderService>.Instance);

            await sut.ApproveOrderAsync(70, "admin-1", "127.0.0.1");

            Assert.Equal(SD.StatusApproved, order.OrderStatus);
            Assert.Equal(SD.PaymentStatusDelayedPayment, order.PaymentStatus);
        }

        [Theory]
        [InlineData("RefundPending")]
        [InlineData("RefundFailed")]
        [InlineData("PaymentReviewRequired")]
        public async Task OrderService_RemoveOrder_BlocksPendingFailedOrReviewPayments(string paymentStatus)
        {
            var orderRepo = new Mock<IOrderRepository>();
            orderRepo.Setup(o => o.GetAsync(It.IsAny<Expression<Func<OrderHeader, bool>>>(), null, false, default))
                .ReturnsAsync(new OrderHeader
                {
                    Id = 71,
                    OrderStatus = SD.StatusCancelled,
                    PaymentStatus = paymentStatus
                });

            var sut = new OrderService(
                orderRepo.Object,
                new Mock<IOrderDetailRepository>().Object,
                new Mock<IStockRepository>().Object,
                new Mock<IStripePaymentGateway>().Object,
                NoOpTxManager(),
                new Mock<IAdminActivityService>().Object,
                new Mock<IEmailSender>().Object,
                new Mock<IEmailTemplateService>().Object,
                TestHelpers.CreateUserManagerMock().Object,
                NullLogger<OrderService>.Instance);

            await Assert.ThrowsAsync<InvalidOperationException>(() => sut.RemoveCanceledOrRefundedOrderAsync(71, "/Admin/Order"));
            orderRepo.Verify(o => o.DeleteAsync(It.IsAny<OrderHeader>(), default), Times.Never);
        }

        [Fact]
        public async Task OrderService_StripePendingRefund_IsNotMarkedRefunded_AndCanBeRecovered()
        {
            var order = new OrderHeader
            {
                Id = 72,
                OrderStatus = SD.StatusApproved,
                PaymentStatus = SD.PaymentStatusApproved,
                PaymentIntentId = "pi_72"
            };
            var orderRepo = new Mock<IOrderRepository>();
            orderRepo.Setup(o => o.GetOrderWithUserAsync(72)).ReturnsAsync(order);
            orderRepo.Setup(o => o.GetOrderDetailsAsync(72)).ReturnsAsync(new List<OrderDetail>
            {
                new() { ProductId = 1, Size = "M", Count = 1 }
            });
            orderRepo.Setup(o => o.TryTransitionPaymentStatusAsync(72, SD.PaymentStatusApproved, SD.PaymentStatusRefundPending, null, default))
                .Callback(() => order.PaymentStatus = SD.PaymentStatusRefundPending)
                .ReturnsAsync(true);
            orderRepo.Setup(o => o.TryTransitionOrderStatusAsync(72, SD.StatusApproved, SD.StatusCancelled, SD.PaymentStatusRefundPending, null, null, null, null, default))
                .ReturnsAsync(true);

            var stockRepo = new Mock<IStockRepository>();
            stockRepo.Setup(s => s.RestoreStockAsync(1, "M", 1, default)).ReturnsAsync(true);

            var stripe = new Mock<IStripePaymentGateway>();
            stripe.Setup(s => s.CreateRefundAsync("pi_72", "refund-order-72-pi_72", "requested_by_customer", default))
                .ReturnsAsync(new PaymentRefundResult(false, true, "re_72", "pending", null));

            var sut = new OrderService(
                orderRepo.Object,
                new Mock<IOrderDetailRepository>().Object,
                stockRepo.Object,
                stripe.Object,
                NoOpTxManager(),
                new Mock<IAdminActivityService>().Object,
                new Mock<IEmailSender>().Object,
                new Mock<IEmailTemplateService>().Object,
                TestHelpers.CreateUserManagerMock().Object,
                NullLogger<OrderService>.Instance);

            await sut.CancelOrderAsync(72, "admin-1", "127.0.0.1");

            Assert.Equal(SD.StatusCancelled, order.OrderStatus);
            Assert.Equal(SD.PaymentStatusRefundPending, order.PaymentStatus);
        }
    }
}
