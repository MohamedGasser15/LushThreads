namespace LushThreads.Domain.Constants
{
    /// <summary>
    /// Backward-compatible facade over focused domain constant classes.
    /// </summary>
    public static class SD
    {
        public const string User = Roles.User;
        public const string Admin = Roles.Admin;
        public const string DemoAdminEmail = DemoAccountPolicy.DemoAdminEmail;
        public const string DemoAdminProtectedMessage = DemoAccountPolicy.DemoAdminProtectedMessage;
        public static bool IsDemoAdmin(string? email) => DemoAccountPolicy.IsDemoAdmin(email);

        public const string Success = TempDataKeys.Success;
        public const string Error = TempDataKeys.Error;

        public const string StatusPending = OrderStatuses.Pending;
        public const string StatusApproved = OrderStatuses.Approved;
        public const string StatusInProcess = OrderStatuses.Processing;
        public const string StatusShipped = OrderStatuses.Shipped;
        public const string StatusCancelled = OrderStatuses.Cancelled;
        public const string StatusRefunded = OrderStatuses.Refunded;
        public const string StatusDelivered = OrderStatuses.Delivered;

        public const string PaymentStatusPending = PaymentStatuses.Pending;
        public const string PaymentStatusApproved = PaymentStatuses.Approved;
        public const string PaymentStatusDelayedPayment = PaymentStatuses.DelayedPayment;
        public const string PaymentStatusRejected = PaymentStatuses.Rejected;
        public const string PaymentStatusRefundPending = PaymentStatuses.RefundPending;
        public const string PaymentStatusRefundFailed = PaymentStatuses.RefundFailed;
        public const string PaymentStatusRefunded = PaymentStatuses.Refunded;
        public const string PaymentStatusPaymentReviewRequired = PaymentStatuses.PaymentReviewRequired;
    }
}
