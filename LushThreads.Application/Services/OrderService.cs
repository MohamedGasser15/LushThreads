using LushThreads.Application.Helpers;
using LushThreads.Application.Interfaces;
using LushThreads.Application.ServiceInterfaces;
using LushThreads.Application.ViewModels.Products;
using LushThreads.Domain.Constants;
using LushThreads.Domain.Entites;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;

namespace LushThreads.Application.Services
{
    public class OrderService : IOrderService
    {
        private readonly IOrderRepository _orderRepository;
        private readonly IOrderDetailRepository _orderDetailRepository;
        private readonly IStockRepository _stockRepository;
        private readonly IStripePaymentGateway _stripePaymentGateway;
        private readonly IAppTransactionManager _transactionManager;
        private readonly IAdminActivityService _adminActivityService;
        private readonly IEmailSender _emailSender;
        private readonly IEmailTemplateService _emailTemplateService;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly ILogger<OrderService> _logger;
        private static readonly ConcurrentDictionary<int, SemaphoreSlim> RefundRetryLocks = new();

        public OrderService(
            IOrderRepository orderRepository,
            IOrderDetailRepository orderDetailRepository,
            IStockRepository stockRepository,
            IStripePaymentGateway stripePaymentGateway,
            IAppTransactionManager transactionManager,
            IAdminActivityService adminActivityService,
            IEmailSender emailSender,
            IEmailTemplateService emailTemplateService,
            UserManager<ApplicationUser> userManager,
            ILogger<OrderService> logger)
        {
            _orderRepository = orderRepository;
            _orderDetailRepository = orderDetailRepository;
            _stockRepository = stockRepository;
            _stripePaymentGateway = stripePaymentGateway;
            _transactionManager = transactionManager;
            _adminActivityService = adminActivityService;
            _emailSender = emailSender;
            _emailTemplateService = emailTemplateService;
            _userManager = userManager;
            _logger = logger;
        }

        private string GenerateOrderLink() => "/Customer/Profile/Orders";

        public async Task<IEnumerable<OrderHeader>> GetAllOrdersAsync()
        {
            _logger.LogDebug("Retrieving all orders with user information.");
            return await _orderRepository.GetAllOrdersWithUserAsync();
        }

        public async Task<OrderVM> GetOrderDetailsAsync(int orderId)
        {
            _logger.LogDebug("Retrieving order details for order {OrderId}.", orderId);

            var orderHeader = await _orderRepository.GetOrderWithUserAsync(orderId);
            if (orderHeader == null)
                return null!;

            var orderDetails = await _orderRepository.GetOrderDetailsWithProductAsync(orderId);

            return new OrderVM
            {
                OrderHeader = orderHeader,
                OrderDetails = orderDetails
            };
        }

        public async Task UpdateCustomerInfoAsync(int orderId, string name, string phoneNumber, string userId, string ipAddress)
        {
            _logger.LogInformation("Updating customer info for order {OrderId} by user {UserId}.", orderId, userId);

            var order = await _orderRepository.GetAsync(o => o.Id == orderId);
            if (order == null)
                throw new InvalidOperationException($"Order {orderId} not found.");

            order.Name = name;
            order.PhoneNumber = phoneNumber;

            await _orderRepository.UpdateAsync(order);
            await _adminActivityService.LogActivityAsync(userId, "UpdateCustomerInfo", $"Update Customer Info (order: #{order.Id})", ipAddress);
        }

        public async Task UpdateShippingInfoAsync(int orderId, string streetAddress, string country, string postalCode, string userId, string ipAddress)
        {
            _logger.LogInformation("Updating shipping info for order {OrderId} by user {UserId}.", orderId, userId);

            var order = await _orderRepository.GetAsync(o => o.Id == orderId);
            if (order == null)
                throw new InvalidOperationException($"Order {orderId} not found.");

            order.StreetAddress = streetAddress;
            order.Country = country;
            order.PostalCode = postalCode;

            await _orderRepository.UpdateAsync(order);
            await _adminActivityService.LogActivityAsync(userId, "UpdateShippingInfo", $"Update Shipping Info (order: #{order.Id})", ipAddress);
        }

