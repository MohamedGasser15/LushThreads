using LushThreads.Application.Helpers;
using LushThreads.Application.ServiceInterfaces;
using LushThreads.Domain.Constants;
using LushThreads.Domain.Entites;
using LushThreads.Application.ViewModels.Auth;
using LushThreads.Application.ViewModels.Profile;
using LushThreads.Web.Configurations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;

namespace LushThreads.Web.Areas.Customer.Controllers
{
    [Area("Customer")]
    [Authorize]
    public class ProfileController : BaseController
    {
        #region Fields

        private readonly IProfileService _profileService;
        private readonly IEmailSender _emailSender;
        private readonly IEmailTemplateService _emailTemplateService;
        private readonly ILogger<ProfileController> _logger;
        private readonly IPublicBaseUrlResolver _publicBaseUrlResolver;

        #endregion

        #region Constructor

        /// <summary>
        /// Initializes a new instance of the <see cref="ProfileController"/> class.
        /// </summary>
        /// <param name="profileService">Service for profile operations.</param>
        /// <param name="deviceTrackingService">Service for tracking user devices (passed to base controller).</param>
        /// <param name="userManager">Identity user manager (passed to base controller).</param>
        /// <param name="emailSender">Email sender service.</param>
        /// <param name="emailTemplateService">Service for email templates.</param>
        /// <param name="logger">Logger instance.</param>
        /// <param name="publicBaseUrlResolver">Resolver for trusted public base URLs.</param>
        public ProfileController(
            IProfileService profileService,
            IDeviceTrackingService deviceTrackingService,
            UserManager<ApplicationUser> userManager,
            IEmailSender emailSender,
            IEmailTemplateService emailTemplateService,
            ILogger<ProfileController> logger,
            IPublicBaseUrlResolver publicBaseUrlResolver)
            : base(userManager, deviceTrackingService)
        {
            _profileService = profileService;
            _emailSender = emailSender;
            _emailTemplateService = emailTemplateService;
            _logger = logger;
            _publicBaseUrlResolver = publicBaseUrlResolver;
        }

        #endregion

        #region Profile

        /// <summary>
        /// Displays the user's profile information.
        /// </summary>
        public async Task<IActionResult> Index()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                return Challenge();

            var profile = await _profileService.GetProfileAsync(userId);
            if (profile == null)
                return NotFound();

            return View(profile);
        }

        /// <summary>
        /// Updates the user's name.
        /// </summary>
        [HttpPost]
        public async Task<IActionResult> UpdateName(ProfileViewModel model)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                return Challenge();

