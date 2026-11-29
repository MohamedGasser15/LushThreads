namespace LushThreads.Application.ServiceInterfaces
{
    public sealed record PaymentLineItemRequest(string Name, long UnitAmountCents, long Quantity);

    public sealed record PaymentSessionCreateRequest(
        int OrderId,
        string UserId,
        string Currency,
        IReadOnlyList<PaymentLineItemRequest> LineItems,
        string SuccessUrl,
        string CancelUrl,
        string IdempotencyKey);

    public sealed record PaymentSessionResult(
        string SessionId,
        string? PaymentIntentId,
        string CheckoutUrl);

    public sealed record PaymentSessionDetails(
        string SessionId,
        string? PaymentStatus,
        string? Currency,
        long? AmountTotal,
        string? PaymentIntentId,
        string? CustomerId,
        IReadOnlyDictionary<string, string> Metadata);

    public sealed record PaymentMethodDetailsResult(
        string PaymentMethodId,
        string? CardBrand,
        string? Last4,
        int ExpMonth,
        int ExpYear,
        string? BillingName,
        string? PhoneNumber,
        string? AddressLine1,
        string? AddressLine2,
        string? City,
        string? State,
        string? PostalCode,
        string? Country);

    public sealed record PaymentRefundResult(
        bool Succeeded,
        bool IsPending,
        string? RefundId,
        string? Status,
        string? ErrorMessage);

    /// <summary>
    /// Provider-independent payment gateway abstraction for checkout sessions and refunds.
    /// </summary>
    public interface IStripePaymentGateway
    {
        Task<PaymentSessionResult> CreateCheckoutSessionAsync(
            PaymentSessionCreateRequest request,
            CancellationToken cancellationToken = default);

        Task<PaymentSessionDetails> GetCheckoutSessionAsync(
            string sessionId,
            CancellationToken cancellationToken = default);

        Task<PaymentMethodDetailsResult?> GetPaymentMethodDetailsForIntentAsync(
            string paymentIntentId,
            CancellationToken cancellationToken = default);

        Task<PaymentRefundResult> CreateRefundAsync(
            string paymentIntentId,
            string idempotencyKey,
            string reason = "requested_by_customer",
            CancellationToken cancellationToken = default);
    }
}
