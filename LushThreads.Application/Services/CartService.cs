using LushThreads.Application.Helpers;
using LushThreads.Application.Interfaces;
using LushThreads.Application.ServiceInterfaces;
using LushThreads.Application.ViewModels.Cart;
using LushThreads.Domain.Constants;
using LushThreads.Domain.Entites;
using Microsoft.Extensions.Logging;

namespace LushThreads.Application.Services
{
    /// <summary>
    /// Service for shopping cart, checkout, and idempotent payment confirmation operations.
    /// Implements <see cref="ICartService"/>.
    /// </summary>
    public class CartService : ICartService
    {
        private const int MaxQuantityPerLine = 1000;

        private readonly ICartItemRepository _cartItemRepository;
        private readonly IProductRepository _productRepository;
        private readonly IOrderRepository _orderHeaderRepository;
        private readonly IOrderDetailRepository _orderDetailRepository;
        private readonly IStockRepository _stockRepository;
        private readonly IPaymentMethodRepository _paymentMethodRepository;
        private readonly IStripePaymentGateway _stripePaymentGateway;
        private readonly IAppTransactionManager _transactionManager;
        private readonly ILogger<CartService> _logger;

        public CartService(
            ICartItemRepository cartItemRepository,
            IProductRepository productRepository,
            IOrderRepository orderHeaderRepository,
            IOrderDetailRepository orderDetailRepository,
            IStockRepository stockRepository,
            IPaymentMethodRepository paymentMethodRepository,
            IStripePaymentGateway stripePaymentGateway,
            IAppTransactionManager transactionManager,
            ILogger<CartService> logger)
        {
            _cartItemRepository = cartItemRepository;
            _productRepository = productRepository;
            _orderHeaderRepository = orderHeaderRepository;
            _orderDetailRepository = orderDetailRepository;
            _stockRepository = stockRepository;
            _paymentMethodRepository = paymentMethodRepository;
            _stripePaymentGateway = stripePaymentGateway;
            _transactionManager = transactionManager;
            _logger = logger;
        }

        private sealed class InsufficientStockException : Exception
        {
            public InsufficientStockException(string message) : base(message) { }
        }

