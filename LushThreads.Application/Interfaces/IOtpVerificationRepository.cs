using LushThreads.Domain.Entites;
using LushThreads.Domain.Enums;

namespace LushThreads.Application.Interfaces
{
    /// <summary>
    /// Repository contract for managing database-backed OTP verification records.
    /// </summary>
    public interface IOtpVerificationRepository : IRepository<OtpVerification>
    {
        Task<OtpVerification?> GetLatestActiveAsync(
            string userId,
            OtpPurpose purpose,
            string? target = null,
            CancellationToken cancellationToken = default);

        Task<DateTime?> GetLatestCreatedAtAsync(
            string userId,
            OtpPurpose purpose,
            CancellationToken cancellationToken = default);

        Task<int> CountRecentRequestsAsync(
            string userId,
            OtpPurpose purpose,
            DateTime sinceUtc,
            CancellationToken cancellationToken = default);

        Task InvalidateActiveAsync(
            string userId,
            OtpPurpose purpose,
            DateTime invalidatedAtUtc,
            CancellationToken cancellationToken = default);

        Task<bool> TryConsumeAsync(
            Guid id,
            DateTime consumedAtUtc,
            int maxAttempts,
            CancellationToken cancellationToken = default);

        Task<int> IncrementFailedAttemptsAsync(
            Guid id,
            int maxAttempts,
            DateTime nowUtc,
            CancellationToken cancellationToken = default);

        Task<int> DeleteExpiredOrConsumedAsync(
            DateTime cutoffUtc,
            CancellationToken cancellationToken = default);
    }
}
