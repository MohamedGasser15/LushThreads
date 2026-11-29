using LushThreads.Domain.Entites;
using LushThreads.Application.ViewModels.ProductAnalytics;
using LushThreads.Infrastructure.Data;
using LushThreads.Application.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LushThreads.Infrastructure.Persistence.Repository
{
    /// <summary>
    /// Repository implementation for Stock entity.
    /// Inherits from generic Repository and implements IStockRepository.
    /// </summary>
    public class StockRepository : Repository<Stock>, IStockRepository
    {
        #region Fields

        private readonly ApplicationDbContext _db;

        #endregion

        #region Constructor

        /// <summary>
        /// Initializes a new instance of the <see cref="StockRepository"/> class.
        /// </summary>
        /// <param name="db">The application database context.</param>
        /// <param name="logger">Logger for the generic repository operations.</param>
        public StockRepository(ApplicationDbContext db, ILogger<Repository<Stock>> logger)
            : base(db, logger)
        {
            _db = db;
        }

        #endregion

        public async Task<decimal> GetInventoryValueAsync()
        {
            return await _db.Stocks
                .Where(s => s.Product != null)
                .SumAsync(s => s.Quantity * (s.Product != null ? s.Product.Product_Price : 0m));
        }

        public async Task<int> GetLowStockCountAsync(int threshold)
        {
            return await _db.Stocks.CountAsync(s => s.Quantity <= threshold);
        }
        public async Task<int> GetLowStockCountAsync(int lowThreshold, int outOfStockThreshold)
        {
            return await _db.Stocks.CountAsync(s => s.Quantity <= lowThreshold && s.Quantity >= outOfStockThreshold);
        }
        public async Task<List<LowStockItem>> GetLowStockItemsAsync(int threshold)
        {
            return await _db.Stocks
                .Where(s => s.Quantity <= threshold && s.Product != null && s.Product.Category != null)
                .OrderBy(s => s.Quantity)
                .Select(s => new LowStockItem
                {
                    ProductName = s.Product != null ? s.Product.Product_Name : string.Empty,
                    Category = s.Product != null && s.Product.Category != null ? s.Product.Category.Category_Name : string.Empty,
                    Size = s.Size,
                    CurrentStock = s.Quantity,
                    Threshold = threshold,
                    LastSoldDate = s.Product != null
                        ? s.Product.OrderDetails
                            .Where(od => od.OrderHeader != null)
                            .OrderByDescending(od => od.OrderHeader!.OrderDate)
                            .Select(od => (DateTime?)od.OrderHeader!.OrderDate)
                            .FirstOrDefault()
                        : null
                })
                .ToListAsync();
        }
        public async Task<int> GetInStockCountAsync(int lowStockThreshold)
        {
            return await _db.Stocks.CountAsync(s => s.Quantity > lowStockThreshold);
        }

        private static readonly SemaphoreSlim InMemoryStockLock = new(1, 1);

        public async Task<int> GetOutOfStockCountAsync(int outOfStockThreshold)
        {
            return await _db.Stocks.CountAsync(s => s.Quantity < outOfStockThreshold);
        }

        public async Task<bool> TryDeductStockAsync(int productId, string size, int quantity, CancellationToken cancellationToken = default)
        {
            if (quantity <= 0 || string.IsNullOrWhiteSpace(size))
                return false;

            if (_db.Database.IsRelational())
            {
                var matchingCount = await _db.Stocks
                    .CountAsync(s => s.Product_Id == productId && s.Size == size, cancellationToken);

                if (matchingCount > 1)
                    throw new InvalidOperationException($"Duplicate stock records found for Product ID {productId} and size '{size}'.");
                if (matchingCount == 0)
                    return false;

                var rows = await _db.Stocks
                    .Where(s => s.Product_Id == productId && s.Size == size && s.Quantity >= quantity)
                    .ExecuteUpdateAsync(
                        s => s.SetProperty(x => x.Quantity, x => x.Quantity - quantity),
                        cancellationToken);

                DetachTrackedStocks(productId, size);
                return rows == 1;
            }

            await InMemoryStockLock.WaitAsync(cancellationToken);
            try
            {
                var matches = await _db.Stocks
                    .Where(s => s.Product_Id == productId && s.Size == size)
                    .ToListAsync(cancellationToken);

                if (matches.Count > 1)
                    throw new InvalidOperationException($"Duplicate stock records found for Product ID {productId} and size '{size}'.");

                var stock = matches.FirstOrDefault();
                if (stock == null || stock.Quantity < quantity)
                    return false;

                stock.Quantity -= quantity;
                await _db.SaveChangesAsync(cancellationToken);
                return true;
            }
            finally
            {
                InMemoryStockLock.Release();
            }
        }

        public async Task<bool> RestoreStockAsync(int productId, string size, int quantity, CancellationToken cancellationToken = default)
        {
            if (quantity <= 0 || string.IsNullOrWhiteSpace(size))
                return false;

            if (_db.Database.IsRelational())
            {
                var matchingCount = await _db.Stocks
                    .CountAsync(s => s.Product_Id == productId && s.Size == size, cancellationToken);

                if (matchingCount > 1)
                    throw new InvalidOperationException($"Duplicate stock records found for Product ID {productId} and size '{size}'.");
                if (matchingCount == 0)
                    return false;

                var rows = await _db.Stocks
                    .Where(s => s.Product_Id == productId && s.Size == size)
                    .ExecuteUpdateAsync(
                        s => s.SetProperty(x => x.Quantity, x => x.Quantity + quantity),
                        cancellationToken);

                DetachTrackedStocks(productId, size);
                return rows == 1;
            }

            await InMemoryStockLock.WaitAsync(cancellationToken);
            try
            {
                var matches = await _db.Stocks
                    .Where(s => s.Product_Id == productId && s.Size == size)
                    .ToListAsync(cancellationToken);

                if (matches.Count > 1)
                    throw new InvalidOperationException($"Duplicate stock records found for Product ID {productId} and size '{size}'.");

                var stock = matches.FirstOrDefault();
                if (stock == null)
                    return false;

                stock.Quantity += quantity;
                await _db.SaveChangesAsync(cancellationToken);
                return true;
            }
            finally
            {
                InMemoryStockLock.Release();
            }
        }

        private void DetachTrackedStocks(int productId, string size)
        {
            foreach (var entry in _db.ChangeTracker.Entries<Stock>()
                .Where(e => e.Entity.Product_Id == productId && e.Entity.Size == size)
                .ToList())
            {
                entry.State = EntityState.Detached;
            }
        }
    }
}