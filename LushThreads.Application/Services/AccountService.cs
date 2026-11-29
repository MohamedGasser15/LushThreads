using LushThreads.Application.Interfaces;
using LushThreads.Application.ServiceInterfaces;
using LushThreads.Application.ViewModels.Auth;
using LushThreads.Application.ViewModels.Common;
using LushThreads.Domain.Constants;
using LushThreads.Domain.Entites;
using LushThreads.Domain.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Extensions.Logging;
using System.Security.Claims;
using System.Text.RegularExpressions;

namespace LushThreads.Application.Services
{
    /// <summary>
    /// Service for account management operations.
    /// Implements <see cref="IAccountService"/>.
    /// </summary>
    public class AccountService : IAccountService
    {
        #region Fields

        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly IEmailSender _emailSender;
        private readonly IEmailTemplateService _emailTemplateService;
        private readonly ISecurityActivityRepository _securityActivityRepository;
        private readonly IUserDeviceRepository _userDeviceRepository;
        private readonly IOtpService _otpService;
        private readonly ILogger<AccountService> _logger;

        #endregion

        #region Constructor

        public AccountService(
            UserManager<ApplicationUser> userManager,
            SignInManager<ApplicationUser> signInManager,
            RoleManager<IdentityRole> roleManager,
            IEmailSender emailSender,
            IEmailTemplateService emailTemplateService,
            ISecurityActivityRepository securityActivityRepository,
            IUserDeviceRepository userDeviceRepository,
            IOtpService otpService,
            ILogger<AccountService> logger)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _roleManager = roleManager;
            _emailSender = emailSender;
            _emailTemplateService = emailTemplateService;
            _securityActivityRepository = securityActivityRepository;
            _userDeviceRepository = userDeviceRepository;
            _otpService = otpService;
            _logger = logger;
        }

        #endregion

        #region Private Helpers

        private static string GetDeviceName(string? userAgent)
        {
            return string.IsNullOrWhiteSpace(userAgent) ? "Unknown Device" : userAgent[..Math.Min(userAgent.Length, 120)];
        }

        #endregion

        #region Login & 2FA

        public async Task<(bool success, string errorMessage, ApplicationUser user, bool requiresTwoFactor)> ValidateLoginAsync(string email, string password)
        {
            _logger.LogDebug("Validating login for email {Email}", email);

            var user = await _userManager.FindByEmailAsync(email);
            if (user == null)
                return (false, "Invalid email or password.", null!, false);

            var isDemoAdmin = SD.IsDemoAdmin(user.Email);

            if (!isDemoAdmin && await _userManager.IsLockedOutAsync(user))
                return (false, "Your account is locked. Please try again later.", null!, false);

            var passwordValid = await _userManager.CheckPasswordAsync(user, password);
            if (!passwordValid)
            {
                if (!isDemoAdmin)
                {
                    await _userManager.AccessFailedAsync(user);
                    if (await _userManager.IsLockedOutAsync(user))
                        return (false, "Your account is locked due to multiple failed attempts. Please try again later.", null!, false);
                }
                return (false, "Invalid email or password.", null!, false);
            }

            if (!isDemoAdmin)
            {
                await _userManager.ResetAccessFailedCountAsync(user);
            }

            var requiresTwoFactor = await _userManager.GetTwoFactorEnabledAsync(user);
            return (true, string.Empty, user, requiresTwoFactor);
        }

        public async Task<(bool success, string? errorMessage)> InitiateTwoFactorLoginAsync(ApplicationUser user, string verificationLink)
        {
            _logger.LogInformation("Initiating 2FA login for user {UserId}", user.Id);

            var otpResult = await _otpService.GenerateOtpAsync(user.Id, OtpPurpose.TwoFactorAuthentication, user.Email);
            if (!otpResult.Success || string.IsNullOrEmpty(otpResult.Code))
                return (false, otpResult.ErrorMessage ?? "Unable to generate 2FA code.");

            var emailBody = _emailTemplateService.Generate2FACodeEmail(user, otpResult.Code, verificationLink);
            await _emailSender.SendEmailAsync(user.Email!, "Login Verification Code", emailBody);

            return (true, null);
        }

