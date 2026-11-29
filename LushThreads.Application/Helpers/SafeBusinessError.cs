using LushThreads.Domain.Constants;
using System;

namespace LushThreads.Application.Helpers
{
    /// <summary>
    /// Distinguishes explicitly recognized domain/business validation errors from unexpected
    /// technical <see cref="InvalidOperationException"/> instances (e.g., EF Core, LINQ, or SMTP config errors).
    /// </summary>
    public static class SafeBusinessError
    {
        private static readonly string[] SafeBusinessPrefixes =
        {
            "Order ",
            "Cannot approve",
            "Cannot cancel",
            "Refund ",
            "Cannot mark as delivered",
            "Cannot delete",
            "Only approved",
            "Insufficient stock",
            "Stock not found",
            "Order is no longer",
            "Order status changed",
            "Order not found",
            "User not found",
            "Device not found",
            "Please confirm your email",
            "Failed to disable 2FA",
            "Failed to generate",
            "Products must be assigned",
            "Product image is required",
            "Stock size cannot be empty",
            "Stock quantity for size",
            "Duplicate stock size",
            "Current password",
            "Incorrect password",
            "Passwords must"
        };

        /// <summary>
        /// Returns <c>true</c> only when <paramref name="ex"/> is an explicitly recognized,
        /// user-safe business validation message.
        /// </summary>
        public static bool IsSafeUserMessage(Exception ex)
        {
            if (ex is not InvalidOperationException || string.IsNullOrWhiteSpace(ex.Message))
                return false;

            if (string.Equals(ex.Message, DemoAccountPolicy.DemoAdminProtectedMessage, StringComparison.Ordinal))
                return true;

            foreach (var prefix in SafeBusinessPrefixes)
            {
                if (ex.Message.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }
    }
}
