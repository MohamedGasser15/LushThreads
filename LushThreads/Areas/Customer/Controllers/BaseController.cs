using LushThreads.Application.ServiceInterfaces;
using LushThreads.Application.Services;
using LushThreads.Application.ViewModels.Common;
using LushThreads.Domain.Entites;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace LushThreads.Web.Areas.Customer.Controllers
{
    [Area("Customer")]
    public class BaseController : Controller
    {
        #region Fields

        protected readonly UserManager<ApplicationUser> _userManager;
        protected readonly IDeviceTrackingService _deviceTrackingService;

        #endregion

        #region Constructor

        public BaseController(
            UserManager<ApplicationUser> userManager,
            IDeviceTrackingService deviceTrackingService)
        {
            _userManager = userManager;
            _deviceTrackingService = deviceTrackingService;
        }

        #endregion

        #region Public Methods (Helpers)

        /// <summary>
        /// Validates email format and checks for common TLDs.
        /// </summary>
        public bool IsValidEmail(string email)
        {
            if (string.IsNullOrWhiteSpace(email))
                return false;

            try
            {
                var mailAddress = new System.Net.Mail.MailAddress(email);
                string[] parts = mailAddress.Host.Split('.');
                if (parts.Length < 2 || parts.Any(string.IsNullOrWhiteSpace))
                    return false;

                string[] commonTlds = { "com", "net", "org", "edu", "gov", "io", "co", "uk", "de", "fr" };
                string lastPart = parts.Last().ToLower();

                if (lastPart.Length < 2 || lastPart.Length > 6 || (!commonTlds.Contains(lastPart) && lastPart.Any(c => !char.IsLetter(c))))
                    return false;

                return mailAddress.Address == email;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Tracks user device information and logs login activity using the device tracking service.
        /// </summary>
        public async Task TrackUserDevice(ApplicationUser user)
        {
            var clientInfo = GetClientRequestInfo();
            var newToken = await _deviceTrackingService.TrackUserDeviceAsync(user, clientInfo);
            PersistDeviceTokenCookie(newToken);
        }

        /// <summary>
        /// Extracts normalized client IP, user-agent, and device token from the current HTTP request.
        /// </summary>
        protected ClientRequestInfo GetClientRequestInfo()
        {
            var rawIp = HttpContext?.Connection.RemoteIpAddress?.ToString();
            var normalizedIp = _deviceTrackingService.NormalizeIpAddress(rawIp);
            var userAgent = HttpContext?.Request.Headers["User-Agent"].ToString();
            var deviceToken = HttpContext?.Request.Cookies["DeviceToken"];
            return new ClientRequestInfo(normalizedIp, userAgent, deviceToken);
        }

        /// <summary>
        /// Persists a newly issued device token in a secure HTTP-only cookie.
        /// </summary>
        protected void PersistDeviceTokenCookie(string? newToken)
        {
            var existingToken = Request?.Cookies["DeviceToken"];
            if (!string.IsNullOrWhiteSpace(newToken) && newToken != existingToken)
            {
                Response?.Cookies.Append("DeviceToken", newToken, new CookieOptions
                {
                    Expires = DateTimeOffset.UtcNow.AddYears(1),
                    HttpOnly = true,
                    Secure = true,
                    SameSite = SameSiteMode.Lax
                });
            }
        }

        /// <summary>
        /// Retrieves client IP address using the device tracking service.
        /// </summary>
        public string GetClientIpAddress()
        {
            return _deviceTrackingService.NormalizeIpAddress(HttpContext?.Connection.RemoteIpAddress?.ToString());
        }

        #endregion
    }
}