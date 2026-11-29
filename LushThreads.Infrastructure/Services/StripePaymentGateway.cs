using LushThreads.Application.ServiceInterfaces;
using Microsoft.Extensions.Logging;
using Stripe;
using Stripe.Checkout;

namespace LushThreads.Infrastructure.Services
{
    /// <summary>
    /// Stripe.net implementation of <see cref="IStripePaymentGateway"/> with async calls and idempotency keys.
    /// </summary>
    public class StripePaymentGateway : IStripePaymentGateway
    {
        private readonly ILogger<StripePaymentGateway> _logger;

        public StripePaymentGateway(ILogger<StripePaymentGateway> logger)
        {
            _logger = logger;
        }

        public async Task<PaymentSessionResult> CreateCheckoutSessionAsync(
            PaymentSessionCreateRequest request,
            CancellationToken cancellationToken = default)
        {
            var options = new SessionCreateOptions
            {
                SuccessUrl = request.SuccessUrl,
                CancelUrl = request.CancelUrl,
                Mode = "payment",
                ClientReferenceId = request.OrderId.ToString(),
                Metadata = new Dictionary<string, string>
                {
                    ["orderId"] = request.OrderId.ToString(),
                    ["userId"] = request.UserId
                },
                LineItems = request.LineItems.Select(li => new SessionLineItemOptions
                {
                    PriceData = new SessionLineItemPriceDataOptions
                    {
                        UnitAmount = li.UnitAmountCents,
                        Currency = request.Currency,
                        ProductData = new SessionLineItemPriceDataProductDataOptions
                        {
                            Name = li.Name
                        }
                    },
                    Quantity = li.Quantity
                }).ToList()
            };

            var requestOptions = new RequestOptions
            {
                IdempotencyKey = request.IdempotencyKey
            };

            var sessionService = new SessionService();
            var session = await sessionService.CreateAsync(options, requestOptions, cancellationToken);

            return new PaymentSessionResult(session.Id, session.PaymentIntentId, session.Url);
        }

        public async Task<PaymentSessionDetails> GetCheckoutSessionAsync(
            string sessionId,
            CancellationToken cancellationToken = default)
        {
            var sessionService = new SessionService();
            var session = await sessionService.GetAsync(sessionId, cancellationToken: cancellationToken);

            var metadata = session.Metadata != null
                ? new Dictionary<string, string>(session.Metadata, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            return new PaymentSessionDetails(
                session.Id,
                session.PaymentStatus,
                session.Currency,
                session.AmountTotal,
                session.PaymentIntentId,
                session.CustomerId,
                metadata);
        }

        public async Task<PaymentMethodDetailsResult?> GetPaymentMethodDetailsForIntentAsync(
            string paymentIntentId,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(paymentIntentId))
                return null;

            var paymentIntentService = new PaymentIntentService();
            var paymentIntent = await paymentIntentService.GetAsync(paymentIntentId, cancellationToken: cancellationToken);
            if (string.IsNullOrWhiteSpace(paymentIntent?.PaymentMethodId))
                return null;

            var options = new PaymentMethodGetOptions { Expand = new List<string> { "card" } };
            var stripePaymentMethod = await new PaymentMethodService()
                .GetAsync(paymentIntent.PaymentMethodId, options, cancellationToken: cancellationToken);

            if (stripePaymentMethod == null)
                return null;

            return new PaymentMethodDetailsResult(
                paymentIntent.PaymentMethodId,
                stripePaymentMethod.Card?.Brand,
                stripePaymentMethod.Card?.Last4,
                stripePaymentMethod.Card != null ? (int)stripePaymentMethod.Card.ExpMonth : 0,
                stripePaymentMethod.Card != null ? (int)stripePaymentMethod.Card.ExpYear : 0,
                stripePaymentMethod.BillingDetails?.Name,
                stripePaymentMethod.BillingDetails?.Phone,
                stripePaymentMethod.BillingDetails?.Address?.Line1,
                stripePaymentMethod.BillingDetails?.Address?.Line2,
                stripePaymentMethod.BillingDetails?.Address?.City,
                stripePaymentMethod.BillingDetails?.Address?.State,
                stripePaymentMethod.BillingDetails?.Address?.PostalCode,
                stripePaymentMethod.BillingDetails?.Address?.Country);
        }

        public async Task<PaymentRefundResult> CreateRefundAsync(
            string paymentIntentId,
            string idempotencyKey,
            string reason = "requested_by_customer",
            CancellationToken cancellationToken = default)
        {
            try
            {
                var refundService = new RefundService();
                var refundOptions = new RefundCreateOptions
                {
                    PaymentIntent = paymentIntentId,
                    Reason = reason
                };
                var requestOptions = new RequestOptions
                {
                    IdempotencyKey = idempotencyKey
                };

                var refund = await refundService.CreateAsync(refundOptions, requestOptions, cancellationToken);
                var status = refund?.Status ?? string.Empty;

                if (string.Equals(status, "succeeded", StringComparison.OrdinalIgnoreCase))
                    return new PaymentRefundResult(true, false, refund?.Id, status, null);

                if (string.Equals(status, "pending", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(status, "requires_action", StringComparison.OrdinalIgnoreCase))
                    return new PaymentRefundResult(false, true, refund?.Id, status, null);

                return new PaymentRefundResult(false, false, refund?.Id, status, $"Stripe refund returned status '{status}'.");
            }
            catch (StripeException ex)
            {
                _logger.LogError(ex, "Stripe refund failed for PaymentIntent {PaymentIntentId}.", paymentIntentId);
                return new PaymentRefundResult(false, false, null, "failed", ex.Message);
            }
        }
    }
}
