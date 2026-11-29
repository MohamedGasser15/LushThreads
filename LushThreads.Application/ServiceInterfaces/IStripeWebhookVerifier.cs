namespace LushThreads.Application.ServiceInterfaces
{
    /// <summary>
    /// Provider-independent representation of a verified Stripe webhook event.
    /// </summary>
    public sealed record StripeWebhookEventResult(
        string EventId,
        string EventType,
        bool Livemode,
        bool? ExpectedLivemode,
        string? SessionId,
        string? PaymentStatus,
        string? Currency,
        long? AmountTotal,
        string? PaymentIntentId,
        string? CustomerId,
        IReadOnlyDictionary<string, string> Metadata);

    /// <summary>
    /// Thrown when a webhook signature header is missing, malformed, expired, or invalid.
    /// </summary>
    public sealed class WebhookSignatureException : Exception
    {
        public WebhookSignatureException(string message) : base(message) { }
        public WebhookSignatureException(string message, Exception innerException) : base(message, innerException) { }
    }

    /// <summary>
    /// Verifies Stripe webhook signatures and parses supported events into provider-independent DTOs.
    /// </summary>
    public interface IStripeWebhookVerifier
    {
        StripeWebhookEventResult ConstructAndVerifyEvent(string jsonPayload, string? signatureHeader);
    }
}
