using LushThreads.Application.ServiceInterfaces;
using LushThreads.Domain.Entites;
using System;
using System.Net;

namespace LushThreads.Application.Services
{
    public class EmailTemplateService : IEmailTemplateService
    {
        private static string E(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);

        private static string WrapEmailLayout(string title, string contentHtml, string safeEmail, string footerContext, int year, string extraStyles = "")
        {
            return $@"<!DOCTYPE html>
<html lang='en'>
<head>
    <meta charset='UTF-8'>
    <meta name='viewport' content='width=device-width, initial-scale=1.0'>
    <style>
        body {{ font-family: Arial, sans-serif; background-color: #f4f4f4; margin: 0; padding: 20px; }}
        .email-container {{ max-width: 600px; margin: 0 auto; background-color: #ffffff; padding: 30px; border-radius: 8px; box-shadow: 0 4px 8px rgba(0, 0, 0, 0.1); }}
        .header {{ text-align: center; margin-bottom: 25px; border-bottom: 1px solid #eaeaea; padding-bottom: 15px; }}
        .header h1 {{ color: #088178; margin: 0; font-size: 24px; }}
        .content {{ margin-bottom: 25px; line-height: 1.6; }}
        .content p {{ font-size: 16px; color: #333333; margin-bottom: 15px; }}
        .order-number, .verification-code {{ font-size: 28px; font-weight: bold; color: #088178; letter-spacing: 3px; text-align: center; margin: 25px 0; padding: 15px; background-color: #f8f9fa; border-radius: 6px; border: 1px dashed #088178; }}
        .security-alert {{ background-color: #f8f9fa; border-left: 4px solid #088178; padding: 15px; margin: 20px 0; border-radius: 4px; }}
        .footer {{ text-align: center; font-size: 14px; color: #777; margin-top: 25px; border-top: 1px solid #eaeaea; padding-top: 15px; }}
        .button {{ display: inline-block; padding: 12px 24px; background-color: #088178; color: white; text-decoration: none; border-radius: 4px; margin: 20px auto; text-align: center; }}
        .info-item {{ margin-bottom: 8px; }}
        .info-label {{ font-weight: bold; color: #555; }}
        .security-message {{ color: #088178; font-weight: bold; }}
        {extraStyles}
    </style>
</head>
<body>
    <div class='email-container'>
        <div class='header'><h1>{E(title)}</h1></div>
        <div class='content'>
            {contentHtml}
        </div>
        <div class='footer'>
            <p>© {year} LushThreads. All rights reserved.</p>
            <p>This email was sent to <strong>{safeEmail}</strong> {E(footerContext)}</p>
        </div>
    </div>
</body>
</html>";
        }

        private static string BuildOrderStatusEmail(
            ApplicationUser user,
            int orderNumber,
            string orderLink,
            string headerTitle,
            string leadText,
            string followUpText,
            string actionLabel,
            string buttonText,
            string footerContext)
        {
            var safeName = E(user.Name);
            var safeEmail = E(user.Email);
            var safeLink = E(orderLink);
            var body = $@"
            <p>Hello {safeName},</p>
            <p>{E(leadText)}</p>
            <div class='order-number'>Order Number: {orderNumber}</div>
            <p>{E(followUpText)}</p>
            <div class='security-alert'><p><strong>Security Tip:</strong> Ensure communications are directly from LushThreads.</p></div>
            <p>{E(actionLabel)}</p>
            <a href='{safeLink}' class='button'>{E(buttonText)}</a>
            <p>If the button doesn't work, copy and paste this link:</p>
            <p style='word-break: break-all;'>{safeLink}</p>";

            return WrapEmailLayout(headerTitle, body, safeEmail, footerContext, DateTime.UtcNow.Year);
        }

        public string GetOrderDeliveredEmail(ApplicationUser user, int orderNumber, string orderLink) =>
            BuildOrderStatusEmail(
                user, orderNumber, orderLink,
                headerTitle: "Order Delivered",
                leadText: "Your order has been successfully delivered. We hope you enjoy your purchase!",
                followUpText: "If you have any questions, feel free to reach out to us.",
                actionLabel: "Track your order status:",
                buttonText: "Track Your Order",
                footerContext: "as part of our order delivery process.");

        public string GetOrderShippedEmail(ApplicationUser user, int orderNumber, string orderLink) =>
            BuildOrderStatusEmail(
                user, orderNumber, orderLink,
                headerTitle: "Your Order Has Shipped!",
                leadText: "Your order has been shipped and is on its way!",
                followUpText: "If you have any questions, feel free to reach out to us.",
                actionLabel: "Track your order status:",
                buttonText: "Track Your Order",
                footerContext: "as part of our shipping notification process.");

        public string GetOrderInProcessEmail(ApplicationUser user, int orderNumber, string orderLink) =>
            BuildOrderStatusEmail(
                user, orderNumber, orderLink,
                headerTitle: "Your Order Is Being Processed!",
                leadText: "We have received your order and it is currently being prepared.",
                followUpText: "We will notify you once your order ships.",
                actionLabel: "Check your order status:",
                buttonText: "View Your Order",
                footerContext: "as part of our order processing updates.");

        public string GetOrderCancelledEmail(ApplicationUser user, int orderNumber, string orderLink) =>
            BuildOrderStatusEmail(
                user, orderNumber, orderLink,
                headerTitle: "Order Cancelled",
                leadText: "Your order has been cancelled as requested or due to processing status.",
                followUpText: "If you have any questions regarding this cancellation or refunds, please contact our support team.",
                actionLabel: "View your order history:",
                buttonText: "View Orders",
                footerContext: "as part of our order status notifications.");

        public string GenerateEmailConfirmationEmail(ApplicationUser user, string code)
        {
            var safeName = E(user.Name);
            var safeEmail = E(user.Email);
            var safeCode = E(code);
            var body = $@"
            <p>Hello {safeName},</p>
            <p>Use this code to verify your email address:</p>
            <div class='verification-code'>{safeCode}</div>
            <p>This code will expire in 15 minutes.</p>
            <div class='security-alert'><p><strong>Security Tip:</strong> Never share this code with anyone.</p></div>";

            return WrapEmailLayout("Email Verification Code", body, safeEmail, "as part of our verification process.", DateTime.UtcNow.Year);
        }

        public string Generate2FASetupEmail(ApplicationUser user, string code)
        {
            var safeName = E(user.Name);
            var safeEmail = E(user.Email);
            var safeCode = E(code);
            var body = $@"
            <p>Hello {safeName},</p>
            <p>Use this code to enable two-factor authentication:</p>
            <div class='verification-code'>{safeCode}</div>
            <p>This code will expire in 5 minutes.</p>
            <div class='security-alert'><p><strong>Security Tip:</strong> Never share this code with anyone.</p></div>";

            return WrapEmailLayout("Two-Factor Authentication Setup", body, safeEmail, "as part of our 2FA setup process.", DateTime.UtcNow.Year);
        }

        public string GeneratePasswordChangeEmail(ApplicationUser user, string ipAddress, string deviceName, DateTime changeTime, string passwordResetLink)
        {
            var safeName = E(user.Name);
            var safeEmail = E(user.Email);
            var safeIp = E(ipAddress);
            var safeDevice = E(deviceName);
            var safeLink = E(passwordResetLink);
            var body = $@"
            <p>Hello {safeName},</p>
            <p>Your LushThreads account password was successfully changed on {changeTime:MMMM dd, yyyy} at {changeTime:h:mm tt}.</p>
            <div class='security-alert'><p><strong>Security Notice:</strong> If you didn't make this change, please take immediate action to secure your account.</p></div>
            <div class='info-item'><span class='info-label'>Device:</span> {safeDevice}</div>
            <div class='info-item'><span class='info-label'>IP Address:</span> {safeIp}</div>
            <div class='info-item'><span class='info-label'>Time:</span> {changeTime:f}</div>
            <p>For your security, we recommend that you:</p>
            <ul>
                <li>Use a strong, unique password</li>
                <li>Enable two-factor authentication</li>
                <li>Review your recent account activity</li>
            </ul>
            <a href='{safeLink}' class='button'>Secure My Account</a>";

            return WrapEmailLayout("Password Change Confirmation", body, safeEmail, "as part of our security notifications.", changeTime.Year);
        }

        public string GenerateForgotPasswordEmail(
            ApplicationUser user,
            string ipAddress,
            string deviceName,
            DateTime requestTime,
            string code,
            string passwordResetLink)
        {
            var safeName = E(user.Name);
            var safeEmail = E(user.Email);
            var safeIp = E(ipAddress);
            var safeDevice = E(deviceName);
            var safeCode = E(code);
            var safeLink = E(passwordResetLink);
            var body = $@"
            <p>Hello {safeName},</p>
            <p class='security-message'>A password reset was requested for your account!</p>
            <div class='security-alert'>
                <p><strong>SECURITY NOTICE:</strong> Use this verification code to confirm your identity:</p>
                <div class='verification-code'>{safeCode}</div>
                <p>This code expires in 15 minutes.</p>
            </div>
            <div class='security-alert'>
                <p><strong>IMPORTANT:</strong> Do not share this code with anyone. LushThreads will never ask for your verification code.</p>
            </div>
            <p>Request details:</p>
            <div class='info-item'><span class='info-label'>Device:</span> {safeDevice}</div>
            <div class='info-item'><span class='info-label'>IP Address:</span> {safeIp}</div>
            <div class='info-item'><span class='info-label'>Time:</span> {requestTime:f}</div>
            <p>To complete your password reset, click the button below:</p>
            <a href=""{safeLink}"" class='button'>Reset Password</a>
            <p style=""word-break: break-all;"">Or copy this link manually: {safeLink}</p>
            <p>If you didn't request this password reset, please secure your account immediately.</p>";

            return WrapEmailLayout("Password Reset Verification", body, safeEmail, "as part of our security notifications.", requestTime.Year);
        }

        public string Generate2FACodeEmail(ApplicationUser user, string code, string verificationLink)
        {
            var safeName = E(user.Name);
            var safeEmail = E(user.Email);
            var safeCode = E(code);
            var safeLink = E(verificationLink);
            var body = $@"
            <p>Hello {safeName},</p>
            <p>We received a login attempt on your LushThreads account. Use the verification code below to complete your sign-in:</p>
            <div class='verification-code'>{safeCode}</div>
            <p>This code will expire in 5 minutes.</p>
            <div class='security-alert'><p><strong>Security Tip:</strong> Never share this code with anyone.</p></div>
            <p>Or click the button below to enter your code:</p>
            <a href='{safeLink}' class='button'>Verify Login</a>";

            return WrapEmailLayout("Login Verification Code", body, safeEmail, "as part of our two-factor authentication process.", DateTime.UtcNow.Year);
        }
    }
}