            try
            {
                await _profileService.UpdateNameAsync(userId, model.Name);
                TempData["SuccessMessage"] = "Name updated successfully!";
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = ToSafeProfileError(ex, userId, "Unable to update name. Please try again.");
            }
            return RedirectToAction(nameof(Index));
        }

        /// <summary>
        /// Updates the user's email.
        /// </summary>
        [HttpPost]
        public async Task<IActionResult> UpdateEmail(ProfileViewModel model)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                return Challenge();

            try
            {
                await _profileService.UpdateEmailAsync(userId, model.Email);
                TempData["SuccessMessage"] = "Email updated successfully!";
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = ToSafeProfileError(ex, userId, "Unable to update email. Please try again.");
            }
            return RedirectToAction(nameof(Index));
        }

        /// <summary>
        /// Updates the user's phone number.
        /// </summary>
        [HttpPost]
        public async Task<IActionResult> UpdatePhone(ProfileViewModel model)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                return Challenge();

            try
            {
                await _profileService.UpdatePhoneAsync(userId, model.PhoneNumber ?? string.Empty);
                TempData["SuccessMessage"] = "Phone number updated successfully!";
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = ToSafeProfileError(ex, userId, "Unable to update phone number. Please try again.");
            }
            return RedirectToAction(nameof(Index));
        }

        /// <summary>
        /// Updates the user's address.
        /// </summary>
        [HttpPost]
        public async Task<IActionResult> UpdateAddress(ProfileViewModel model)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                return Challenge();

            try
            {
                await _profileService.UpdateAddressAsync(userId, model.Address ?? string.Empty);
                TempData["SuccessMessage"] = "Address updated successfully!";
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = ToSafeProfileError(ex, userId, "Unable to update address. Please try again.");
            }
            return RedirectToAction(nameof(Index));
        }

        /// <summary>
        /// Updates the user's postal code.
        /// </summary>
        [HttpPost]
        public async Task<IActionResult> UpdatePostalCode(ProfileViewModel model)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                return Challenge();

            try
            {
                await _profileService.UpdatePostalCodeAsync(userId, model.PostalCode ?? string.Empty);
                TempData["SuccessMessage"] = "Postal code updated successfully!";
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = ToSafeProfileError(ex, userId, "Unable to update postal code. Please try again.");
            }
            return RedirectToAction(nameof(Index));
        }

        /// <summary>
        /// Updates the user's country.
        /// </summary>
        [HttpPost]
        public async Task<IActionResult> UpdateCountry(ProfileViewModel model)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                return Challenge();

            try
            {
                await _profileService.UpdateCountryAsync(userId, model.Country ?? string.Empty);
                TempData["SuccessMessage"] = "Country updated successfully!";
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = ToSafeProfileError(ex, userId, "Unable to update country. Please try again.");
            }
            return RedirectToAction(nameof(Index));
        }

        #endregion

        #region Security

        /// <summary>
        /// Displays security settings and recent activities.
        /// </summary>
        public async Task<IActionResult> Security()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                return Challenge();

            var model = await _profileService.GetSecurityViewModelAsync(userId);
            if (model == null)
                return NotFound();

            return View(model);
        }

        /// <summary>
        /// Sends email verification code.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendEmailVerificationCode()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                return Challenge();

            try
            {
                await _profileService.GenerateEmailVerificationCodeAsync(userId);
                return RedirectToAction("VerifyEmailCode");
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = ToSafeProfileError(ex, userId, "Unable to send verification code. Please try again.");
                return RedirectToAction("Security");
            }
        }

        /// <summary>
        /// Displays page to input email verification code.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> VerifyEmailCode()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                return Challenge();

            var user = await _userManager.FindByIdAsync(userId);
            if (user == null)
                return NotFound();

            return View(new VerifyEmailCodeViewModel { UserId = user.Id, Email = user.Email ?? string.Empty });
        }

        /// <summary>
        /// Verifies email confirmation code.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> VerifyEmailCode(VerifyEmailCodeViewModel model)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                return Challenge();

            var currentUser = await _userManager.FindByIdAsync(userId);
            if (currentUser == null)
                return NotFound();

            model.UserId = currentUser.Id;
            model.Email = currentUser.Email ?? string.Empty;

            if (!ModelState.IsValid)
            {
                ModelState.AddModelError("Code", "Please enter a valid 6-digit code.");
                return View(model);
            }

            var isValid = await _profileService.VerifyEmailCodeAsync(currentUser.Id, model.Code);

            if (!isValid)
            {
                ModelState.AddModelError("Code", "Invalid or expired verification code.");
                return View(model);
            }

            TempData["SuccessMessage"] = "Email verified successfully!";
            return RedirectToAction("Security");
        }

        /// <summary>
        /// Displays the change password page.
        /// </summary>
        [HttpGet]
        public IActionResult ChangePassword()
        {
            return View(new ChangePasswordViewModel());
        }

        /// <summary>
        /// Processes password change.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                return Challenge();

            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "Unknown";

            try
            {
                await _profileService.ChangePasswordAsync(userId, model.CurrentPassword, model.NewPassword, ipAddress);

                // Send confirmation email with template (original logic)
                var user = await _userManager.FindByIdAsync(userId);
                if (user != null && !string.IsNullOrEmpty(user.Email))
                {
                    var loginLink = _publicBaseUrlResolver.BuildAbsoluteUrl(Request, Url.Action("Login", "Account", new { area = "Customer" }));
                    var deviceName = Request.Headers["User-Agent"].ToString();
                    if (string.IsNullOrWhiteSpace(deviceName)) deviceName = "Unknown Device";
                    var emailBody = _emailTemplateService.GeneratePasswordChangeEmail(user, ipAddress, deviceName, DateTime.UtcNow, loginLink);
                    await _emailSender.SendEmailAsync(user.Email, "Your password has been changed", emailBody);
                }

                TempData["SuccessMessage"] = "Password changed successfully!";
                return RedirectToAction("Security");
            }
            catch (Exception ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
                return View(model);
            }
        }

        /// <summary>
        /// Initiates two-factor authentication setup.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> Enable2FA()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                return Challenge();

            try
            {
                await _profileService.Initiate2FASetupAsync(userId);

                var user = await _userManager.FindByIdAsync(userId);
                return View(new TwoFactorSetupViewModel { Email = user?.Email ?? string.Empty });
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = ex.Message;
                return RedirectToAction("Security");
            }
        }

        /// <summary>
        /// Verifies 2FA code and enables two-factor authentication.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Verify2FACode(string code)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                return Challenge();

            var isValid = await _profileService.VerifyAndEnable2FAAsync(userId, code);

            if (isValid)
            {
                TempData["SuccessMessage"] = "Two-factor authentication enabled successfully!";
            }
            else
            {
                TempData["ErrorMessage"] = "Invalid or expired verification code.";
            }

            return RedirectToAction("Security");
        }

        /// <summary>
        /// Disables two-factor authentication.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Disable2FA()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                return Challenge();

            try
            {
                await _profileService.Disable2FAAsync(userId);
                TempData["SuccessMessage"] = "Two-factor authentication disabled successfully!";
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = ToSafeProfileError(ex, userId, "Unable to disable two-factor authentication. Please try again.");
            }
            return RedirectToAction("Security");
        }

        /// <summary>
        /// Resends 2FA verification code (simply redirects to Enable2FA).
        /// </summary>
        [HttpPost]
        public IActionResult Resend2FACode()
        {
            return RedirectToAction("Enable2FA");
        }

        #endregion

        #region Devices

        /// <summary>
        /// Displays connected devices for the user.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> ManageDevices()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                return Challenge();

            var devices = await _profileService.GetUserDevicesAsync(userId);
            return View(devices);
        }

        /// <summary>
        /// Removes a specific device.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RemoveDevice(string deviceId)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                return Challenge();

            if (!Guid.TryParse(deviceId, out var parsedDeviceId))
            {
                TempData["Error"] = "Invalid device identifier.";
                return RedirectToAction("ManageDevices");
            }

            var currentDeviceToken = Request.Cookies["DeviceToken"] ?? string.Empty;

            try
            {
                await _profileService.RemoveDeviceAsync(userId, parsedDeviceId, currentDeviceToken);
                TempData["Success"] = "Device removed successfully!";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ToSafeProfileError(ex, userId, "Unable to remove device. Please try again.");
            }
            return RedirectToAction("ManageDevices");
        }

        /// <summary>
        /// Removes inactive devices older than 30 days.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RemoveInactiveDevices()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                return Challenge();

            var currentDeviceToken = Request.Cookies["DeviceToken"] ?? string.Empty;

            try
            {
                var count = await _profileService.RemoveInactiveDevicesAsync(userId, currentDeviceToken);
                if (count > 0)
                    TempData["Success"] = $"Removed {count} inactive devices!";
                else
                    TempData["Info"] = "No inactive devices to remove";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ToSafeProfileError(ex, userId, "Unable to remove inactive devices. Please try again.");
            }
            return RedirectToAction("ManageDevices");
        }

        #endregion

        #region Orders

        /// <summary>
        /// Displays paginated user orders.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> Orders(int page = 1, int pageSize = 5)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (userId == null)
                return Challenge();

            var (orders, totalCount) = await _profileService.GetUserOrdersAsync(userId, page, pageSize);

            ViewBag.CurrentPage = page;
            ViewBag.TotalPages = (int)Math.Ceiling(totalCount / (double)pageSize);
            ViewBag.PageSize = pageSize;

            return View(orders);
        }

        /// <summary>
        /// Cancels an order by the user.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelOrder(int id)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                return Challenge();

            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "Unknown";

            try
            {
                await _profileService.CancelOrderAsync(userId, id, ipAddress);

                // Send cancellation email (optional, service doesn't send email)
                var user = await _userManager.FindByIdAsync(userId);
                if (user != null && !string.IsNullOrEmpty(user.Email))
                {
                    var orderLink = _publicBaseUrlResolver.BuildAbsoluteUrl(Request, Url.Action("Orders", "Profile", new { area = "Customer" }));
                    var emailBody = _emailTemplateService.GetOrderCancelledEmail(user, id, orderLink);
                    await _emailSender.SendEmailAsync(user.Email, "Your Order Has Been Cancelled", emailBody);
                }

                TempData["Success"] = $"Order #{id} cancelled successfully";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ToSafeProfileError(ex, userId, "Unable to cancel order. Please try again.");
            }

            return RedirectToAction(nameof(Orders));
        }

        private string ToSafeProfileError(Exception ex, string userId, string fallbackMessage)
        {
            if (ex is OperationCanceledException && HttpContext.RequestAborted.IsCancellationRequested)
            {
                _logger.LogInformation("Profile operation for user {UserId} was cancelled by the client.", userId);
                return "The request was cancelled.";
            }

            if (SafeBusinessError.IsSafeUserMessage(ex))
            {
                _logger.LogWarning(ex, "Profile operation rejected for user {UserId}.", userId);
                return ex.Message;
            }

            _logger.LogError(ex, "Unexpected error in ProfileController for user {UserId}.", userId);
            return fallbackMessage;
        }

        #endregion

        #region Static Pages

        /// <summary>
        /// Displays the payments page.
        /// </summary>
        public IActionResult Payments()
        {
            return View();
        }

        /// <summary>
        /// Displays the contact us page.
        /// </summary>
        public IActionResult ContactUs()
        {
            return View();
        }

        #endregion
    }
}