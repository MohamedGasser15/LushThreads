using LushThreads.Application.Helpers;
using LushThreads.Application.ServiceInterfaces;
using LushThreads.Domain.Constants;
using LushThreads.Domain.Entites;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using System;
using System.Threading.Tasks;

namespace LushThreads.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    [Authorize(Roles = SD.Admin)]
    public class OrderController : Controller
    {
        #region Fields

        private readonly IOrderService _orderService;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly ILogger<OrderController> _logger;

        #endregion

        #region Constructor

        public OrderController(
            IOrderService orderService,
            UserManager<ApplicationUser> userManager,
            ILogger<OrderController> logger)
        {
            _orderService = orderService;
            _userManager = userManager;
            _logger = logger;
        }

        #endregion

        #region Actions

        /// <summary>
        /// Displays the list of all orders.
        /// </summary>
        public async Task<IActionResult> Index()
        {
            var orders = await _orderService.GetAllOrdersAsync();
            return View(orders);
        }

        /// <summary>
        /// Displays order details.
        /// </summary>
        public async Task<IActionResult> Details(int id)
        {
            var orderVM = await _orderService.GetOrderDetailsAsync(id);
            if (orderVM == null || orderVM.OrderHeader == null)
                return NotFound();

            return View(orderVM);
        }

        /// <summary>
        /// Updates customer information.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateCustomerInfo(int orderId, string name, string phoneNumber)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return NotFound();

            try
            {
                await _orderService.UpdateCustomerInfoAsync(orderId, name, phoneNumber, user.Id, GetClientIpAddress());
                TempData["Success"] = "Customer information updated successfully!";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ToSafeOrderError(ex, orderId, "Unable to update customer information. Please try again.");
            }

            return RedirectToAction(nameof(Details), new { id = orderId });
        }

        /// <summary>
        /// Updates shipping information.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateShippingInfo(int orderId, string streetAddress, string country, string postalCode)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return NotFound();

            try
            {
                await _orderService.UpdateShippingInfoAsync(orderId, streetAddress, country, postalCode, user.Id, GetClientIpAddress());
                TempData["Success"] = "Shipping information updated successfully!";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ToSafeOrderError(ex, orderId, "Unable to update shipping information. Please try again.");
            }

            return RedirectToAction(nameof(Details), new { id = orderId });
        }

        /// <summary>
        /// Updates tracking information.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateTracking(int id, string trackingNumber, string carrier)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return NotFound();

            try
            {
                await _orderService.UpdateTrackingInfoAsync(id, trackingNumber, carrier, user.Id, GetClientIpAddress());
                TempData["Success"] = "Tracking information updated successfully!";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ToSafeOrderError(ex, id, "Unable to update tracking information. Please try again.");
            }

            return RedirectToAction(nameof(Details), new { id });
        }

        /// <summary>
        /// Approves an order.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Approve(int id, string? returnUrl = null)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return NotFound();

            try
            {
                await _orderService.ApproveOrderAsync(id, user.Id, GetClientIpAddress());
                TempData["Success"] = $"Order #{id} approved successfully!";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ToSafeOrderError(ex, id, "Order approval failed. Please try again.");
            }

            return Redirect(GetSafeLocalRedirect(returnUrl, Url.Action(nameof(Index)) ?? "/Admin/Order"));
        }

        /// <summary>
        /// Cancels an order.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancel(int id, string? returnUrl = null)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return NotFound();

            try
            {
                await _orderService.CancelOrderAsync(id, user.Id, GetClientIpAddress());
                TempData["Success"] = $"Order #{id} cancelled successfully!";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ToSafeOrderError(ex, id, "Order cancellation failed. Please try again.");
            }

            return Redirect(GetSafeLocalRedirect(returnUrl, Url.Action(nameof(Details), new { id }) ?? "/Admin/Order"));
        }

        /// <summary>
        /// Retries a failed or pending Stripe refund for an already-cancelled order.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RetryRefund(int id, string? returnUrl = null)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return NotFound();

            try
            {
                var refunded = await _orderService.RetryRefundAsync(id, user.Id, GetClientIpAddress());
                if (refunded)
                    TempData["Success"] = $"Refund for Order #{id} completed successfully!";
                else
                    TempData["Info"] = $"Refund for Order #{id} was submitted and is still pending with Stripe.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ToSafeOrderError(ex, id, "Refund retry failed. Please try again.");
            }

            return Redirect(GetSafeLocalRedirect(returnUrl, Url.Action(nameof(Details), new { id }) ?? "/Admin/Order"));
        }

        /// <summary>
        /// Marks an order as shipped.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ShipOrder(int id)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return NotFound();

            try
            {
                await _orderService.ShipOrderAsync(id, user.Id, GetClientIpAddress());
                TempData["Success"] = $"Order #{id} shipped successfully!";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ToSafeOrderError(ex, id, "Unable to ship order. Please try again.");
            }

            return RedirectToAction(nameof(Index));
        }

        /// <summary>
        /// Marks an order as delivered.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkAsDelivered(int id, string? returnUrl = null)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return NotFound();

            try
            {
                await _orderService.DeliverOrderAsync(id, user.Id, GetClientIpAddress());
                TempData["Success"] = $"Order #{id} delivered successfully!";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ToSafeOrderError(ex, id, "Unable to mark order as delivered. Please try again.");
            }

            return Redirect(GetSafeLocalRedirect(returnUrl, Url.Action(nameof(Index)) ?? "/Admin/Order"));
        }

        /// <summary>
        /// Removes cancelled or refunded orders.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RemoveCanceledRefundedOrders(int id, string? returnUrl = null)
        {
            try
            {
                await _orderService.RemoveCanceledOrRefundedOrderAsync(id, returnUrl);
                TempData["Success"] = $"Successfully removed order #{id}!";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ToSafeOrderError(ex, id, "Unable to remove order. Please try again.");
            }

            if (!string.IsNullOrEmpty(returnUrl) && returnUrl.Contains("/Order/Details/"))
                return RedirectToAction(nameof(Index));

            return Redirect(GetSafeLocalRedirect(returnUrl, Url.Action(nameof(Index)) ?? "/Admin/Order"));
        }

        private string GetClientIpAddress() =>
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? "Unknown";

        private string ToSafeOrderError(Exception ex, int orderId, string fallbackMessage)
        {
            if (ex is OperationCanceledException && HttpContext.RequestAborted.IsCancellationRequested)
            {
                _logger.LogInformation("Order operation for OrderId {OrderId} was cancelled by the client.", orderId);
                return "The request was cancelled.";
            }

            if (SafeBusinessError.IsSafeUserMessage(ex))
            {
                _logger.LogWarning(ex, "Order operation rejected for OrderId {OrderId}.", orderId);
                return ex.Message;
            }

            _logger.LogError(ex, "Unexpected error processing OrderId {OrderId}.", orderId);
            return fallbackMessage;
        }

        private string GetSafeLocalRedirect(string? returnUrl, string fallback) =>
            !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : fallback;

        #endregion
    }
}