        public async Task UpdateTrackingInfoAsync(int orderId, string trackingNumber, string carrier, string userId, string ipAddress)
        {
            _logger.LogInformation("Updating tracking info for order {OrderId} by user {UserId}.", orderId, userId);

            var order = await _orderRepository.GetAsync(o => o.Id == orderId);
            if (order == null)
                throw new InvalidOperationException($"Order {orderId} not found.");

            order.TrackingNumber = trackingNumber;
            order.Carrier = carrier;

            await _orderRepository.UpdateAsync(order);
            await _adminActivityService.LogActivityAsync(userId, "UpdateTrackingInfo", $"Update Tracking Info (order: #{order.Id})", ipAddress);
        }

        public async Task ApproveOrderAsync(int orderId, string userId, string ipAddress)
        {
            _logger.LogInformation("Approving order {OrderId} by user {UserId}.", orderId, userId);

            var order = await _orderRepository.GetOrderWithUserAsync(orderId);
            if (order == null)
                throw new InvalidOperationException($"Order {orderId} not found.");

            if (!OrderStatusTransitions.CanApprove(order.OrderStatus))
                throw new InvalidOperationException($"Order cannot be approved from status {order.OrderStatus}.");

            if (OrderStatusTransitions.IsUnpaidCreditOrder(order))
                throw new InvalidOperationException("Cannot approve an unpaid credit card order.");

            var orderDetails = (await _orderRepository.GetOrderDetailsWithProductAsync(orderId))
                .OrderBy(d => d.ProductId)
                .ThenBy(d => d.Size)
                .ToList();

            // Preserve DelayedPayment for COD orders; only mark PaymentStatusApproved if not COD
            var targetPaymentStatus = string.Equals(order.PaymentStatus, SD.PaymentStatusDelayedPayment, StringComparison.OrdinalIgnoreCase)
                ? SD.PaymentStatusDelayedPayment
                : SD.PaymentStatusApproved;

            await _transactionManager.ExecuteInTransactionAsync(async ct =>
            {
                var claimed = await _orderRepository.TryTransitionOrderStatusAsync(
                    orderId,
                    SD.StatusPending,
                    SD.StatusApproved,
                    targetPaymentStatus,
                    paymentDate: targetPaymentStatus == SD.PaymentStatusApproved ? DateTime.Now : null,
                    cancellationToken: ct);

                if (!claimed)
                    throw new InvalidOperationException("Order has already been approved or modified concurrently.");

                foreach (var detail in orderDetails)
                {
                    var deducted = await _stockRepository.TryDeductStockAsync(detail.ProductId, detail.Size, detail.Count, ct);
                    if (!deducted)
                    {
                        throw new InvalidOperationException(
                            $"Insufficient stock for Product ID {detail.ProductId} (Size: {detail.Size}).");
                    }
                }
            });

            order.OrderStatus = SD.StatusApproved;
            order.PaymentStatus = targetPaymentStatus;

            await _adminActivityService.LogActivityAsync(userId, "OrderApproval", $"Approved Order (order: #{order.Id})", ipAddress);

            if (order.ApplicationUser != null && !string.IsNullOrWhiteSpace(order.ApplicationUser.Email))
            {
                var emailBody = _emailTemplateService.GetOrderInProcessEmail(order.ApplicationUser, order.Id, GenerateOrderLink());
                await _emailSender.SendEmailAsync(order.ApplicationUser.Email, "Your Order Has Been Approved", emailBody);
            }
        }

