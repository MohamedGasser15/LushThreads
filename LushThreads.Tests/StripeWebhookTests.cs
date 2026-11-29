using LushThreads.Application.Helpers;
using LushThreads.Application.Interfaces;
using LushThreads.Application.ServiceInterfaces;
using LushThreads.Application.Services;
using LushThreads.Domain.Constants;
using LushThreads.Domain.Entites;
using LushThreads.Infrastructure.Configurations;
using LushThreads.Infrastructure.Services;
using LushThreads.Web.Areas.Customer.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using System.Security.Cryptography;
using System.Text;

namespace LushThreads.Tests
{
    public class StripeWebhookTests
    {
        private const string TestWebhookSecret = "whsec_test_secret_value_for_unit_tests_only";

        private static string CreateStripeSignatureHeader(string payload, string secret, long? timestampOverride = null)
        {
            var timestamp = timestampOverride ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var signedPayload = $"{timestamp}.{payload}";
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
            var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(signedPayload));
            var signature = Convert.ToHexString(hash).ToLowerInvariant();
            return $"t={timestamp},v1={signature}";
        }

        private static string BuildCheckoutSessionCompletedJson(
            string eventId = "evt_test_1",
            string eventType = "checkout.session.completed",
            bool livemode = false,
            string sessionId = "cs_test_123",
            string paymentStatus = "paid",
            string currency = "usd",
            long amountTotal = 10000,
            string paymentIntentId = "pi_test_123",
            string orderId = "42",
            string userId = "user-1")
        {
            return $@"{{
  ""id"": ""{eventId}"",
  ""object"": ""event"",
  ""api_version"": ""{Stripe.StripeConfiguration.ApiVersion}"",
  ""created"": 1700000000,
  ""livemode"": {(livemode ? "true" : "false")},
  ""pending_webhooks"": 1,
  ""request"": {{ ""id"": null, ""idempotency_key"": null }},
  ""type"": ""{eventType}"",
  ""data"": {{
    ""object"": {{
      ""id"": ""{sessionId}"",
      ""object"": ""checkout.session"",
      ""amount_total"": {amountTotal},
      ""currency"": ""{currency}"",
      ""payment_intent"": ""{paymentIntentId}"",
      ""payment_status"": ""{paymentStatus}"",
      ""customer"": ""cus_test_1"",
      ""metadata"": {{
        ""orderId"": ""{orderId}"",
        ""userId"": ""{userId}""
      }}
    }}
  }}
}}";
        }

        [Fact]
        public void Verifier_ValidSignature_ConstructsVerifiedEvent()
        {
            var verifier = new StripeWebhookVerifier(Options.Create(new StripeSettings
            {
                SecretKey = "sk_test_123",
                WebhookSecret = TestWebhookSecret
            }));
            var payload = BuildCheckoutSessionCompletedJson();
            var sig = CreateStripeSignatureHeader(payload, TestWebhookSecret);

            var result = verifier.ConstructAndVerifyEvent(payload, sig);

            Assert.Equal("evt_test_1", result.EventId);
            Assert.Equal("checkout.session.completed", result.EventType);
            Assert.False(result.Livemode);
            Assert.False(result.ExpectedLivemode);
            Assert.Equal("cs_test_123", result.SessionId);
            Assert.Equal("paid", result.PaymentStatus);
            Assert.Equal("usd", result.Currency);
            Assert.Equal(10000, result.AmountTotal);
            Assert.Equal("pi_test_123", result.PaymentIntentId);
            Assert.Equal("42", result.Metadata["orderId"]);
            Assert.Equal("user-1", result.Metadata["userId"]);
        }

        [Fact]
        public void Verifier_InvalidOrMissingOrExpiredSignature_ThrowsWebhookSignatureException()
        {
            var verifier = new StripeWebhookVerifier(Options.Create(new StripeSettings
            {
                SecretKey = "sk_test_123",
                WebhookSecret = TestWebhookSecret
            }));
            var payload = BuildCheckoutSessionCompletedJson();

            Assert.Throws<WebhookSignatureException>(() => verifier.ConstructAndVerifyEvent(payload, null));
            Assert.Throws<WebhookSignatureException>(() => verifier.ConstructAndVerifyEvent(payload, ""));
            Assert.Throws<WebhookSignatureException>(() => verifier.ConstructAndVerifyEvent(payload, "t=123,v1=deadbeef"));

            var expiredTs = DateTimeOffset.UtcNow.AddMinutes(-10).ToUnixTimeSeconds();
            var expiredSig = CreateStripeSignatureHeader(payload, TestWebhookSecret, expiredTs);
            Assert.Throws<WebhookSignatureException>(() => verifier.ConstructAndVerifyEvent(payload, expiredSig));
        }

        [Fact]
        public async Task Controller_MapsOutcomesToExpectedHttpStatusCodes()
        {
            var verifier = new Mock<IStripeWebhookVerifier>();
            var cartService = new Mock<ICartService>();
            var controller = new StripeWebhookController(verifier.Object, cartService.Object, NullLogger<StripeWebhookController>.Instance);

            void SetBody(string body, string? sig)
            {
                var ctx = new DefaultHttpContext();
                ctx.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
                if (sig != null)
                    ctx.Request.Headers["Stripe-Signature"] = sig;
                controller.ControllerContext = new ControllerContext { HttpContext = ctx };
            }

            // Invalid signature -> 400
            verifier.Setup(v => v.ConstructAndVerifyEvent(It.IsAny<string>(), It.IsAny<string?>()))
                .Throws(new WebhookSignatureException("bad sig"));
            SetBody("{}", "bad");
            Assert.IsType<BadRequestObjectResult>(await controller.HandleAsync(CancellationToken.None));

            // Handled -> 200
            var ev = new StripeWebhookEventResult("evt_1", "checkout.session.completed", false, false, "cs_1", "paid", "usd", 5000, "pi_1", null, new Dictionary<string, string>());
            verifier.Setup(v => v.ConstructAndVerifyEvent(It.IsAny<string>(), It.IsAny<string?>())).Returns(ev);
            cartService.Setup(s => s.ConfirmOrderFromWebhookAsync(ev, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new WebhookConfirmationResult(WebhookConfirmationOutcome.Handled, "ok", 1));
            SetBody("{}", "sig");
            Assert.IsType<OkObjectResult>(await controller.HandleAsync(CancellationToken.None));

            // TransientFailure -> 503
            cartService.Setup(s => s.ConfirmOrderFromWebhookAsync(ev, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new WebhookConfirmationResult(WebhookConfirmationOutcome.TransientFailure, "db down", 1));
            SetBody("{}", "sig");
            var transientResult = Assert.IsType<ObjectResult>(await controller.HandleAsync(CancellationToken.None));
            Assert.Equal(503, transientResult.StatusCode);

            // ValidationRejected -> 400
            cartService.Setup(s => s.ConfirmOrderFromWebhookAsync(ev, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new WebhookConfirmationResult(WebhookConfirmationOutcome.ValidationRejected, "bad amount", 1));
            SetBody("{}", "sig");
            Assert.IsType<BadRequestObjectResult>(await controller.HandleAsync(CancellationToken.None));
        }

        private static CartService CreateUnitCartService(
            Mock<IOrderRepository> orderRepo,
            Mock<IOrderDetailRepository> detailRepo,
            Mock<IStockRepository> stockRepo,
            Mock<IStripePaymentGateway> gateway,
            Mock<ICartItemRepository>? cartRepo = null,
            Mock<IPaymentMethodRepository>? pmRepo = null,
            Mock<IAppTransactionManager>? txMgr = null)
        {
            if (cartRepo == null)
            {
                cartRepo = new Mock<ICartItemRepository>();
                cartRepo.Setup(c => c.GetAllAsync(It.IsAny<System.Linq.Expressions.Expression<Func<CartItem, bool>>>(), null, false, null, null, null, It.IsAny<CancellationToken>()))
                    .ReturnsAsync(new List<CartItem>());
            }
            pmRepo ??= new Mock<IPaymentMethodRepository>();
            if (txMgr == null)
            {
                txMgr = new Mock<IAppTransactionManager>();
                txMgr.Setup(t => t.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<OrderHeader>>>(), It.IsAny<CancellationToken>()))
                    .Returns<Func<CancellationToken, Task<OrderHeader>>, CancellationToken>((fn, ct) => fn(ct));
            }

            return new CartService(
                cartRepo.Object,
                new Mock<IProductRepository>().Object,
                orderRepo.Object,
                detailRepo.Object,
                stockRepo.Object,
                pmRepo.Object,
                gateway.Object,
                txMgr.Object,
                NullLogger<CartService>.Instance);
        }

        private static OrderHeader CreatePendingStripeOrder(int id = 42, decimal total = 100.00m, string sessionId = "cs_test_123")
        {
            return new OrderHeader
            {
                Id = id,
                ApplicationUserId = "user-1",
                OrderDate = DateTime.UtcNow,
                OrderTotal = total,
                OrderStatus = SD.StatusPending,
                PaymentStatus = SD.PaymentStatusPending,
                SessionId = sessionId,
                PaymentIntentId = "pi_test_123"
            };
        }

        private static StripeWebhookEventResult CreateWebhookEvent(
            string eventType = "checkout.session.completed",
            string sessionId = "cs_test_123",
            string paymentStatus = "paid",
            string currency = "usd",
            long amountTotal = 10000,
            string paymentIntentId = "pi_test_123",
            string orderId = "42",
            string userId = "user-1")
        {
            return new StripeWebhookEventResult(
                "evt_1",
                eventType,
                Livemode: false,
                ExpectedLivemode: false,
                SessionId: sessionId,
                PaymentStatus: paymentStatus,
                Currency: currency,
                AmountTotal: amountTotal,
                PaymentIntentId: paymentIntentId,
                CustomerId: "cus_1",
                Metadata: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["orderId"] = orderId,
                    ["userId"] = userId
                });
        }

        [Fact]
        public async Task Webhook_SuccessfulPaymentWithoutBrowserRedirect_ConfirmsOrderAndDeductsStock()
        {
            var order = CreatePendingStripeOrder();
            var details = new List<OrderDetail> { new() { ProductId = 1, Size = "M", Count = 2, price = 50m } };

            var orderRepo = new Mock<IOrderRepository>();
            orderRepo.Setup(r => r.GetAsync(It.IsAny<System.Linq.Expressions.Expression<Func<OrderHeader, bool>>>(), null, false, It.IsAny<CancellationToken>()))
                .ReturnsAsync(order);
            orderRepo.Setup(r => r.TryTransitionOrderStatusAsync(42, SD.StatusPending, SD.StatusApproved, SD.PaymentStatusApproved, It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), "cs_test_123", "pi_test_123", It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);

            var detailRepo = new Mock<IOrderDetailRepository>();
            detailRepo.Setup(r => r.GetAllAsync(It.IsAny<System.Linq.Expressions.Expression<Func<OrderDetail, bool>>>(), "Product", false, null, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(details);

            var stockRepo = new Mock<IStockRepository>();
            stockRepo.Setup(r => r.TryDeductStockAsync(1, "M", 2, It.IsAny<CancellationToken>())).ReturnsAsync(true);

            var cartRepo = new Mock<ICartItemRepository>();
            cartRepo.Setup(r => r.GetAllAsync(It.IsAny<System.Linq.Expressions.Expression<Func<CartItem, bool>>>(), null, false, null, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<CartItem> { new() { Id = 10, ProductId = 1, Size = "M", Quantity = 2, UserId = "user-1" } });

            var gateway = new Mock<IStripePaymentGateway>();
            var sut = CreateUnitCartService(orderRepo, detailRepo, stockRepo, gateway, cartRepo);

            var result = await sut.ConfirmOrderFromWebhookAsync(CreateWebhookEvent());

            Assert.Equal(WebhookConfirmationOutcome.Handled, result.Outcome);
            Assert.Equal(42, result.OrderId);
            stockRepo.Verify(s => s.TryDeductStockAsync(1, "M", 2, It.IsAny<CancellationToken>()), Times.Once);
            cartRepo.Verify(c => c.DeleteAsync(It.Is<CartItem>(ci => ci.Id == 10), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Webhook_UnpaidSession_IgnoredAndNotApproved()
        {
            var orderRepo = new Mock<IOrderRepository>();
            var sut = CreateUnitCartService(orderRepo, new Mock<IOrderDetailRepository>(), new Mock<IStockRepository>(), new Mock<IStripePaymentGateway>());

            var result = await sut.ConfirmOrderFromWebhookAsync(CreateWebhookEvent(paymentStatus: "unpaid"));

            Assert.Equal(WebhookConfirmationOutcome.Ignored, result.Outcome);
            orderRepo.Verify(r => r.TryTransitionOrderStatusAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Theory]
        [InlineData("eur", 10000, "42", "user-1")]
        [InlineData("usd", 9999, "42", "user-1")]
        [InlineData("usd", 10000, "999", "user-1")]
        [InlineData("usd", 10000, "42", "attacker")]
        public async Task Webhook_MismatchedCurrencyAmountOrMetadata_Rejected(string currency, long amount, string orderId, string userId)
        {
            var order = CreatePendingStripeOrder();
            var orderRepo = new Mock<IOrderRepository>();
            orderRepo.Setup(r => r.GetAsync(It.IsAny<System.Linq.Expressions.Expression<Func<OrderHeader, bool>>>(), null, false, It.IsAny<CancellationToken>()))
                .ReturnsAsync(order);

            var sut = CreateUnitCartService(orderRepo, new Mock<IOrderDetailRepository>(), new Mock<IStockRepository>(), new Mock<IStripePaymentGateway>());

            var result = await sut.ConfirmOrderFromWebhookAsync(CreateWebhookEvent(currency: currency, amountTotal: amount, orderId: orderId, userId: userId));

            Assert.Equal(WebhookConfirmationOutcome.ValidationRejected, result.Outcome);
            orderRepo.Verify(r => r.TryTransitionOrderStatusAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task Webhook_IncorrectSessionId_RejectedEvenIfMetadataMatches()
        {
            var order = CreatePendingStripeOrder(sessionId: "cs_legit_1");
            var orderRepo = new Mock<IOrderRepository>();
            orderRepo.SetupSequence(r => r.GetAsync(It.IsAny<System.Linq.Expressions.Expression<Func<OrderHeader, bool>>>(), null, false, It.IsAny<CancellationToken>()))
                .ReturnsAsync((OrderHeader?)null) // lookup by SessionId fails
                .ReturnsAsync(order);           // lookup by metadata orderId finds order with different SessionId

            var sut = CreateUnitCartService(orderRepo, new Mock<IOrderDetailRepository>(), new Mock<IStockRepository>(), new Mock<IStripePaymentGateway>());

            var result = await sut.ConfirmOrderFromWebhookAsync(CreateWebhookEvent(sessionId: "cs_forged_999"));

            Assert.Equal(WebhookConfirmationOutcome.ValidationRejected, result.Outcome);
            orderRepo.Verify(r => r.TryTransitionOrderStatusAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task Webhook_DuplicateDelivery_AndAlreadyApprovedOrder_HandledIdempotentlyWithoutStockDeduction()
        {
            var approvedOrder = new OrderHeader
            {
                Id = 42,
                ApplicationUserId = "user-1",
                OrderStatus = SD.StatusApproved,
                PaymentStatus = SD.PaymentStatusApproved,
                SessionId = "cs_test_123",
                OrderTotal = 100.00m
            };
            var orderRepo = new Mock<IOrderRepository>();
            orderRepo.Setup(r => r.GetAsync(It.IsAny<System.Linq.Expressions.Expression<Func<OrderHeader, bool>>>(), null, false, It.IsAny<CancellationToken>()))
                .ReturnsAsync(approvedOrder);

            var stockRepo = new Mock<IStockRepository>();
            var sut = CreateUnitCartService(orderRepo, new Mock<IOrderDetailRepository>(), stockRepo, new Mock<IStripePaymentGateway>());

            var r1 = await sut.ConfirmOrderFromWebhookAsync(CreateWebhookEvent());
            var r2 = await sut.ConfirmOrderFromWebhookAsync(CreateWebhookEvent());

            Assert.Equal(WebhookConfirmationOutcome.Handled, r1.Outcome);
            Assert.Equal(WebhookConfirmationOutcome.Handled, r2.Outcome);
            stockRepo.Verify(s => s.TryDeductStockAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task Webhook_AlreadyRefundedOrder_HandledIdempotentlyWithoutDuplicateRefund()
        {
            var order = new OrderHeader
            {
                Id = 42,
                ApplicationUserId = "user-1",
                OrderStatus = SD.StatusRefunded,
                PaymentStatus = SD.PaymentStatusRefunded,
                SessionId = "cs_test_123",
                OrderTotal = 100.00m
            };
            var orderRepo = new Mock<IOrderRepository>();
            orderRepo.Setup(r => r.GetAsync(It.IsAny<System.Linq.Expressions.Expression<Func<OrderHeader, bool>>>(), null, false, It.IsAny<CancellationToken>()))
                .ReturnsAsync(order);

            var gateway = new Mock<IStripePaymentGateway>();
            var sut = CreateUnitCartService(orderRepo, new Mock<IOrderDetailRepository>(), new Mock<IStockRepository>(), gateway);

            var result = await sut.ConfirmOrderFromWebhookAsync(CreateWebhookEvent());

            Assert.Equal(WebhookConfirmationOutcome.Handled, result.Outcome);
            gateway.Verify(g => g.CreateRefundAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task Webhook_UnsupportedEventType_IgnoredWithSuccess()
        {
            var sut = CreateUnitCartService(new Mock<IOrderRepository>(), new Mock<IOrderDetailRepository>(), new Mock<IStockRepository>(), new Mock<IStripePaymentGateway>());

            var result = await sut.ConfirmOrderFromWebhookAsync(CreateWebhookEvent(eventType: "payment_intent.created"));

            Assert.Equal(WebhookConfirmationOutcome.Ignored, result.Outcome);
        }

        [Fact]
        public async Task Webhook_TransientDatabaseFailure_ReturnsTransientFailureWithoutRefunding_AndRetrySucceeds()
        {
            var order = CreatePendingStripeOrder();
            var details = new List<OrderDetail> { new() { ProductId = 1, Size = "M", Count = 1, price = 100m } };

            var orderRepo = new Mock<IOrderRepository>();
            orderRepo.Setup(r => r.GetAsync(It.IsAny<System.Linq.Expressions.Expression<Func<OrderHeader, bool>>>(), null, false, It.IsAny<CancellationToken>()))
                .ReturnsAsync(order);
            orderRepo.Setup(r => r.TryTransitionOrderStatusAsync(42, SD.StatusPending, SD.StatusApproved, SD.PaymentStatusApproved, It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), "cs_test_123", "pi_test_123", It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);

            var detailRepo = new Mock<IOrderDetailRepository>();
            detailRepo.Setup(r => r.GetAllAsync(It.IsAny<System.Linq.Expressions.Expression<Func<OrderDetail, bool>>>(), "Product", false, null, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(details);

            var stockRepo = new Mock<IStockRepository>();
            stockRepo.Setup(r => r.TryDeductStockAsync(1, "M", 1, It.IsAny<CancellationToken>())).ReturnsAsync(true);

            var gateway = new Mock<IStripePaymentGateway>();
            var txMgr = new Mock<IAppTransactionManager>();
            var attempt = 0;
            txMgr.Setup(t => t.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<OrderHeader>>>(), It.IsAny<CancellationToken>()))
                .Returns<Func<CancellationToken, Task<OrderHeader>>, CancellationToken>((fn, ct) =>
                {
                    attempt++;
                    if (attempt == 1)
                        throw new TimeoutException("Simulated transient SQL timeout");
                    return fn(ct);
                });

            var sut = CreateUnitCartService(orderRepo, detailRepo, stockRepo, gateway, txMgr: txMgr);

            var first = await sut.ConfirmOrderFromWebhookAsync(CreateWebhookEvent());
            Assert.Equal(WebhookConfirmationOutcome.TransientFailure, first.Outcome);
            gateway.Verify(g => g.CreateRefundAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);

            var retry = await sut.ConfirmOrderFromWebhookAsync(CreateWebhookEvent());
            Assert.Equal(WebhookConfirmationOutcome.Handled, retry.Outcome);
        }
    }
}
