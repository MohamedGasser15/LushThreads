using LushThreads.Domain.Entites;
using LushThreads.Application.ViewModels.ProductAnalytics;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace LushThreads.Application.Interfaces
{
    public interface IStockRepository : IRepository<Stock>
    {
        Task<decimal> GetInventoryValueAsync();
        Task<int> GetLowStockCountAsync(int threshold);
        Task<List<LowStockItem>> GetLowStockItemsAsync(int threshold);
        Task<int> GetInStockCountAsync(int lowStockThreshold);
        Task<int> GetLowStockCountAsync(int lowThreshold, int outOfStockThreshold);
        Task<int> GetOutOfStockCountAsync(int outOfStockThreshold);

        /// <summary>
        /// Atomically deducts stock when a single inventory record exists for (productId, size)
        /// and has Quantity >= quantity.
        /// </summary>
        Task<bool> TryDeductStockAsync(int productId, string size, int quantity, CancellationToken cancellationToken = default);

        /// <summary>
        /// Atomically restores stock for a single inventory record matching (productId, size).
        /// </summary>
        Task<bool> RestoreStockAsync(int productId, string size, int quantity, CancellationToken cancellationToken = default);
    }
}