        public async Task CancelOrderAsync(int orderId, string userId, string ipAddress)
        {
            _logger.LogInformation("Cancelling order {OrderId} by user {UserId}.", orderId, userId);

            var order = await _orderRepository.GetOrderWithUserAsync(orderId);
            if (order == null)
                throw new InvalidOperationException($"Order {orderId} not found.");

            await OrderLifecycleHelper.CancelOrderWithRefundAndStockAsync(
                order,
                _orderRepository,
                _stockRepository,
                _stripePaymentGateway,
                _transactionManager);

            await _adminActivityService.LogActivityAsync(userId, "OrderCancellation", $"Cancelled Order (order: #{order.Id})", ipAddress);

            if (order.ApplicationUser != null && !string.IsNullOrWhiteSpace(order.ApplicationUser.Email))
            {
                var emailBody = _emailTemplateService.GetOrderCancelledEmail(order.ApplicationUser, order.Id, GenerateOrderLink());
                await _emailSender.SendEmailAsync(order.ApplicationUser.Email, "Your Order Has Been Cancelled", emailBody);
            }
        }

        public async Task ShipOrderAsync(int orderId, string userId, string ipAddress)
        {
            _logger.LogInformation("Shipping order {OrderId} by user {UserId}.", orderId, userId);

            var order = await _orderRepository.GetOrderWithUserAsync(orderId);
            if (order == null)
                throw new InvalidOperationException($"Order {orderId} not found.");

            if (!OrderStatusTransitions.CanShip(order.OrderStatus))
                throw new InvalidOperationException("Only approved or processing orders can be shipped.");

            var transitioned = await _orderRepository.TryTransitionOrderStatusAsync(
                orderId,
                order.OrderStatus!,
                SD.StatusShipped,
                shippingDate: DateTime.Now);

            if (!transitioned)
                throw new InvalidOperationException("Order status changed concurrently and could not be shipped.");

            order.OrderStatus = SD.StatusShipped;

            await _adminActivityService.LogActivityAsync(userId, "OrderShipped", $"Shipped Order (order: #{order.Id})", ipAddress);

            if (order.ApplicationUser != null && !string.IsNullOrWhiteSpace(order.ApplicationUser.Email))
            {
                var emailBody = _emailTemplateService.GetOrderShippedEmail(order.ApplicationUser, order.Id, GenerateOrderLink());
                await _emailSender.SendEmailAsync(order.ApplicationUser.Email, "Your Order Has Been Shipped", emailBody);
            }
        }

        public async Task DeliverOrderAsync(int orderId, string userId, string ipAddress)
        {
            _logger.LogInformation("Marking order {OrderId} as delivered by user {UserId}.", orderId, userId);

            var order = await _orderRepository.GetOrderWithUserAsync(orderId);
            if (order == null)
                throw new InvalidOperationException($"Order {orderId} not found.");

            if (!OrderStatusTransitions.CanDeliver(order.OrderStatus))
                throw new InvalidOperationException("Cannot mark as delivered unless order is shipped.");

            var transitioned = await _orderRepository.TryTransitionOrderStatusAsync(
                orderId,
                SD.StatusShipped,
                SD.StatusDelivered);

            if (!transitioned)
                throw new InvalidOperationException("Order status changed concurrently and could not be marked delivered.");

            order.OrderStatus = SD.StatusDelivered;

            await _adminActivityService.LogActivityAsync(userId, "OrderDelivered", $"Delivered Order (order: #{order.Id})", ipAddress);

            if (order.ApplicationUser != null && !string.IsNullOrWhiteSpace(order.ApplicationUser.Email))
            {
                var emailBody = _emailTemplateService.GetOrderDeliveredEmail(order.ApplicationUser, order.Id, GenerateOrderLink());
                await _emailSender.SendEmailAsync(order.ApplicationUser.Email, "Your Order Has Been Delivered", emailBody);
            }
        }