        private static bool IsUniqueConstraintViolation(Exception ex)
        {
            for (var current = ex; current != null; current = current.InnerException)
            {
                if (current.Message.Contains("IX_CartItems_UserId_ProductId_Size", StringComparison.OrdinalIgnoreCase) ||
                    current.Message.Contains("2601", StringComparison.OrdinalIgnoreCase) ||
                    current.Message.Contains("2627", StringComparison.OrdinalIgnoreCase) ||
                    current.Message.Contains("duplicate key", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        #region Cart Management

        public async Task<List<CartItem>> GetCartItemsAsync(string userId)
        {
            if (string.IsNullOrWhiteSpace(userId))
                return new List<CartItem>();

            _logger.LogDebug("Retrieving cart items for user {UserId}.", userId);
            return await _cartItemRepository.GetAllAsync(
                filter: ci => ci.UserId == userId,
                includeProperties: "Product,Product.Stocks"
            );
        }

        public async Task<int> GetCartCountAsync(string userId)
        {
            if (string.IsNullOrWhiteSpace(userId))
                return 0;

            var items = await _cartItemRepository.GetAllAsync(filter: ci => ci.UserId == userId);
            return items.Sum(i => i.Quantity);
        }

        public async Task<(bool success, string message, int cartCount)> AddToCartAsync(string userId, int productId, int quantity, string size)
        {
            if (string.IsNullOrWhiteSpace(userId))
                return (false, "User is required.", 0);

            if (productId <= 0)
                return (false, "Invalid product.", 0);

            if (quantity <= 0 || quantity > MaxQuantityPerLine)
                return (false, "Quantity must be between 1 and 1000.", 0);

            _logger.LogInformation("Adding product {ProductId} (qty {Quantity}) to cart for user {UserId}.", productId, quantity, userId);

            var product = await _productRepository.GetAsync(p => p.Product_Id == productId, includeProperties: "Stocks");
            if (product == null)
                return (false, "Product not found", 0);

            if (!string.IsNullOrWhiteSpace(size))
            {
                size = size.Trim();
            }
            else
            {
                size = product.Stocks?.FirstOrDefault()?.Size ?? string.Empty;
                if (string.IsNullOrWhiteSpace(size))
                    return (false, "No sizes available for this product", 0);
            }

            var matchingStocks = product.Stocks?
                .Where(s => string.Equals(s.Size, size, StringComparison.OrdinalIgnoreCase))
                .ToList() ?? new List<Stock>();

            if (matchingStocks.Count > 1)
                return (false, "Inventory configuration error for selected size.", 0);

            var stock = matchingStocks.FirstOrDefault();
            if (stock == null)
                return (false, "Selected size is not available", 0);

            var existingItem = await _cartItemRepository.GetAsync(ci =>
                ci.ProductId == productId && ci.UserId == userId && ci.Size == stock.Size);

            int cumulativeQuantity;
            try
            {
                cumulativeQuantity = checked((existingItem?.Quantity ?? 0) + quantity);
            }
            catch (OverflowException)
            {
                return (false, "Requested quantity exceeds maximum allowed limit.", 0);
            }

            if (cumulativeQuantity <= 0 || cumulativeQuantity > MaxQuantityPerLine || stock.Quantity < cumulativeQuantity)
                return (false, $"Insufficient stock for selected size. Only {stock.Quantity} available.", 0);

            if (existingItem != null)
            {
                existingItem.Quantity = cumulativeQuantity;
                await _cartItemRepository.UpdateAsync(existingItem);
            }
            else
            {
                try
                {
                    await _cartItemRepository.CreateAsync(new CartItem
                    {
                        ProductId = productId,
                        UserId = userId,
                        Quantity = cumulativeQuantity,
                        Size = stock.Size
                    });
                }
                catch (Exception ex) when (IsUniqueConstraintViolation(ex))
                {
                    // Concurrent AddToCart inserted the same (UserId, ProductId, Size) row first; merge cleanly
                    var racedItem = await _cartItemRepository.GetAsync(ci =>
                        ci.ProductId == productId && ci.UserId == userId && ci.Size == stock.Size);
                    if (racedItem == null)
                        throw;

                    int mergedQty;
                    try
                    {
                        mergedQty = checked(racedItem.Quantity + quantity);
                    }
                    catch (OverflowException)
                    {
                        return (false, "Requested quantity exceeds maximum allowed limit.", 0);
                    }

                    if (mergedQty <= 0 || mergedQty > MaxQuantityPerLine || stock.Quantity < mergedQty)
                        return (false, $"Insufficient stock for selected size. Only {stock.Quantity} available.", 0);

                    racedItem.Quantity = mergedQty;
                    await _cartItemRepository.UpdateAsync(racedItem);
                }
            }

            var cartCount = await GetCartCountAsync(userId);
            return (true, "Item added to cart successfully!", cartCount);
        }

        public async Task RemoveFromCartAsync(int cartItemId, string userId)
        {
            if (string.IsNullOrWhiteSpace(userId))
                return;

            _logger.LogInformation("Removing cart item {CartItemId} for user {UserId}.", cartItemId, userId);
            var item = await _cartItemRepository.GetAsync(ci => ci.Id == cartItemId && ci.UserId == userId);
            if (item != null)
                await _cartItemRepository.DeleteAsync(item);
        }

        public async Task IncreaseQuantityAsync(int cartItemId, string userId)
        {
            if (string.IsNullOrWhiteSpace(userId))
                return;

            _logger.LogInformation("Increasing quantity for cart item {CartItemId}.", cartItemId);
            var item = await _cartItemRepository.GetAsync(ci => ci.Id == cartItemId && ci.UserId == userId, includeProperties: "Product,Product.Stocks");
            if (item == null)
                return;

            var stock = item.Product?.Stocks?.FirstOrDefault(s => s.Size == item.Size);
            if (stock == null || item.Quantity >= MaxQuantityPerLine || stock.Quantity < item.Quantity + 1)
            {
                _logger.LogWarning("Blocked IncreaseQuantityAsync for cart item {CartItemId}: insufficient stock.", cartItemId);
                return;
            }

            item.Quantity += 1;
            await _cartItemRepository.UpdateAsync(item);
        }

        public async Task DecreaseQuantityAsync(int cartItemId, string userId)
        {
            if (string.IsNullOrWhiteSpace(userId))
                return;

            _logger.LogInformation("Decreasing quantity for cart item {CartItemId}.", cartItemId);
            var item = await _cartItemRepository.GetAsync(ci => ci.Id == cartItemId && ci.UserId == userId, includeProperties: "Product");
            if (item == null)
                return;

            if (item.Quantity > 1)
            {
                item.Quantity -= 1;
                await _cartItemRepository.UpdateAsync(item);
            }
            else
            {
                await _cartItemRepository.DeleteAsync(item);
            }
        }

        public async Task ClearCartAsync(string userId)
        {
            if (string.IsNullOrWhiteSpace(userId))
                return;

            _logger.LogInformation("Clearing cart for user {UserId}.", userId);
            var items = await _cartItemRepository.GetAllAsync(filter: ci => ci.UserId == userId);
            if (items.Any())
                await _cartItemRepository.DeleteRangeAsync(items);
        }

        public async Task<(bool success, string message)> UpdateSizeAsync(int cartItemId, string userId, string newSize)
        {
            if (string.IsNullOrWhiteSpace(userId))
                return (false, "User is required.");

            _logger.LogInformation("Updating size for cart item {CartItemId} to {NewSize}.", cartItemId, newSize);

            var cartItem = await _cartItemRepository.GetAsync(
                ci => ci.Id == cartItemId && ci.UserId == userId,
                includeProperties: "Product,Product.Stocks"
            );

            if (cartItem == null)
                return (false, "Cart item not found.");

            if (string.IsNullOrWhiteSpace(newSize))
                return (false, "Please select a valid size.");

            newSize = newSize.Trim();
            var matchingStocks = cartItem.Product?.Stocks?
                .Where(s => string.Equals(s.Size, newSize, StringComparison.OrdinalIgnoreCase))
                .ToList() ?? new List<Stock>();

            if (matchingStocks.Count > 1)
                return (false, "Inventory configuration error for selected size.");

            var stock = matchingStocks.FirstOrDefault();
            if (stock == null)
                return (false, $"Selected size '{newSize}' is not available.");

            var existingItem = await _cartItemRepository.GetAsync(ci =>
                ci.ProductId == cartItem.ProductId &&
                ci.UserId == userId &&
                ci.Size == stock.Size &&
                ci.Id != cartItemId);

            int targetQuantity;
            try
            {
                targetQuantity = checked((existingItem?.Quantity ?? 0) + cartItem.Quantity);
            }
            catch (OverflowException)
            {
                return (false, "Combined quantity exceeds maximum allowed limit.");
            }

            if (targetQuantity <= 0 || targetQuantity > MaxQuantityPerLine || stock.Quantity < targetQuantity)
                return (false, $"Insufficient stock for size '{stock.Size}'. Only {stock.Quantity} items available.");

            await _transactionManager.ExecuteInTransactionAsync(async _ =>
            {
                if (existingItem != null)
                {
                    existingItem.Quantity = targetQuantity;
                    await _cartItemRepository.UpdateAsync(existingItem);
                    await _cartItemRepository.DeleteAsync(cartItem);
                }
                else
                {
                    cartItem.Size = stock.Size;
                    await _cartItemRepository.UpdateAsync(cartItem);
                }
            });

            return (true, "Size updated successfully.");
        }

        #endregion

        #region Order Processing

        public async Task<CartViewModel> GetCartSummaryAsync(string userId)
        {
            _logger.LogDebug("Preparing cart summary for user {UserId}.", userId);

            var cartItems = await _cartItemRepository.GetAllAsync(
                filter: ci => ci.UserId == userId,
                includeProperties: "Product,Product.Stocks"
            );

            var totals = OrderPricingCalculator.Calculate(cartItems);

            return new CartViewModel
            {
                Items = cartItems,
                OrderHeader = new OrderHeader
                {
                    ApplicationUserId = userId,
                    OrderDate = DateTime.Now,
                    ShippingDate = DateTime.Now.AddDays(3),
                    Subtotal = totals.Subtotal,
                    ShippingFee = totals.ShippingFee,
                    Tax = totals.Tax,
                    OrderTotal = totals.Total,
                    OrderStatus = SD.StatusPending,
                    PaymentStatus = SD.PaymentStatusPending
                }
            };
        }

        public async Task<(bool success, string message, int orderId, string redirectUrl)> ProcessOrderAsync(
            string userId,
            CartViewModel viewModel,
            string selectedPaymentMethod,
            string baseUrl)
        {
            if (string.IsNullOrWhiteSpace(userId))
                return (false, "User is required.", 0, null!);

            _logger.LogInformation("Processing order for user {UserId}.", userId);

            var cartItems = await _cartItemRepository.GetAllAsync(
                filter: ci => ci.UserId == userId,
                includeProperties: "Product,Product.Stocks"
            );

            if (!cartItems.Any())
                return (false, "Cart is empty.", 0, null!);

            // Validate quantities and cumulative stock per (ProductId, Size) before creating order
            foreach (var item in cartItems)
            {
                if (item.Quantity <= 0 || item.Quantity > MaxQuantityPerLine)
                    return (false, "Cart contains an invalid item quantity.", 0, null!);
            }

            var groupedBySku = cartItems
                .GroupBy(ci => (ci.ProductId, Size: ci.Size ?? string.Empty))
                .Select(g => new { g.Key.ProductId, g.Key.Size, TotalQty = g.Sum(x => x.Quantity), First = g.First() });

            foreach (var sku in groupedBySku)
            {
                var matchingStocks = sku.First.Product?.Stocks?
                    .Where(s => s.Size == sku.Size)
                    .ToList() ?? new List<Stock>();

                if (matchingStocks.Count != 1)
                    return (false, $"Inventory record error for {sku.First.Product?.Product_Name ?? "product"} ({sku.Size}).", 0, null!);

                if (matchingStocks[0].Quantity < sku.TotalQty)
                    return (false, $"Insufficient stock for {sku.First.Product?.Product_Name ?? "product"} ({sku.Size}). Only {matchingStocks[0].Quantity} available.", 0, null!);
            }

            var totals = OrderPricingCalculator.Calculate(cartItems);
            var isCredit = string.Equals(selectedPaymentMethod, "credit", StringComparison.OrdinalIgnoreCase);

            var orderHeader = new OrderHeader
            {
                ApplicationUserId = userId,
                OrderDate = DateTime.Now,
                ShippingDate = DateTime.Now.AddDays(3),
                Subtotal = totals.Subtotal,
                ShippingFee = totals.ShippingFee,
                Tax = totals.Tax,
                OrderTotal = totals.Total,
                OrderStatus = SD.StatusPending,
                PaymentStatus = isCredit ? SD.PaymentStatusPending : SD.PaymentStatusDelayedPayment,
                Name = viewModel.OrderHeader.Name,
                PhoneNumber = viewModel.OrderHeader.PhoneNumber,
                StreetAddress = viewModel.OrderHeader.StreetAddress,
                Country = viewModel.OrderHeader.Country,
                PostalCode = viewModel.OrderHeader.PostalCode
            };

            await _transactionManager.ExecuteInTransactionAsync(async _ =>
            {
                await _orderHeaderRepository.CreateAsync(orderHeader);

                foreach (var item in cartItems)
                {
                    await _orderDetailRepository.CreateAsync(new OrderDetail
                    {
                        ProductId = item.ProductId,
                        OrderHeaderId = orderHeader.Id,
                        price = Math.Round(item.Product?.Product_Price ?? 0m, 2, MidpointRounding.AwayFromZero),
                        Count = item.Quantity,
                        Size = item.Size
                    });
                }

                // For Cash on Delivery, clear only the checked-out cart items atomically with order creation
                if (!isCredit)
                {
                    await _cartItemRepository.DeleteRangeAsync(cartItems);
                }
            });

            if (!isCredit)
            {
                return (true, null!, orderHeader.Id, null!);
            }

            // External Stripe call runs OUTSIDE any database transaction
            var domain = string.IsNullOrWhiteSpace(baseUrl) ? "https://localhost" : baseUrl.TrimEnd('/');

            var lineItems = cartItems.Select(item => new PaymentLineItemRequest(
                item.Product?.Product_Name ?? "Product",
                OrderPricingCalculator.ToMinorUnits(Math.Round(item.Product?.Product_Price ?? 0m, 2, MidpointRounding.AwayFromZero)),
                item.Quantity)).ToList();

            if (totals.ShippingFee > 0)
            {
                lineItems.Add(new PaymentLineItemRequest(
                    "Shipping Fee",
                    OrderPricingCalculator.ToMinorUnits(totals.ShippingFee),
                    1));
            }

            if (totals.Tax > 0)
            {
                lineItems.Add(new PaymentLineItemRequest(
                    "Tax",
                    OrderPricingCalculator.ToMinorUnits(totals.Tax),
                    1));
            }

            PaymentSessionResult session;
            try
            {
                session = await _stripePaymentGateway.CreateCheckoutSessionAsync(new PaymentSessionCreateRequest(
                    OrderId: orderHeader.Id,
                    UserId: userId,
                    Currency: "usd",
                    LineItems: lineItems,
                    SuccessUrl: $"{domain}/Customer/Cart/OrderConfirmation/{orderHeader.Id}?session_id={{CHECKOUT_SESSION_ID}}",
                    CancelUrl: $"{domain}/Customer/Cart/Index",
                    IdempotencyKey: $"checkout-session-order-{orderHeader.Id}"));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Stripe session creation failed for order {OrderId}.", orderHeader.Id);
                await _orderHeaderRepository.TryTransitionOrderStatusAsync(
                    orderHeader.Id,
                    SD.StatusPending,
                    SD.StatusCancelled,
                    SD.PaymentStatusRejected);
                return (false, "Unable to initiate Stripe checkout session. Please try again.", 0, null!);
            }

            try
            {
                orderHeader.SessionId = session.SessionId;
                orderHeader.PaymentIntentId = session.PaymentIntentId;
                await _orderHeaderRepository.UpdateAsync(orderHeader);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Stripe session {SessionId} created for order {OrderId}, but local persistence failed.", session.SessionId, orderHeader.Id);
                try
                {
                    await _orderHeaderRepository.TryTransitionOrderStatusAsync(
                        orderHeader.Id,
                        SD.StatusPending,
                        SD.StatusCancelled,
                        SD.PaymentStatusPaymentReviewRequired);
                }
                catch (Exception innerEx)
                {
                    _logger.LogError(innerEx, "Failed to mark order {OrderId} for review after session persistence failure.", orderHeader.Id);
                }

                return (false, "Payment session could not be saved locally. Please try again.", 0, null!);
            }

            return (true, null!, orderHeader.Id, session.CheckoutUrl);
        }

        public async Task<(bool success, string message, OrderHeader orderHeader, List<OrderDetail> orderDetails)> ConfirmOrderAsync(
            int orderId,
            string sessionId,
            string userId)
        {
            if (string.IsNullOrWhiteSpace(userId))
                return (false, "Unauthorized.", null!, null!);

            _logger.LogInformation("Confirming order {OrderId} for user {UserId}.", orderId, userId);

            var orderHeader = await _orderHeaderRepository.GetAsync(
                oh => oh.Id == orderId && oh.ApplicationUserId == userId);

            if (orderHeader == null)
                return (false, "Order not found.", null!, null!);

            var orderDetails = await _orderDetailRepository.GetAllAsync(
                od => od.OrderHeaderId == orderId,
                includeProperties: "Product"
            );

            // Idempotency: an already-confirmed order (including Processing, Shipped, Delivered)
            // returns success without re-deducting stock, while still rejecting mismatched session_id.
            if (OrderStatusTransitions.IsPostConfirmationStatus(orderHeader.OrderStatus) &&
                string.Equals(orderHeader.PaymentStatus, SD.PaymentStatusApproved, StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrWhiteSpace(orderHeader.SessionId) &&
                    !string.IsNullOrWhiteSpace(sessionId) &&
                    !string.Equals(orderHeader.SessionId, sessionId, StringComparison.Ordinal))
                {
                    return (false, "Invalid payment session for this order.", null!, null!);
                }

                return (true, null!, orderHeader, orderDetails);
            }

            if (string.Equals(orderHeader.OrderStatus, SD.StatusCancelled, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(orderHeader.OrderStatus, SD.StatusRefunded, StringComparison.OrdinalIgnoreCase))
            {
                return (false, "This order has been cancelled or refunded.", null!, null!);
            }

            var isCreditOrder = !string.IsNullOrWhiteSpace(orderHeader.SessionId) || !string.IsNullOrWhiteSpace(sessionId);
            if (!isCreditOrder)
            {
                // Cash on delivery confirmation page
                return (true, null!, orderHeader, orderDetails);
            }

            if (string.IsNullOrWhiteSpace(sessionId) ||
                string.IsNullOrWhiteSpace(orderHeader.SessionId) ||
                !string.Equals(orderHeader.SessionId, sessionId, StringComparison.Ordinal))
            {
                _logger.LogWarning("Rejected cross-order or missing Stripe session {SessionId} for order {OrderId}.", sessionId, orderId);
                return (false, "Invalid or mismatched payment session.", null!, null!);
            }

            PaymentSessionDetails session;
            try
            {
                session = await _stripePaymentGateway.GetCheckoutSessionAsync(sessionId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to retrieve Stripe session {SessionId} for order {OrderId}.", sessionId, orderId);
                return (false, "Unable to verify payment with Stripe.", null!, null!);
            }

            var (valid, validationMessage) = ValidatePaidSessionForOrder(orderHeader, session, userId);
            if (!valid)
                return (false, validationMessage, null!, null!);

            return await ConfirmPaidCheckoutSessionAsync(orderHeader, orderDetails, session, userId, refundOnUnexpectedError: true);
        }

        public async Task<WebhookConfirmationResult> ConfirmOrderFromWebhookAsync(
            StripeWebhookEventResult webhookEvent,
            CancellationToken cancellationToken = default)
        {
            if (webhookEvent == null)
                return new WebhookConfirmationResult(WebhookConfirmationOutcome.ValidationRejected, "Webhook event is required.");

            var isSupportedEvent =
                string.Equals(webhookEvent.EventType, "checkout.session.completed", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(webhookEvent.EventType, "checkout.session.async_payment_succeeded", StringComparison.OrdinalIgnoreCase);

            if (!isSupportedEvent)
            {
                _logger.LogInformation("Ignoring unsupported Stripe webhook event {EventType} ({EventId}).", webhookEvent.EventType, webhookEvent.EventId);
                return new WebhookConfirmationResult(WebhookConfirmationOutcome.Ignored, $"Event type '{webhookEvent.EventType}' ignored.");
            }

            if (webhookEvent.ExpectedLivemode.HasValue && webhookEvent.ExpectedLivemode.Value != webhookEvent.Livemode)
            {
                _logger.LogWarning("Rejected Stripe webhook {EventId}: livemode mismatch (expected {Expected}, got {Actual}).",
                    webhookEvent.EventId, webhookEvent.ExpectedLivemode.Value, webhookEvent.Livemode);
                return new WebhookConfirmationResult(WebhookConfirmationOutcome.ValidationRejected, "Stripe environment mismatch.");
            }

            if (!string.Equals(webhookEvent.PaymentStatus, "paid", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogInformation("Ignoring unpaid Stripe session {SessionId} for event {EventType} ({EventId}).",
                    webhookEvent.SessionId, webhookEvent.EventType, webhookEvent.EventId);
                return new WebhookConfirmationResult(WebhookConfirmationOutcome.Ignored, "Checkout session is not paid.");
            }

            if (string.IsNullOrWhiteSpace(webhookEvent.SessionId))
            {
                return new WebhookConfirmationResult(WebhookConfirmationOutcome.ValidationRejected, "Missing Stripe SessionId.");
            }

            try
            {
                // Establish order identity from persisted SessionId first (never trust metadata alone)
                var orderHeader = await _orderHeaderRepository.GetAsync(
                    oh => oh.SessionId == webhookEvent.SessionId,
                    cancellationToken: cancellationToken);

                if (orderHeader == null)
                {
                    if (webhookEvent.Metadata.TryGetValue("orderId", out var metaOrderIdText) &&
                        int.TryParse(metaOrderIdText, out var metaOrderId))
                    {
                        var orderById = await _orderHeaderRepository.GetAsync(oh => oh.Id == metaOrderId, cancellationToken: cancellationToken);
                        if (orderById != null)
                        {
                            // Webhook arrived before CreateCheckoutSessionAsync persisted SessionId locally
                            if (string.IsNullOrWhiteSpace(orderById.SessionId) &&
                                string.Equals(orderById.OrderStatus, SD.StatusPending, StringComparison.OrdinalIgnoreCase) &&
                                string.Equals(orderById.PaymentStatus, SD.PaymentStatusPending, StringComparison.OrdinalIgnoreCase))
                            {
                                var pendingSession = new PaymentSessionDetails(
                                    webhookEvent.SessionId,
                                    webhookEvent.PaymentStatus,
                                    webhookEvent.Currency,
                                    webhookEvent.AmountTotal,
                                    webhookEvent.PaymentIntentId,
                                    webhookEvent.CustomerId,
                                    webhookEvent.Metadata);

                                var (bindingsValid, bindingError) = ValidatePaidSessionBindings(orderById, pendingSession, orderById.ApplicationUserId, requirePersistedSessionMatch: false);
                                if (!bindingsValid)
                                {
                                    _logger.LogWarning("Rejected webhook {EventId} for unpersisted-session order {OrderId}: {Reason}",
                                        webhookEvent.EventId, metaOrderId, bindingError);
                                    return new WebhookConfirmationResult(WebhookConfirmationOutcome.ValidationRejected, bindingError, metaOrderId);
                                }

                                _logger.LogInformation("Webhook {EventId} arrived before SessionId persisted for order {OrderId}; returning transient failure for retry.",
                                    webhookEvent.EventId, metaOrderId);
                                return new WebhookConfirmationResult(WebhookConfirmationOutcome.TransientFailure, "SessionId not yet persisted.", metaOrderId);
                            }

                            _logger.LogWarning("Rejected webhook {EventId}: SessionId {SessionId} does not match persisted SessionId on order {OrderId}.",
                                webhookEvent.EventId, webhookEvent.SessionId, metaOrderId);
                            return new WebhookConfirmationResult(WebhookConfirmationOutcome.ValidationRejected, "SessionId mismatch for order.", metaOrderId);
                        }
                    }

                    _logger.LogWarning("Rejected webhook {EventId}: no order found for SessionId {SessionId}.",
                        webhookEvent.EventId, webhookEvent.SessionId);
                    return new WebhookConfirmationResult(WebhookConfirmationOutcome.ValidationRejected, "Order not found for session.");
                }

                var session = new PaymentSessionDetails(
                    webhookEvent.SessionId,
                    webhookEvent.PaymentStatus,
                    webhookEvent.Currency,
                    webhookEvent.AmountTotal,
                    webhookEvent.PaymentIntentId,
                    webhookEvent.CustomerId,
                    webhookEvent.Metadata);

                var (valid, validationMessage) = ValidatePaidSessionForOrder(orderHeader, session, orderHeader.ApplicationUserId);
                if (!valid)
                {
                    return new WebhookConfirmationResult(WebhookConfirmationOutcome.ValidationRejected, validationMessage, orderHeader.Id);
                }

                if (string.Equals(orderHeader.OrderStatus, SD.StatusRefunded, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(orderHeader.PaymentStatus, SD.PaymentStatusRefunded, StringComparison.OrdinalIgnoreCase))
                {
                    return new WebhookConfirmationResult(WebhookConfirmationOutcome.Handled, "Order has already been refunded.", orderHeader.Id);
                }

                if (string.Equals(orderHeader.PaymentStatus, SD.PaymentStatusRefundPending, StringComparison.OrdinalIgnoreCase))
                {
                    _logger.LogInformation("Order {OrderId} is already in RefundPending state; webhook {EventId} handled without approval.",
                        orderHeader.Id, webhookEvent.EventId);
                    return new WebhookConfirmationResult(WebhookConfirmationOutcome.Handled, "Order is awaiting refund completion.", orderHeader.Id);
                }

                if (string.Equals(orderHeader.OrderStatus, SD.StatusCancelled, StringComparison.OrdinalIgnoreCase))
                {
                    if (string.Equals(orderHeader.PaymentStatus, SD.PaymentStatusPaymentReviewRequired, StringComparison.OrdinalIgnoreCase))
                    {
                        return new WebhookConfirmationResult(WebhookConfirmationOutcome.Handled, "Cancelled order is already flagged for payment review.", orderHeader.Id);
                    }

                    var initialStatus = orderHeader.PaymentStatus ?? SD.PaymentStatusPending;
                    _logger.LogWarning("Valid paid webhook {EventId} arrived for cancelled order {OrderId} (PaymentStatus: {PaymentStatus}); initiating compensating reconciliation.",
                        webhookEvent.EventId, orderHeader.Id, initialStatus);

                    var reconciledStatus = await HandlePaidOrderConfirmationFailureAsync(
                        orderHeader.Id,
                        webhookEvent.PaymentIntentId ?? orderHeader.PaymentIntentId,
                        initialStatus);

                    if (string.Equals(reconciledStatus, SD.PaymentStatusRefundFailed, StringComparison.OrdinalIgnoreCase))
                    {
                        return new WebhookConfirmationResult(WebhookConfirmationOutcome.TransientFailure, "Compensating refund failed temporarily; retry required.", orderHeader.Id);
                    }

                    return new WebhookConfirmationResult(WebhookConfirmationOutcome.Handled, "Late payment for cancelled order reconciled.", orderHeader.Id);
                }

                if (OrderStatusTransitions.IsPostConfirmationStatus(orderHeader.OrderStatus) &&
                    string.Equals(orderHeader.PaymentStatus, SD.PaymentStatusApproved, StringComparison.OrdinalIgnoreCase))
                {
                    return new WebhookConfirmationResult(WebhookConfirmationOutcome.Handled, "Order already confirmed.", orderHeader.Id);
                }

                var orderDetails = await _orderDetailRepository.GetAllAsync(
                    od => od.OrderHeaderId == orderHeader.Id,
                    includeProperties: "Product",
                    cancellationToken: cancellationToken);

                var (success, message, _, _) = await ConfirmPaidCheckoutSessionAsync(
                    orderHeader,
                    orderDetails,
                    session,
                    orderHeader.ApplicationUserId,
                    refundOnUnexpectedError: false,
                    cancellationToken: cancellationToken);

                if (success)
                {
                    return new WebhookConfirmationResult(WebhookConfirmationOutcome.Handled, "Order confirmed via webhook.", orderHeader.Id);
                }

                // Compensating refund for insufficient stock is a handled business outcome
                if (message != null && message.Contains("out of stock", StringComparison.OrdinalIgnoreCase))
                {
                    return new WebhookConfirmationResult(WebhookConfirmationOutcome.Handled, message, orderHeader.Id);
                }

                return new WebhookConfirmationResult(WebhookConfirmationOutcome.TransientFailure, message ?? "Transient failure confirming order.", orderHeader.Id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Transient error processing Stripe webhook event {EventId} for session {SessionId}.",
                    webhookEvent.EventId, webhookEvent.SessionId);
                return new WebhookConfirmationResult(WebhookConfirmationOutcome.TransientFailure, "Transient processing failure.");
            }
        }

        private (bool valid, string message) ValidatePaidSessionForOrder(
            OrderHeader orderHeader,
            PaymentSessionDetails session,
            string expectedUserId)
            => ValidatePaidSessionBindings(orderHeader, session, expectedUserId, requirePersistedSessionMatch: true);

        private (bool valid, string message) ValidatePaidSessionBindings(
            OrderHeader orderHeader,
            PaymentSessionDetails session,
            string expectedUserId,
            bool requirePersistedSessionMatch)
        {
            if (requirePersistedSessionMatch &&
                (string.IsNullOrWhiteSpace(session.SessionId) ||
                 string.IsNullOrWhiteSpace(orderHeader.SessionId) ||
                 !string.Equals(orderHeader.SessionId, session.SessionId, StringComparison.Ordinal)))
            {
                _logger.LogWarning("Rejected mismatched Stripe session {SessionId} for order {OrderId}.", session.SessionId, orderHeader.Id);
                return (false, "Invalid or mismatched payment session.");
            }

            if (!string.IsNullOrWhiteSpace(orderHeader.PaymentIntentId) &&
                !string.IsNullOrWhiteSpace(session.PaymentIntentId) &&
                !string.Equals(orderHeader.PaymentIntentId, session.PaymentIntentId, StringComparison.Ordinal))
            {
                _logger.LogWarning("PaymentIntentId mismatch for order {OrderId}.", orderHeader.Id);
                return (false, "Payment intent mismatch.");
            }

            if (!string.Equals(session.PaymentStatus, "paid", StringComparison.OrdinalIgnoreCase))
            {
                return (false, "Payment has not been completed.");
            }

            if (!string.Equals(session.Currency, "usd", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning("Currency mismatch for order {OrderId}: expected usd, got {Currency}.", orderHeader.Id, session.Currency);
                return (false, "Payment currency mismatch.");
            }

            var expectedCents = OrderPricingCalculator.ToMinorUnits(orderHeader.OrderTotal);
            if (!session.AmountTotal.HasValue || session.AmountTotal.Value != expectedCents)
            {
                _logger.LogWarning("Amount mismatch for order {OrderId}: expected {ExpectedCents}, got {ActualCents}.",
                    orderHeader.Id, expectedCents, session.AmountTotal);
                return (false, "Payment amount mismatch.");
            }

            // Require orderId and userId metadata for newly created sessions; allow missing metadata only for historical orders
            var isHistoricalOrder = orderHeader.OrderDate < new DateTime(2026, 11, 29, 0, 0, 0, DateTimeKind.Local);
            var hasOrderMeta = session.Metadata.TryGetValue("orderId", out var metaOrderId);
            var hasUserMeta = session.Metadata.TryGetValue("userId", out var metaUserId);

            if (!isHistoricalOrder && (!hasOrderMeta || !hasUserMeta))
            {
                _logger.LogWarning("Missing required order/user metadata on Stripe session {SessionId} for order {OrderId}.", session.SessionId, orderHeader.Id);
                return (false, "Payment session metadata is missing.");
            }

            if (hasOrderMeta && !string.Equals(metaOrderId, orderHeader.Id.ToString(), StringComparison.Ordinal))
            {
                _logger.LogWarning("Metadata orderId mismatch for order {OrderId}: got {MetaOrderId}.", orderHeader.Id, metaOrderId);
                return (false, "Payment session does not belong to this order.");
            }

            if (hasUserMeta && !string.Equals(metaUserId, expectedUserId, StringComparison.Ordinal))
            {
                _logger.LogWarning("Metadata userId mismatch for order {OrderId}.", orderHeader.Id);
                return (false, "Payment session does not belong to this user.");
            }

            return (true, string.Empty);
        }

        private async Task<(bool success, string message, OrderHeader orderHeader, List<OrderDetail> orderDetails)> ConfirmPaidCheckoutSessionAsync(
            OrderHeader orderHeader,
            List<OrderDetail> orderDetails,
            PaymentSessionDetails session,
            string userId,
            bool refundOnUnexpectedError,
            CancellationToken cancellationToken = default)
        {
            var orderId = orderHeader.Id;

            // Fetch payment method details OUTSIDE any DB transaction
            PaymentMethodDetailsResult? pmDetails = null;
            if (!string.IsNullOrWhiteSpace(session.PaymentIntentId))
            {
                try
                {
                    pmDetails = await _stripePaymentGateway.GetPaymentMethodDetailsForIntentAsync(session.PaymentIntentId, cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Non-fatal error fetching Stripe payment method details for order {OrderId}.", orderId);
                }
            }

            try
            {
                var confirmed = await _transactionManager.ExecuteInTransactionAsync(async ct =>
                {
                    var claimed = await _orderHeaderRepository.TryTransitionOrderStatusAsync(
                        orderId,
                        SD.StatusPending,
                        SD.StatusApproved,
                        SD.PaymentStatusApproved,
                        paymentDate: DateTime.UtcNow,
                        sessionId: session.SessionId,
                        paymentIntentId: session.PaymentIntentId,
                        cancellationToken: ct);

                    if (!claimed)
                    {
                        var latest = await _orderHeaderRepository.GetAsync(oh => oh.Id == orderId);
                        if (latest != null &&
                            OrderStatusTransitions.IsPostConfirmationStatus(latest.OrderStatus) &&
                            string.Equals(latest.PaymentStatus, SD.PaymentStatusApproved, StringComparison.OrdinalIgnoreCase))
                        {
                            // Concurrent confirmation already succeeded; return idempotently without refunding or deducting twice
                            return latest;
                        }

                        throw new InvalidOperationException("Order is no longer in a confirmable state.");
                    }

                    // Deduct stock in deterministic order to avoid deadlocks
                    var orderedDetails = orderDetails
                        .OrderBy(d => d.ProductId)
                        .ThenBy(d => d.Size)
                        .ToList();

                    foreach (var detail in orderedDetails)
                    {
                        var deducted = await _stockRepository.TryDeductStockAsync(detail.ProductId, detail.Size, detail.Count, ct);
                        if (!deducted)
                        {
                            throw new InsufficientStockException(
                                $"Insufficient stock for Product ID {detail.ProductId} (Size: {detail.Size}).");
                        }
                    }

                    if (pmDetails != null)
                    {
                        var paymentMethod = await _paymentMethodRepository.GetAsync(
                            pm => pm.StripePaymentMethodId == pmDetails.PaymentMethodId);

                        if (paymentMethod == null)
                        {
                            await _paymentMethodRepository.CreateAsync(new PaymentMethod
                            {
                                UserId = userId,
                                StripePaymentMethodId = pmDetails.PaymentMethodId,
                                StripeCustomerId = session.CustomerId,
                                IsDefault = true,
                                CreatedAt = DateTime.UtcNow,
                                CardBrand = pmDetails.CardBrand,
                                Last4 = pmDetails.Last4,
                                ExpMonth = pmDetails.ExpMonth,
                                ExpYear = pmDetails.ExpYear,
                                BillingName = pmDetails.BillingName,
                                PhoneNumber = pmDetails.PhoneNumber,
                                AddressLine1 = pmDetails.AddressLine1,
                                AddressLine2 = pmDetails.AddressLine2,
                                City = pmDetails.City,
                                State = pmDetails.State,
                                PostalCode = pmDetails.PostalCode,
                                Country = pmDetails.Country
                            }, ct);
                        }
                        else
                        {
                            paymentMethod.CardBrand = pmDetails.CardBrand;
                            paymentMethod.Last4 = pmDetails.Last4;
                            paymentMethod.ExpMonth = pmDetails.ExpMonth;
                            paymentMethod.ExpYear = pmDetails.ExpYear;
                            paymentMethod.BillingName = pmDetails.BillingName;
                            paymentMethod.PhoneNumber = pmDetails.PhoneNumber;
                            paymentMethod.AddressLine1 = pmDetails.AddressLine1;
                            paymentMethod.AddressLine2 = pmDetails.AddressLine2;
                            paymentMethod.City = pmDetails.City;
                            paymentMethod.State = pmDetails.State;
                            paymentMethod.PostalCode = pmDetails.PostalCode;
                            paymentMethod.Country = pmDetails.Country;
                            await _paymentMethodRepository.UpdateAsync(paymentMethod, ct);
                        }
                    }

                    // Remove only the checked-out quantities so items/quantities added after checkout began are preserved
                    await RemoveCheckedOutCartQuantitiesAsync(userId, orderDetails, ct);

                    var updated = await _orderHeaderRepository.GetAsync(oh => oh.Id == orderId);
                    return updated ?? orderHeader;
                }, cancellationToken);

                return (true, null!, confirmed, orderDetails);
            }
            catch (InsufficientStockException ex)
            {
                _logger.LogWarning(ex, "Local confirmation failed due to insufficient stock for paid order {OrderId}. Initiating compensating refund.", orderId);
                await HandlePaidOrderConfirmationFailureAsync(orderId, session.PaymentIntentId);
                return (false, "An item in your order went out of stock. A refund has been initiated.", null!, null!);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Local confirmation failed for paid order {OrderId}.", orderId);
                if (refundOnUnexpectedError)
                {
                    await HandlePaidOrderConfirmationFailureAsync(orderId, session.PaymentIntentId);
                }
                return (false, "Order confirmation failed after payment. Please contact support or check your order status.", null!, null!);
            }
        }

        private async Task RemoveCheckedOutCartQuantitiesAsync(
            string userId,
            IEnumerable<OrderDetail> orderDetails,
            CancellationToken cancellationToken)
        {
            var userCartItems = await _cartItemRepository.GetAllAsync(
                filter: ci => ci.UserId == userId,
                cancellationToken: cancellationToken);

            if (!userCartItems.Any())
                return;

            var remainingBySku = orderDetails
                .GroupBy(d => (d.ProductId, Size: d.Size ?? string.Empty))
                .ToDictionary(g => g.Key, g => g.Sum(x => x.Count));

            foreach (var cartItem in userCartItems)
            {
                var key = (cartItem.ProductId, Size: cartItem.Size ?? string.Empty);
                if (!remainingBySku.TryGetValue(key, out var toDeduct) || toDeduct <= 0)
                    continue;

                if (cartItem.Quantity <= toDeduct)
                {
                    remainingBySku[key] = toDeduct - cartItem.Quantity;
                    await _cartItemRepository.DeleteAsync(cartItem, cancellationToken);
                }
                else
                {
                    cartItem.Quantity -= toDeduct;
                    remainingBySku[key] = 0;
                    await _cartItemRepository.UpdateAsync(cartItem, cancellationToken);
                }
            }
        }

        private async Task<string> HandlePaidOrderConfirmationFailureAsync(
            int orderId,
            string? paymentIntentId,
            string expectedInitialPaymentStatus = SD.PaymentStatusPending)
        {
            // Never mark a captured payment as Rejected. Attempt compensating refund safely.
            if (string.IsNullOrWhiteSpace(paymentIntentId))
            {
                await _orderHeaderRepository.TryTransitionPaymentStatusAsync(
                    orderId,
                    expectedInitialPaymentStatus,
                    SD.PaymentStatusPaymentReviewRequired,
                    SD.StatusCancelled);
                return SD.PaymentStatusPaymentReviewRequired;
            }

            var claimedRefund = await _orderHeaderRepository.TryTransitionPaymentStatusAsync(
                orderId,
                expectedInitialPaymentStatus,
                SD.PaymentStatusRefundPending,
                SD.StatusCancelled);

            if (!claimedRefund)
            {
                var latest = await _orderHeaderRepository.GetAsync(oh => oh.Id == orderId);
                return latest?.PaymentStatus ?? SD.PaymentStatusRefundPending;
            }

            var refundResult = await _stripePaymentGateway.CreateRefundAsync(
                paymentIntentId,
                idempotencyKey: $"refund-order-{orderId}-{paymentIntentId}");

            if (refundResult.Succeeded)
            {
                await _orderHeaderRepository.TryTransitionPaymentStatusAsync(
                    orderId,
                    SD.PaymentStatusRefundPending,
                    SD.PaymentStatusRefunded,
                    SD.StatusCancelled);
                return SD.PaymentStatusRefunded;
            }
            else if (refundResult.IsPending)
            {
                await _orderHeaderRepository.TryTransitionPaymentStatusAsync(
                    orderId,
                    SD.PaymentStatusRefundPending,
                    SD.PaymentStatusRefundPending,
                    SD.StatusCancelled);
                return SD.PaymentStatusRefundPending;
            }
            else
            {
                await _orderHeaderRepository.TryTransitionPaymentStatusAsync(
                    orderId,
                    SD.PaymentStatusRefundPending,
                    SD.PaymentStatusRefundFailed,
                    SD.StatusCancelled);
                return SD.PaymentStatusRefundFailed;
            }
        }

        #endregion
    }
}
