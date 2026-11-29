using LushThreads.Application.Interfaces;
using LushThreads.Application.ServiceInterfaces;
using LushThreads.Domain.Constants;
using LushThreads.Domain.Entites;

namespace LushThreads.Application.Helpers
{
    /// <summary>
    /// Shared atomic order cancellation, refund, and stock-restoration workflow
    /// used by both customer and admin services.
    /// </summary>
    internal static class OrderLifecycleHelper
    {
        public static async Task CancelOrderWithRefundAndStockAsync(
            OrderHeader order,
            IOrderRepository orderRepository,
            IStockRepository stockRepository,
            IStripePaymentGateway stripePaymentGateway,
            IAppTransactionManager transactionManager)
        {
            var currentStatus = order.OrderStatus ?? string.Empty;
            if (!OrderStatusTransitions.CanCancel(currentStatus))
                throw new InvalidOperationException($"Cannot cancel order with status: {order.OrderStatus}.");

            string? targetPaymentStatus = order.PaymentStatus;

            // External Stripe refund runs OUTSIDE any database transaction
            if (OrderStatusTransitions.RequiresRefundOnCancel(order))
            {
                var expectedPaymentStatus = order.PaymentStatus!;
                if (string.Equals(expectedPaymentStatus, SD.PaymentStatusRefundPending, StringComparison.OrdinalIgnoreCase))
                {
                    // Allow explicit recovery ONLY if the order was already marked Cancelled (interrupted post-refund),
                    // preventing concurrent in-flight CancelOrderAsync callers from racing on RefundPending.
                    if (!string.Equals(currentStatus, SD.StatusCancelled, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Refund is already in progress.");
                }
                else
                {
                    var claimedRefund = await orderRepository.TryTransitionPaymentStatusAsync(
                        order.Id,
                        expectedPaymentStatus,
                        SD.PaymentStatusRefundPending);

                    if (!claimedRefund)
                        throw new InvalidOperationException("Refund is already in progress or has been completed.");
                }

                var refundResult = await stripePaymentGateway.CreateRefundAsync(
                    order.PaymentIntentId!,
                    idempotencyKey: $"refund-order-{order.Id}-{order.PaymentIntentId}");

                if (!refundResult.Succeeded && !refundResult.IsPending)
                {
                    await orderRepository.TryTransitionPaymentStatusAsync(
                        order.Id,
                        SD.PaymentStatusRefundPending,
                        SD.PaymentStatusRefundFailed);

                    throw new InvalidOperationException(
                        refundResult.ErrorMessage ?? "Refund failed. Please retry or check Stripe dashboard.");
                }

                targetPaymentStatus = refundResult.Succeeded
                    ? SD.PaymentStatusRefunded
                    : SD.PaymentStatusRefundPending;
            }

            var orderDetails = await orderRepository.GetOrderDetailsAsync(order.Id);

            await transactionManager.ExecuteInTransactionAsync(async ct =>
            {
                var claimedCancel = await orderRepository.TryTransitionOrderStatusAsync(
                    order.Id,
                    currentStatus,
                    SD.StatusCancelled,
                    newPaymentStatus: targetPaymentStatus,
                    cancellationToken: ct);

                if (!claimedCancel)
                    throw new InvalidOperationException("Order was already cancelled or modified concurrently.");

                if (OrderStatusTransitions.WasStockDeducted(currentStatus))
                {
                    var orderedDetails = orderDetails
                        .OrderBy(d => d.ProductId)
                        .ThenBy(d => d.Size)
                        .ToList();

                    foreach (var detail in orderedDetails)
                    {
                        var restored = await stockRepository.RestoreStockAsync(detail.ProductId, detail.Size, detail.Count, ct);
                        if (!restored)
                            throw new InvalidOperationException(
                                $"Unable to restore stock for Product ID {detail.ProductId} (Size: {detail.Size}).");
                    }
                }
            });

            order.OrderStatus = SD.StatusCancelled;
            if (targetPaymentStatus != null)
                order.PaymentStatus = targetPaymentStatus;
        }
    }
}