        public async Task<(bool success, string? errorMessage, string? deviceToken)> VerifyTwoFactorCodeAsync(string userId, string code, bool rememberMe, ClientRequestInfo clientInfo)
        {
            _logger.LogInformation("Verifying 2FA code for user {UserId}", userId);

            var user = await _userManager.FindByIdAsync(userId);
            if (user == null)
                return (false, "User not found.", null);

            var verifyResult = await _otpService.VerifyOtpAsync(user.Id, OtpPurpose.TwoFactorAuthentication, code, user.Email);
            if (!verifyResult.Success)
                return (false, verifyResult.ErrorMessage ?? "Invalid or expired verification code.", null);

            await _signInManager.SignInAsync(user, rememberMe);
            var deviceToken = await TrackUserDeviceAsync(user, clientInfo);

            return (true, null, deviceToken);
        }

        #endregion

        #region Registration

        public async Task<(bool success, string? errorMessage, ApplicationUser? user, string? verificationCode)> RegisterUserAsync(RegisterViewModel model)
        {
            _logger.LogInformation("Registering new user with email {Email}", model.Email);

            if (string.IsNullOrWhiteSpace(model.Name) || model.Name.Length < 3)
                return (false, "Name must be at least 3 characters long.", null, null);

            if (!Regex.IsMatch(model.Name, @"^[a-zA-Z\s]+$"))
                return (false, "Name can only contain letters and spaces.", null, null);

            var existingUserByEmail = await _userManager.FindByEmailAsync(model.Email);
            if (existingUserByEmail != null)
                return (false, "This email is already registered.", null, null);

            var user = new ApplicationUser
            {
                UserName = model.Email,
                Email = model.Email,
                Name = model.Name
            };

            var createResult = await _userManager.CreateAsync(user, model.Password);
            if (!createResult.Succeeded)
                return (false, string.Join(", ", createResult.Errors.Select(e => e.Description)), null, null);

            await _userManager.AddToRoleAsync(user, SD.User);

            var otpResult = await _otpService.GenerateOtpAsync(user.Id, OtpPurpose.EmailVerification, user.Email);
            if (!otpResult.Success || string.IsNullOrEmpty(otpResult.Code))
                return (false, otpResult.ErrorMessage ?? "Failed to generate verification code.", user, null);

            return (true, null, user, otpResult.Code);
        }

        public async Task<(bool success, string? errorMessage, ApplicationUser? user)> ConfirmEmailAsync(string userId, string code)
        {
            _logger.LogInformation("Confirming email for user {UserId}", userId);

            var user = await _userManager.FindByIdAsync(userId);
            if (user == null)
                return (false, "Invalid or expired code.", null);

            var verifyResult = await _otpService.VerifyOtpAsync(user.Id, OtpPurpose.EmailVerification, code, user.Email);
            if (!verifyResult.Success)
                return (false, verifyResult.ErrorMessage ?? "Invalid or expired code.", null);

            var token = await _userManager.GenerateEmailConfirmationTokenAsync(user);
            var result = await _userManager.ConfirmEmailAsync(user, token);
            if (!result.Succeeded)
                return (false, "Failed to confirm email.", null);

            return (true, null, user);
        }

        public async Task<(bool success, string? errorMessage, string? newCode, ApplicationUser? user)> ResendEmailVerificationCodeAsync(string email)
        {
            _logger.LogInformation("Resending email verification code to {Email}", email);

            var user = await _userManager.FindByEmailAsync(email);
            if (user == null)
                return (false, "If the account exists, a verification code has been sent.", null, null);

            var otpResult = await _otpService.GenerateOtpAsync(user.Id, OtpPurpose.EmailVerification, user.Email);
            if (!otpResult.Success)
                return (false, otpResult.ErrorMessage, null, user);

            return (true, null, otpResult.Code, user);
        }

        #endregion

        #region Password Management

        public async Task<(bool success, string? errorMessage, ApplicationUser? user, string? resetCode)> InitiateForgotPasswordAsync(string email)
        {
            _logger.LogInformation("Initiating forgot password for {Email}", email);

            if (SD.IsDemoAdmin(email))
                return (false, SD.DemoAdminProtectedMessage, null, null);

            var user = await _userManager.FindByEmailAsync(email);
            if (user == null)
            {
                // Prevent account enumeration: return success without generating/sending OTP
                return (true, null, null, null);
            }

            var otpResult = await _otpService.GenerateOtpAsync(user.Id, OtpPurpose.PasswordReset, user.Email);
            if (!otpResult.Success)
                return (false, otpResult.ErrorMessage, null, null);

            return (true, null, user, otpResult.Code);
        }

