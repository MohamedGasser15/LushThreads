using LushThreads.Domain.Entites;
using LushThreads.Application.ViewModels.Auth;
using LushThreads.Application.ViewModels.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace LushThreads.Application.ServiceInterfaces
{
    /// <summary>
    /// Service interface for account-related operations.
    /// </summary>
    public interface IAccountService
    {
        #region Login & 2FA

        /// <summary>
        /// Validates user credentials for login.
        /// </summary>
        Task<(bool success, string errorMessage, ApplicationUser user, bool requiresTwoFactor)> ValidateLoginAsync(string email, string password);

        /// <summary>
        /// Initiates 2FA login process by generating an OTP and sending verification email.
        /// </summary>
        Task<(bool success, string? errorMessage)> InitiateTwoFactorLoginAsync(ApplicationUser user, string verificationLink);

        /// <summary>
        /// Verifies 2FA code and signs in the user.
        /// </summary>
        Task<(bool success, string? errorMessage, string? deviceToken)> VerifyTwoFactorCodeAsync(string userId, string code, bool rememberMe, ClientRequestInfo clientInfo);

        #endregion

        #region Registration

        /// <summary>
        /// Registers a new user.
        /// </summary>
        Task<(bool success, string? errorMessage, ApplicationUser? user, string? verificationCode)> RegisterUserAsync(RegisterViewModel model);

        /// <summary>
        /// Confirms email using verification code.
        /// </summary>
        Task<(bool success, string? errorMessage, ApplicationUser? user)> ConfirmEmailAsync(string userId, string code);

        /// <summary>
        /// Resends email verification code.
        /// </summary>
        Task<(bool success, string? errorMessage, string? newCode, ApplicationUser? user)> ResendEmailVerificationCodeAsync(string email);

        #endregion

        #region Password Management

        /// <summary>
        /// Initiates forgot password process by generating a reset OTP.
        /// </summary>
        Task<(bool success, string? errorMessage, ApplicationUser? user, string? resetCode)> InitiateForgotPasswordAsync(string email);

        /// <summary>
        /// Verifies password reset code and issues an Identity password reset token.
        /// </summary>
        Task<(bool success, string? errorMessage, string? email, string? resetToken)> VerifyResetCodeAsync(string email, string code);

        /// <summary>
        /// Resets password using a verified Identity reset token.
        /// </summary>
        Task<(bool success, string? errorMessage)> ResetPasswordAsync(string email, string token, string newPassword);

        /// <summary>
        /// Resends password reset code.
        /// </summary>
        Task<(bool success, string? errorMessage, ApplicationUser? user, string? newCode)> ResendPasswordResetCodeAsync(string email);

        #endregion

        #region External Login

        /// <summary>
        /// Handles external login callback.
        /// </summary>
        Task<(bool success, string errorMessage, ApplicationUser user, string provider, string returnUrl)> HandleExternalLoginCallbackAsync(string returnUrl, string? remoteError, bool isPersistent = false);

        #endregion

        #region Utilities

        /// <summary>
        /// Tracks user device after successful login and returns the active device token.
        /// </summary>
        Task<string> TrackUserDeviceAsync(ApplicationUser user, ClientRequestInfo clientInfo);

        /// <summary>
        /// Logs out the current user.
        /// </summary>
        Task LogoutAsync();

        #endregion
    }
}
