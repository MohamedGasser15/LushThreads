using LushThreads.Domain.Enums;

namespace LushThreads.Application.ServiceInterfaces
{
    public sealed record OtpGenerationResult(bool Success, string? ErrorMessage, string? Code);

    public sealed record OtpVerificationResult(bool Success, string? ErrorMessage);

    /// <summary>
    /// Centralized service for generating, hashing, validating, expiring, and invalidating OTP codes.
    /// </summary>
    public interface IOtpService
    {
        Task<OtpGenerationResult> GenerateOtpAsync(
            string userId,
            OtpPurpose purpose,
            string? target = null,
            CancellationToken cancellationToken = default);

        Task<OtpVerificationResult> VerifyOtpAsync(
            string userId,
            OtpPurpose purpose,
            string? code,
            string? target = null,
            CancellationToken cancellationToken = default);

        Task InvalidateActiveOtpsAsync(
            string userId,
            OtpPurpose purpose,
            CancellationToken cancellationToken = default);
    }
}