        public async Task<(bool success, string? errorMessage, string? email, string? resetToken)> VerifyResetCodeAsync(string email, string code)
        {
            _logger.LogDebug("Verifying reset code for {Email}", email);

            if (SD.IsDemoAdmin(email))
                return (false, SD.DemoAdminProtectedMessage, null, null);

            var user = await _userManager.FindByEmailAsync(email);
            if (user == null)
                return (false, "Invalid or expired code.", null, null);

            var verifyResult = await _otpService.VerifyOtpAsync(user.Id, OtpPurpose.PasswordReset, code, user.Email);
            if (!verifyResult.Success)
                return (false, verifyResult.ErrorMessage ?? "Invalid or expired code.", null, null);

            var resetToken = await _userManager.GeneratePasswordResetTokenAsync(user);
            return (true, null, user.Email, resetToken);
        }

        public async Task<(bool success, string? errorMessage)> ResetPasswordAsync(string email, string token, string newPassword)
        {
            _logger.LogInformation("Resetting password for {Email}", email);

            if (SD.IsDemoAdmin(email))
                return (false, SD.DemoAdminProtectedMessage);

            if (string.IsNullOrWhiteSpace(token))
                return (false, "Invalid or expired password reset token.");

            var user = await _userManager.FindByEmailAsync(email);
            if (user == null)
                return (false, "Invalid password reset request.");

            var result = await _userManager.ResetPasswordAsync(user, token, newPassword);
            if (!result.Succeeded)
                return (false, string.Join(", ", result.Errors.Select(e => e.Description)));

            await _userManager.UpdateSecurityStampAsync(user);
            await _otpService.InvalidateActiveOtpsAsync(user.Id, OtpPurpose.PasswordReset);

            var activity = new SecurityActivity
            {
                UserId = user.Id,
                ActivityType = "PasswordChange",
                Description = "Password changed via forgot password",
                IpAddress = "Unknown"
            };
            await _securityActivityRepository.CreateAsync(activity);

            return (true, null);
        }

        public async Task<(bool success, string? errorMessage, ApplicationUser? user, string? newCode)> ResendPasswordResetCodeAsync(string email)
        {
            _logger.LogInformation("Resending password reset code to {Email}", email);

            if (SD.IsDemoAdmin(email))
                return (false, SD.DemoAdminProtectedMessage, null, null);

            var user = await _userManager.FindByEmailAsync(email);
            if (user == null)
                return (true, null, null, null);

            var otpResult = await _otpService.GenerateOtpAsync(user.Id, OtpPurpose.PasswordReset, user.Email);
            if (!otpResult.Success)
                return (false, otpResult.ErrorMessage, null, null);

            return (true, null, user, otpResult.Code);
        }

        #endregion

        #region External Login

