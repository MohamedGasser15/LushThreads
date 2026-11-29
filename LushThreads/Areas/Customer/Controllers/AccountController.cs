using LushThreads.Application.ServiceInterfaces;
using LushThreads.Domain.Constants;
using LushThreads.Domain.Entites;
using LushThreads.Application.ViewModels.Auth;
using LushThreads.Web.Configurations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Logging;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace LushThreads.Web.Areas.Customer.Controllers
{
    [Area("Customer")]
    [AllowAnonymous]
    public class AccountController : BaseController
    {
        #region Fields

        private readonly IAccountService _accountService;
        private readonly IEmailTemplateService _emailTemplateService;
        private readonly ILogger<AccountController> _logger;
        private readonly IEmailSender _emailSender;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly IPublicBaseUrlResolver _publicBaseUrlResolver;

        #endregion

        #region Constructor

        /// <summary>
        /// Initializes a new instance of the <see cref="AccountController"/> class.
        /// </summary>
        /// <param name="accountService">Service for account operations.</param>
        /// <param name="emailTemplateService">Service for email templates.</param>
        /// <param name="deviceTrackingService">Service for tracking user devices.</param>
        /// <param name="userManager">Identity user manager (passed to base controller).</param>
        /// <param name="emailSender">Email sender service.</param>
        /// <param name="signInManager">Identity sign-in manager.</param>
        /// <param name="logger">Logger instance.</param>
        /// <param name="publicBaseUrlResolver">Resolver for trusted public base URLs.</param>
        public AccountController(
            IAccountService accountService,
            IEmailTemplateService emailTemplateService,
            IDeviceTrackingService deviceTrackingService,
            UserManager<ApplicationUser> userManager,
            IEmailSender emailSender,
            SignInManager<ApplicationUser> signInManager,
            ILogger<AccountController> logger,
            IPublicBaseUrlResolver publicBaseUrlResolver)
            : base(userManager, deviceTrackingService)
        {
            _accountService = accountService;
            _emailTemplateService = emailTemplateService;
            _emailSender = emailSender;
            _signInManager = signInManager;
            _logger = logger;
            _publicBaseUrlResolver = publicBaseUrlResolver;
        }

        #endregion

        #region Login

        [HttpGet]
        public IActionResult Login(string? returnUrl = null)
        {
            ViewData["ReturnUrl"] = returnUrl;
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl = null)
        {
            returnUrl = returnUrl ?? Url.Content("~/");

            if (!ModelState.IsValid)
                return View(model);

            var (success, errorMessage, user, requiresTwoFactor) = await _accountService.ValidateLoginAsync(model.Email, model.Password);

            if (!success)
            {
                TempData["ErrorMessage"] = errorMessage;
                return View(model);
            }

            if (requiresTwoFactor)
            {
                var verificationLink = _publicBaseUrlResolver.BuildAbsoluteUrl(Request, Url.Action("Enter2FACode", "Account"));
                var (twoFactorSent, twoFactorError) = await _accountService.InitiateTwoFactorLoginAsync(user, verificationLink);
                if (!twoFactorSent)
                {
                    TempData["ErrorMessage"] = twoFactorError ?? "Unable to send verification code.";
                    return View(model);
                }

                // Store pending 2FA challenge user in session
                HttpContext.Session.SetString("2FA_User", user.Id);
                HttpContext.Session.SetString("2FA_RememberMe", model.RememberMe.ToString());

                return RedirectToAction("Enter2FACode");
            }

            // Regular login - sign in directly (service will handle)
            var deviceToken = await _accountService.TrackUserDeviceAsync(user, GetClientRequestInfo());
            PersistDeviceTokenCookie(deviceToken);
            await _signInManager.SignInAsync(user, model.RememberMe);
            HttpContext.Session.SetString("lang", user.PreferredLanguage ?? "en");

            var targetUrl = await GetPostLoginRedirectUrlAsync(user, returnUrl);
            return LocalRedirect(targetUrl);
        }

        [HttpGet]
        public IActionResult Enter2FACode()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> Verify2FA(string code)
        {
            var userId = HttpContext.Session.GetString("2FA_User");
            var rememberMe = HttpContext.Session.GetString("2FA_RememberMe") == "True";

            if (string.IsNullOrEmpty(userId))
            {
                TempData["ErrorMessage"] = "Session expired. Please login again.";
                return RedirectToAction("Login");
            }

            var (success, errorMessage, deviceToken) = await _accountService.VerifyTwoFactorCodeAsync(userId, code, rememberMe, GetClientRequestInfo());

            if (!success)
            {
                TempData["ErrorMessage"] = errorMessage;
                return View("Enter2FACode");
            }

            PersistDeviceTokenCookie(deviceToken);

            HttpContext.Session.Remove("2FA_User");
            HttpContext.Session.Remove("2FA_RememberMe");

            var user = await _userManager.FindByIdAsync(userId);
            HttpContext.Session.SetString("lang", user?.PreferredLanguage ?? "en");

            if (user != null)
            {
                var targetUrl = await GetPostLoginRedirectUrlAsync(user, null);
                return LocalRedirect(targetUrl);
            }

            return RedirectToAction("Home", "Home");
        }

        #endregion

        #region Register

        [HttpGet]
        public IActionResult Register(string? returnUrl = null)
        {
            ViewData["ReturnUrl"] = returnUrl;
            return View(new RegisterViewModel { ReturnUrl = returnUrl });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> Register(RegisterViewModel model, string? returnUrl = null)
        {
            returnUrl = returnUrl ?? Url.Content("~/");

            if (!ModelState.IsValid)
                return View(model);

            var (success, errorMessage, user, verificationCode) = await _accountService.RegisterUserAsync(model);

            if (!success)
            {
                ModelState.AddModelError(string.Empty, errorMessage ?? "Registration failed.");
                return View(model);
            }

            // Send verification email
            if (user != null && !string.IsNullOrEmpty(verificationCode))
            {
                var emailBody = _emailTemplateService.GenerateEmailConfirmationEmail(user, verificationCode);
                await _emailSender.SendEmailAsync(user.Email!, "Email Confirmation Code", emailBody);
            }

            return RedirectToAction("VerifyEmailCode", new { userId = user?.Id });
        }

        [HttpGet]
        public async Task<IActionResult> VerifyEmailCode(string userId)
        {
            if (string.IsNullOrWhiteSpace(userId))
                return View("Error");

            var user = await _userManager.FindByIdAsync(userId);
            if (user == null)
                return View("Error");

            return View(new VerifyEmailViewModel { UserId = userId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> VerifyEmailCode(VerifyEmailViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            var (success, errorMessage, user) = await _accountService.ConfirmEmailAsync(model.UserId, model.Code);

            if (!success || user == null)
            {
                ModelState.AddModelError(string.Empty, errorMessage ?? "Invalid or expired code.");
                return View(model);
            }

            // Auto sign in after confirmation
            await _signInManager.SignInAsync(user, isPersistent: false);
            var deviceToken = await _accountService.TrackUserDeviceAsync(user, GetClientRequestInfo());
            PersistDeviceTokenCookie(deviceToken);

            return RedirectToAction("EmailConfirmationSuccess");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> ResendEmailCode(string email)
        {
            var (success, errorMessage, newCode, user) = await _accountService.ResendEmailVerificationCodeAsync(email);

            if (!success)
            {
                TempData["ErrorMessage"] = errorMessage;
                return user != null
                    ? RedirectToAction("VerifyEmailCode", new { userId = user.Id })
                    : RedirectToAction("Login");
            }

            if (user != null && !string.IsNullOrEmpty(newCode))
            {
                var emailBody = _emailTemplateService.GenerateEmailConfirmationEmail(user, newCode);
                await _emailSender.SendEmailAsync(user.Email!, "Email Confirmation Code", emailBody);
                TempData["Message"] = "A new code has been sent to your email.";
                return RedirectToAction("VerifyEmailCode", new { userId = user.Id });
            }

            TempData["Message"] = "If the account exists, a new code has been sent.";
            return RedirectToAction("Login");
        }

        [HttpGet]
        public IActionResult EmailConfirmationSuccess()
        {
            return View();
        }

        #endregion

        #region Forgot Password

        [HttpGet]
        public IActionResult ForgotPassword()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            var (success, errorMessage, user, resetCode) = await _accountService.InitiateForgotPasswordAsync(model.Email);

            if (!success)
            {
                ModelState.AddModelError(string.Empty, errorMessage ?? "Unable to process request.");
                return View(model);
            }

            if (user != null && !string.IsNullOrEmpty(resetCode))
            {
                var verifyLink = _publicBaseUrlResolver.BuildAbsoluteUrl(Request, Url.Action("VerifyResetCode", "Account", new { email = model.Email }));
                var ipAddress = GetClientIpAddress();
                var deviceName = Request.Headers["User-Agent"].ToString();
                if (string.IsNullOrWhiteSpace(deviceName)) deviceName = "Unknown Device";

                var emailBody = _emailTemplateService.GenerateForgotPasswordEmail(user, ipAddress, deviceName, DateTime.UtcNow, resetCode, verifyLink);
                await _emailSender.SendEmailAsync(user.Email!, "Password Reset Code", emailBody);
            }

            return RedirectToAction("VerifyResetCode", new { email = model.Email });
        }

        [HttpGet]
        public IActionResult VerifyResetCode(string email)
        {
            return View(new VerifyCodeViewModel { Email = email });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> VerifyResetCode(VerifyCodeViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            var (success, errorMessage, email, resetToken) = await _accountService.VerifyResetCodeAsync(model.Email, model.Code);

            if (!success || string.IsNullOrEmpty(resetToken))
            {
                ModelState.AddModelError(string.Empty, errorMessage ?? "Invalid or expired code.");
                return View(model);
            }

            return RedirectToAction("ResetPassword", new { email, token = resetToken });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> ResendResetCode(string email)
        {
            var (success, errorMessage, user, newCode) = await _accountService.ResendPasswordResetCodeAsync(email);

            if (!success)
            {
                TempData["ErrorMessage"] = errorMessage;
                return RedirectToAction("VerifyResetCode", new { email });
            }

            if (user != null && !string.IsNullOrEmpty(newCode))
            {
                var verifyLink = _publicBaseUrlResolver.BuildAbsoluteUrl(Request, Url.Action("VerifyResetCode", "Account", new { email }));
                var ipAddress = GetClientIpAddress();
                var deviceName = Request.Headers["User-Agent"].ToString();
                if (string.IsNullOrWhiteSpace(deviceName)) deviceName = "Unknown Device";

                var emailBody = _emailTemplateService.GenerateForgotPasswordEmail(user, ipAddress, deviceName, DateTime.UtcNow, newCode, verifyLink);
                await _emailSender.SendEmailAsync(user.Email!, "Password Reset Code", emailBody);
            }

            TempData["Message"] = "A new code has been sent to your email.";
            return RedirectToAction("VerifyResetCode", new { email });
        }

        [HttpGet]
        public IActionResult ResetPassword(string email, string token)
        {
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(token))
            {
                TempData["ErrorMessage"] = "Invalid or expired password reset link.";
                return RedirectToAction("ForgotPassword");
            }

            return View(new ResetPasswordViewModel { Email = email, Token = token });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            var (success, errorMessage) = await _accountService.ResetPasswordAsync(model.Email, model.Token, model.NewPassword);

            if (!success)
            {
                ModelState.AddModelError(string.Empty, errorMessage ?? "Failed to reset password.");
                return View(model);
            }

            return RedirectToAction("ResetPasswordConfirmation");
        }

        [HttpGet]
        public IActionResult ResetPasswordConfirmation()
        {
            return View();
        }

        #endregion

        #region External Login

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ExternalLogin(string provider, string? returnUrl = null, bool isPopup = false, bool rememberMe = false)
        {
            var redirectUrl = Url.Action("ExternalLoginCallback", "Account", new { returnUrl, isPopup, rememberMe });
            var properties = _signInManager.ConfigureExternalAuthenticationProperties(provider, redirectUrl);
            properties.IsPersistent = rememberMe;
            return Challenge(properties, provider);
        }

        [HttpGet]
        public async Task<IActionResult> ExternalLoginCallback(string? returnUrl = null, string? remoteError = null, bool isPopup = false, bool rememberMe = false)
        {
            returnUrl = returnUrl ?? Url.Content("~/");

            var (success, errorMessage, user, provider, callbackReturnUrl) = await _accountService.HandleExternalLoginCallbackAsync(returnUrl, remoteError, rememberMe);

            if (!success || user == null)
            {
                TempData["ErrorMessage"] = errorMessage ?? "External login failed.";
                if (isPopup)
                {
                    return PopupCallbackResult("external-login-error", Url.Action("Login", "Account") ?? "/Customer/Account/Login");
                }
                return RedirectToAction("Login");
            }

            var deviceToken = await _accountService.TrackUserDeviceAsync(user, GetClientRequestInfo());
            PersistDeviceTokenCookie(deviceToken);
            var safeReturnUrl = await GetPostLoginRedirectUrlAsync(user, callbackReturnUrl);

            if (isPopup)
            {
                return PopupCallbackResult("external-login-success", safeReturnUrl);
            }

            return LocalRedirect(safeReturnUrl);
        }

        private async Task<string> GetPostLoginRedirectUrlAsync(ApplicationUser user, string? returnUrl)
        {
            if (!string.IsNullOrEmpty(returnUrl) && returnUrl != "/" && returnUrl != "~/" && Url.IsLocalUrl(returnUrl))
            {
                return returnUrl;
            }

            if (await _userManager.IsInRoleAsync(user, SD.Admin))
            {
                return Url.Action("Index", "Analytics", new { area = "Admin" }) ?? "/Admin/Analytics";
            }

            return Url.Content("~/");
        }

        private ContentResult PopupCallbackResult(string messageType, string redirectUrl)
        {
            var safeJsonUrl = System.Text.Json.JsonSerializer.Serialize(redirectUrl ?? "/");
            var safeJsonType = System.Text.Json.JsonSerializer.Serialize(messageType);
            var html = $@"<!DOCTYPE html>
<html>
<head><title>Signing in...</title></head>
<body>
<script>
(function() {{
    var payload = {{ type: {safeJsonType}, redirectUrl: {safeJsonUrl} }};
    if (window.opener && !window.opener.closed) {{
        window.opener.postMessage(payload, window.location.origin);
        window.close();
    }} else {{
        window.location.href = {safeJsonUrl};
    }}
}})();
</script>
</body>
</html>";
            return Content(html, "text/html");
        }

        #endregion

        #region Logout

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await _accountService.LogoutAsync();
            return RedirectToAction("Home", "Home");
        }

        #endregion

        #region Email Sender ( IEmailSender)


        #endregion
    }
}