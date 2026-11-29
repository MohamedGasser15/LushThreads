using LushThreads.Application.ServiceInterfaces;
using LushThreads.Infrastructure.Configurations;
using Microsoft.Extensions.Options;
using Stripe;
using Stripe.Checkout;

namespace LushThreads.Infrastructure.Services
{
    /// <summary>
    /// Verifies Stripe webhook payloads using Stripe's official SDK and converts events into Application DTOs.
    /// </summary>
    public sealed class StripeWebhookVerifier : IStripeWebhookVerifier
    {
        private readonly StripeSettings _stripeSettings;

        public StripeWebhookVerifier(IOptions<StripeSettings> stripeSettings)
        {
            _stripeSettings = stripeSettings.Value;
        }

        public StripeWebhookEventResult ConstructAndVerifyEvent(string jsonPayload, string? signatureHeader)
        {
            if (string.IsNullOrWhiteSpace(_stripeSettings.WebhookSecret) ||
                _stripeSettings.WebhookSecret.StartsWith("YOUR_", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Stripe:WebhookSecret is not configured.");
            }

            if (string.IsNullOrWhiteSpace(signatureHeader))
            {
                throw new WebhookSignatureException("Missing Stripe-Signature header.");
            }

            Event stripeEvent;
            try
            {
                // Uses Stripe's default 300-second timestamp tolerance
                stripeEvent = EventUtility.ConstructEvent(
                    jsonPayload,
                    signatureHeader,
                    _stripeSettings.WebhookSecret,
                    throwOnApiVersionMismatch: false);
            }
            catch (StripeException ex)
            {
                throw new WebhookSignatureException("Invalid or expired Stripe webhook signature.", ex);
            }

            bool? expectedLivemode = null;
            if (!string.IsNullOrWhiteSpace(_stripeSettings.SecretKey))
            {
                if (_stripeSettings.SecretKey.StartsWith("sk_test_", StringComparison.OrdinalIgnoreCase))
                    expectedLivemode = false;
                else if (_stripeSettings.SecretKey.StartsWith("sk_live_", StringComparison.OrdinalIgnoreCase))
                    expectedLivemode = true;
            }

            if (stripeEvent.Data?.Object is Session session)
            {
                var metadata = session.Metadata != null
                    ? new Dictionary<string, string>(session.Metadata, StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                return new StripeWebhookEventResult(
                    EventId: stripeEvent.Id ?? string.Empty,
                    EventType: stripeEvent.Type ?? string.Empty,
                    Livemode: stripeEvent.Livemode,
                    ExpectedLivemode: expectedLivemode,
                    SessionId: session.Id,
                    PaymentStatus: session.PaymentStatus,
                    Currency: session.Currency,
                    AmountTotal: session.AmountTotal,
                    PaymentIntentId: session.PaymentIntentId,
                    CustomerId: session.CustomerId,
                    Metadata: metadata);
            }

            return new StripeWebhookEventResult(
                EventId: stripeEvent.Id ?? string.Empty,
                EventType: stripeEvent.Type ?? string.Empty,
                Livemode: stripeEvent.Livemode,
                ExpectedLivemode: expectedLivemode,
                SessionId: null,
                PaymentStatus: null,
                Currency: null,
                AmountTotal: null,
                PaymentIntentId: null,
                CustomerId: null,
                Metadata: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
        }
    }
}