        public async Task<(bool success, string errorMessage, ApplicationUser user, string provider, string returnUrl)> HandleExternalLoginCallbackAsync(string returnUrl, string? remoteError, bool isPersistent = false)
        {
            if (remoteError != null)
                return (false, $"Error from {remoteError} provider.", null!, null!, null!);

            var info = await _signInManager.GetExternalLoginInfoAsync();
            if (info == null)
                return (false, "Unable to retrieve login information.", null!, null!, null!);

            var effectiveIsPersistent = (info.AuthenticationProperties?.IsPersistent == true) || isPersistent;

            var user = await _userManager.FindByLoginAsync(info.LoginProvider, info.ProviderKey);
            if (user != null)
            {
                if (SD.IsDemoAdmin(user.Email))
                    return (false, SD.DemoAdminProtectedMessage, null!, null!, null!);

                var signInResult = await _signInManager.ExternalLoginSignInAsync(info.LoginProvider, info.ProviderKey, isPersistent: effectiveIsPersistent, bypassTwoFactor: false);
                if (signInResult.Succeeded)
                {
                    await _signInManager.UpdateExternalAuthenticationTokensAsync(info);
                    return (true, string.Empty, user, info.LoginProvider, returnUrl);
                }

                if (signInResult.RequiresTwoFactor)
                    return (false, "Two-factor authentication is required for this account. Please sign in with your email and password.", null!, null!, null!);

                if (signInResult.IsLockedOut)
                    return (false, "Your account is locked. Please try again later.", null!, null!, null!);

                return (false, "External login failed.", null!, null!, null!);
            }

            var email = info.Principal.FindFirstValue(ClaimTypes.Email);
            if (string.IsNullOrWhiteSpace(email))
                return (false, "Email not provided by external provider.", null!, null!, null!);

            if (SD.IsDemoAdmin(email))
                return (false, SD.DemoAdminProtectedMessage, null!, null!, null!);

            var name = info.Principal.FindFirstValue(ClaimTypes.Name)
                       ?? info.Principal.FindFirstValue(ClaimTypes.GivenName)
                       ?? email.Split('@')[0];

            var existingUser = await _userManager.FindByEmailAsync(email);
            if (existingUser != null)
            {
                if (await _userManager.IsLockedOutAsync(existingUser))
                    return (false, "Your account is locked. Please try again later.", null!, null!, null!);

                if (await _userManager.GetTwoFactorEnabledAsync(existingUser))
                    return (false, "Two-factor authentication is enabled on this account. Please sign in with your password.", null!, null!, null!);

                var addExistingLoginResult = await _userManager.AddLoginAsync(existingUser, info);
                if (!addExistingLoginResult.Succeeded)
                    return (false, string.Join(", ", addExistingLoginResult.Errors.Select(e => e.Description)), null!, null!, null!);

                if (!existingUser.EmailConfirmed)
                {
                    existingUser.EmailConfirmed = true;
                    await _userManager.UpdateAsync(existingUser);
                }

                await _signInManager.SignInAsync(existingUser, isPersistent: effectiveIsPersistent);
                await _signInManager.UpdateExternalAuthenticationTokensAsync(info);
                return (true, string.Empty, existingUser, info.LoginProvider, returnUrl);
            }

            var newUser = new ApplicationUser
            {
                Name = name,
                Email = email,
                UserName = email,
                EmailConfirmed = true
            };

            var createResult = await _userManager.CreateAsync(newUser);
            if (!createResult.Succeeded)
                return (false, string.Join(", ", createResult.Errors.Select(e => e.Description)), null!, null!, null!);

            await _userManager.AddToRoleAsync(newUser, SD.User);

            var addLoginResult = await _userManager.AddLoginAsync(newUser, info);
            if (!addLoginResult.Succeeded)
                return (false, string.Join(", ", addLoginResult.Errors.Select(e => e.Description)), null!, null!, null!);

            await _signInManager.SignInAsync(newUser, isPersistent: effectiveIsPersistent);
            await _signInManager.UpdateExternalAuthenticationTokensAsync(info);

            return (true, string.Empty, newUser, info.LoginProvider, returnUrl);
        }

        #endregion

        #region Utilities

        public async Task<string> TrackUserDeviceAsync(ApplicationUser user, ClientRequestInfo clientInfo)
        {
            var deviceToken = string.IsNullOrWhiteSpace(clientInfo.DeviceToken)
                ? Guid.NewGuid().ToString()
                : clientInfo.DeviceToken;

            var userAgent = clientInfo.UserAgent ?? string.Empty;
            var ipAddress = clientInfo.ClientIpAddress;

            var existingDevice = await _userDeviceRepository.GetAsync(d => d.DeviceToken == deviceToken);
            if (existingDevice != null)
            {
                existingDevice.LastLoginDate = DateTime.UtcNow;
                await _userDeviceRepository.UpdateAsync(existingDevice);
            }
            else
            {
                var newDevice = new UserDevice
                {
                    UserId = user.Id,
                    DeviceToken = deviceToken,
                    DeviceName = GetDeviceName(userAgent),
                    Browser = userAgent,
                    IpAddress = ipAddress,
                    LastLoginDate = DateTime.UtcNow
                };
                await _userDeviceRepository.CreateAsync(newDevice);
            }

            return deviceToken;
        }

        public async Task LogoutAsync()
        {
            await _signInManager.SignOutAsync();
        }

        #endregion
    }
}