        public async Task RemoveCanceledOrRefundedOrderAsync(int orderId, string? returnUrl)
        {
            _logger.LogInformation("Removing cancelled/refunded order {OrderId}.", orderId);

            var order = await _orderRepository.GetAsync(o => o.Id == orderId);
            if (order == null || !OrderStatusTransitions.CanRemove(order))
                throw new InvalidOperationException("Order not found or not eligible for removal.");

            var orderDetails = await _orderRepository.GetOrderDetailsAsync(orderId);

            await _transactionManager.ExecuteInTransactionAsync(async ct =>
            {
                if (orderDetails.Any())
                    await _orderDetailRepository.DeleteRangeAsync(orderDetails, ct);

                await _orderRepository.DeleteAsync(order, ct);
            });

            _logger.LogInformation("Order {OrderId} removed successfully.", orderId);
        }

        public async Task<bool> RetryRefundAsync(int orderId, string userId, string ipAddress)
        {
            _logger.LogInformation("Admin {UserId} requested refund retry for order {OrderId}.", userId, orderId);

            var orderLock = RefundRetryLocks.GetOrAdd(orderId, _ => new SemaphoreSlim(1, 1));
            await orderLock.WaitAsync();
            try
            {
                var order = await _orderRepository.GetOrderWithUserAsync(orderId);
                if (order == null)
                    throw new InvalidOperationException($"Order {orderId} not found.");

                if (!string.Equals(order.OrderStatus, SD.StatusCancelled, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Refund retry is only allowed for cancelled orders.");

                if (string.Equals(order.PaymentStatus, SD.PaymentStatusRefunded, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Refund has already been completed for this order.");

                var isRefundFailed = string.Equals(order.PaymentStatus, SD.PaymentStatusRefundFailed, StringComparison.OrdinalIgnoreCase);
                var isRefundPending = string.Equals(order.PaymentStatus, SD.PaymentStatusRefundPending, StringComparison.OrdinalIgnoreCase);

                if (!isRefundFailed && !isRefundPending)
                    throw new InvalidOperationException("Refund is not eligible for retry in its current payment state.");

                if (string.IsNullOrWhiteSpace(order.PaymentIntentId))
                    throw new InvalidOperationException("Refund cannot be retried because no Stripe PaymentIntent is recorded.");

                if (isRefundFailed)
                {
                    var claimed = await _orderRepository.TryTransitionPaymentStatusAsync(
                        orderId,
                        SD.PaymentStatusRefundFailed,
                        SD.PaymentStatusRefundPending,
                        SD.StatusCancelled);

                    if (!claimed)
                        throw new InvalidOperationException("Refund retry is already in progress or has been completed.");
                }

                var refundResult = await _stripePaymentGateway.CreateRefundAsync(
                    order.PaymentIntentId,
                    idempotencyKey: $"refund-order-{order.Id}-{order.PaymentIntentId}");

                if (refundResult.Succeeded)
                {
                    await _orderRepository.TryTransitionPaymentStatusAsync(
                        orderId,
                        SD.PaymentStatusRefundPending,
                        SD.PaymentStatusRefunded,
                        SD.StatusCancelled);

                    await _adminActivityService.LogActivityAsync(userId, "OrderRefundRetry", $"Retried and completed refund for Order (order: #{order.Id})", ipAddress);
                    return true;
                }

                if (refundResult.IsPending)
                {
                    await _orderRepository.TryTransitionPaymentStatusAsync(
                        orderId,
                        SD.PaymentStatusRefundPending,
                        SD.PaymentStatusRefundPending,
                        SD.StatusCancelled);

                    await _adminActivityService.LogActivityAsync(userId, "OrderRefundRetryPending", $"Retried refund for Order (order: #{order.Id}); still pending with Stripe", ipAddress);
                    return false;
                }

                await _orderRepository.TryTransitionPaymentStatusAsync(
                    orderId,
                    SD.PaymentStatusRefundPending,
                    SD.PaymentStatusRefundFailed,
                    SD.StatusCancelled);

                _logger.LogWarning("Refund retry failed for Order {OrderId}: {Reason}", orderId, refundResult.ErrorMessage);
                throw new InvalidOperationException("Refund retry failed. Please check Stripe and try again.");
            }
            finally
            {
                orderLock.Release();
            }
        }
    }
}
