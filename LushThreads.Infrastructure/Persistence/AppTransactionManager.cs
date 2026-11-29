using LushThreads.Application.Interfaces;
using LushThreads.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LushThreads.Infrastructure.Persistence
{
    /// <summary>
    /// Coordinates atomic transactions over the scoped <see cref="ApplicationDbContext"/>,
    /// supporting SQL Server execution strategies and InMemory test fallbacks.
    /// </summary>
    public class AppTransactionManager : IAppTransactionManager
    {
        private readonly ApplicationDbContext _db;

        public AppTransactionManager(ApplicationDbContext db)
        {
            _db = db;
        }

        public Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> action,
            CancellationToken cancellationToken = default)
        {
            return ExecuteInTransactionAsync<object?>(async ct =>
            {
                await action(ct);
                return null;
            }, cancellationToken);
        }

        public async Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default)
        {
            if (!_db.Database.IsRelational() || _db.Database.CurrentTransaction != null)
            {
                return await action(cancellationToken);
            }

            var strategy = _db.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
                try
                {
                    var result = await action(cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                    return result;
                }
                catch
                {
                    await transaction.RollbackAsync(cancellationToken);
                    throw;
                }
            });
        }
    }
}
