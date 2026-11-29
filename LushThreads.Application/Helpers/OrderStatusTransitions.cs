using LushThreads.Domain.Constants;
using LushThreads.Domain.Entites;

namespace LushThreads.Application.Helpers
{
    /// <summary>
    /// Defines and enforces valid order fulfillment and payment status transitions.
    /// </summary>
    public static class OrderStatusTransitions
    {
        public static bool IsPostConfirmationStatus(string? orderStatus) =>
            string.Equals(orderStatus, SD.StatusApproved, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(orderStatus, SD.StatusInProcess, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(orderStatus, SD.StatusShipped, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(orderStatus, SD.StatusDelivered, StringComparison.OrdinalIgnoreCase);

        public static bool WasStockDeducted(string? orderStatus) =>
            IsPostConfirmationStatus(orderStatus);

        public static bool CanApprove(string? orderStatus) =>
            string.Equals(orderStatus, SD.StatusPending, StringComparison.OrdinalIgnoreCase);

        public static bool IsUnpaidCreditOrder(OrderHeader order) =>
            !string.IsNullOrWhiteSpace(order.SessionId) &&
            !string.Equals(order.PaymentStatus, SD.PaymentStatusApproved, StringComparison.OrdinalIgnoreCase);

        public static bool CanStartProcessing(string? orderStatus) =>
            string.Equals(orderStatus, SD.StatusApproved, StringComparison.OrdinalIgnoreCase);

        public static bool CanShip(string? orderStatus) =>
            string.Equals(orderStatus, SD.StatusApproved, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(orderStatus, SD.StatusInProcess, StringComparison.OrdinalIgnoreCase);

        public static bool CanDeliver(string? orderStatus) =>
            string.Equals(orderStatus, SD.StatusShipped, StringComparison.OrdinalIgnoreCase);

        public static bool CanCancel(string? orderStatus) =>
            string.Equals(orderStatus, SD.StatusPending, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(orderStatus, SD.StatusApproved, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(orderStatus, SD.StatusInProcess, StringComparison.OrdinalIgnoreCase);

        public static bool CanRemove(OrderHeader order)
        {
            if (string.Equals(order.PaymentStatus, SD.PaymentStatusRefundPending, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(order.PaymentStatus, SD.PaymentStatusRefundFailed, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(order.PaymentStatus, SD.PaymentStatusPaymentReviewRequired, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return string.Equals(order.OrderStatus, SD.StatusCancelled, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(order.OrderStatus, SD.StatusRefunded, StringComparison.OrdinalIgnoreCase);
        }

        public static bool RequiresRefundOnCancel(OrderHeader order) =>
            !string.IsNullOrWhiteSpace(order.PaymentIntentId) &&
            (string.Equals(order.PaymentStatus, SD.PaymentStatusApproved, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(order.PaymentStatus, SD.PaymentStatusRefundFailed, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(order.PaymentStatus, SD.PaymentStatusRefundPending, StringComparison.OrdinalIgnoreCase));
    }
}
