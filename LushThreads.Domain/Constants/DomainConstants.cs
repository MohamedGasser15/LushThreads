namespace LushThreads.Domain.Constants
{
    public static class Roles
    {
        public const string User = "User";
        public const string Admin = "Admin";
    }

    public static class DemoAccountPolicy
    {
        public const string DemoAdminEmail = "admin@example.com";
        public const string DemoAdminProtectedMessage = "This action is disabled for the shared demo admin account.";

        public static bool IsDemoAdmin(string? email) =>
            !string.IsNullOrWhiteSpace(email) &&
            string.Equals(email.Trim(), DemoAdminEmail, StringComparison.OrdinalIgnoreCase);
    }

    public static class TempDataKeys
    {
        public const string Success = "Success";
        public const string Error = "Error";
    }

    public static class OrderStatuses
    {
        public const string Pending = "Pending";
        public const string Approved = "Approved";
        public const string Processing = "Processing";
        public const string Shipped = "Shipped";
        public const string Cancelled = "Cancelled";
        public const string Refunded = "Refunded";
        public const string Delivered = "Delivered";
    }

    public static class PaymentStatuses
    {
        public const string Pending = "Pending";
        public const string Approved = "Approved";
        public const string DelayedPayment = "ApprovedForDelayedPayment";
        public const string Rejected = "Rejected";
        public const string RefundPending = "RefundPending";
        public const string RefundFailed = "RefundFailed";
        public const string Refunded = "Refunded";
        public const string PaymentReviewRequired = "PaymentReviewRequired";
    }
}
