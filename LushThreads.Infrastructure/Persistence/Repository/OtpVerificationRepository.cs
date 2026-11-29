using LushThreads.Application.Interfaces;
using LushThreads.Domain.Entites;
using LushThreads.Domain.Enums;
using LushThreads.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LushThreads.Infrastructure.Persistence.Repository
{
    /// <summary>
    /// EF Core repository for <see cref="OtpVerification"/> with atomic consumption and cleanup support.
    /// </summary>
    public class OtpVerificationRepository : Repository<OtpVerification>, IOtpVerificationRepository
    {
        private readonly ApplicationDbContext _db;
        private static readonly SemaphoreSlim _inMemoryLock = new(1, 1);

        public OtpVerificationRepository(ApplicationDbContext db, ILogger<Repository<OtpVerification>> logger)
            : base(db, logger)
        {
            _db = db;
        }

        public async Task<OtpVerification?> GetLatestActiveAsync(
            string userId,
            OtpPurpose purpose,
            string? target = null,
            CancellationToken cancellationToken = default)
        {
            var normalizedTarget = target?.Trim().ToLowerInvariant();
            return await _db.OtpVerifications
                .AsNoTracking()
                .Where(o => o.UserId == userId
                         && o.Purpose == purpose
                         && o.Target == normalizedTarget
                         && o.ConsumedAt == null
                         && o.InvalidatedAt == null)
                .OrderByDescending(o => o.CreatedAt)
                .FirstOrDefaultAsync(cancellationToken);
        }

        public async Task<DateTime?> GetLatestCreatedAtAsync(
            string userId,
            OtpPurpose purpose,
            CancellationToken cancellationToken = default)
        {
            return await _db.OtpVerifications
                .AsNoTracking()
                .Where(o => o.UserId == userId && o.Purpose == purpose)
                .OrderByDescending(o => o.CreatedAt)
                .Select(o => (DateTime?)o.CreatedAt)
                .FirstOrDefaultAsync(cancellationToken);
        }

        public async Task<int> CountRecentRequestsAsync(
            string userId,
            OtpPurpose purpose,
            DateTime sinceUtc,
            CancellationToken cancellationToken = default)
        {
            return await _db.OtpVerifications
                .AsNoTracking()
                .CountAsync(o => o.UserId == userId && o.Purpose == purpose && o.CreatedAt >= sinceUtc, cancellationToken);
        }

        public async Task InvalidateActiveAsync(
            string userId,
            OtpPurpose purpose,
            DateTime invalidatedAtUtc,
            CancellationToken cancellationToken = default)
        {
            if (_db.Database.IsRelational())
            {
                await _db.OtpVerifications
                    .Where(o => o.UserId == userId
                             && o.Purpose == purpose
                             && o.ConsumedAt == null
                             && o.InvalidatedAt == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(o => o.InvalidatedAt, invalidatedAtUtc), cancellationToken);
                return;
            }

            var active = await _db.OtpVerifications
                .Where(o => o.UserId == userId
                         && o.Purpose == purpose
                         && o.ConsumedAt == null
                         && o.InvalidatedAt == null)
                .ToListAsync(cancellationToken);

            if (active.Count > 0)
            {
                foreach (var item in active)
                {
                    item.InvalidatedAt = invalidatedAtUtc;
                }
                await _db.SaveChangesAsync(cancellationToken);
            }
        }

        public async Task<bool> TryConsumeAsync(
            Guid id,
            DateTime consumedAtUtc,
            int maxAttempts,
            CancellationToken cancellationToken = default)
        {
            if (_db.Database.IsRelational())
            {
                var rows = await _db.OtpVerifications
                    .Where(o => o.Id == id
                             && o.ConsumedAt == null
                             && o.InvalidatedAt == null
                             && o.ExpiresAt > consumedAtUtc
                             && o.FailedAttempts < maxAttempts)
                    .ExecuteUpdateAsync(s => s.SetProperty(o => o.ConsumedAt, consumedAtUtc), cancellationToken);

                return rows == 1;
            }

            await _inMemoryLock.WaitAsync(cancellationToken);
            try
            {
                var entity = await _db.OtpVerifications.FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
                if (entity == null
                    || entity.ConsumedAt != null
                    || entity.InvalidatedAt != null
                    || entity.ExpiresAt <= consumedAtUtc
                    || entity.FailedAttempts >= maxAttempts)
                {
                    return false;
                }

                entity.ConsumedAt = consumedAtUtc;
                await _db.SaveChangesAsync(cancellationToken);
                return true;
            }
            finally
            {
                _inMemoryLock.Release();
            }
        }

        public async Task<int> IncrementFailedAttemptsAsync(
            Guid id,
            int maxAttempts,
            DateTime nowUtc,
            CancellationToken cancellationToken = default)
        {
            if (_db.Database.IsRelational())
            {
                await _db.OtpVerifications
                    .Where(o => o.Id == id && o.ConsumedAt == null && o.InvalidatedAt == null)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(o => o.FailedAttempts, o => o.FailedAttempts + 1)
                        .SetProperty(o => o.InvalidatedAt, o => o.FailedAttempts + 1 >= maxAttempts ? nowUtc : o.InvalidatedAt),
                        cancellationToken);

                return await _db.OtpVerifications
                    .AsNoTracking()
                    .Where(o => o.Id == id)
                    .Select(o => o.FailedAttempts)
                    .FirstOrDefaultAsync(cancellationToken);
            }

            await _inMemoryLock.WaitAsync(cancellationToken);
            try
            {
                var entity = await _db.OtpVerifications.FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
                if (entity == null || entity.ConsumedAt != null || entity.InvalidatedAt != null)
                {
                    return entity?.FailedAttempts ?? 0;
                }

                entity.FailedAttempts += 1;
                if (entity.FailedAttempts >= maxAttempts)
                {
                    entity.InvalidatedAt = nowUtc;
                }
                await _db.SaveChangesAsync(cancellationToken);
                return entity.FailedAttempts;
            }
            finally
            {
                _inMemoryLock.Release();
            }
        }

        public async Task<int> DeleteExpiredOrConsumedAsync(
            DateTime cutoffUtc,
            CancellationToken cancellationToken = default)
        {
            if (_db.Database.IsRelational())
            {
                return await _db.OtpVerifications
                    .Where(o => o.ExpiresAt < cutoffUtc || o.ConsumedAt != null || o.InvalidatedAt != null)
                    .Where(o => o.CreatedAt < cutoffUtc)
                    .ExecuteDeleteAsync(cancellationToken);
            }

            var stale = await _db.OtpVerifications
                .Where(o => (o.ExpiresAt < cutoffUtc || o.ConsumedAt != null || o.InvalidatedAt != null)
                         && o.CreatedAt < cutoffUtc)
                .ToListAsync(cancellationToken);

            if (stale.Count > 0)
            {
                _db.OtpVerifications.RemoveRange(stale);
                await _db.SaveChangesAsync(cancellationToken);
            }

            return stale.Count;
        }
    }
}
