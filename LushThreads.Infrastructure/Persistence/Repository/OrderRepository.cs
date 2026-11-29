using LushThreads.Domain.Entites;
using LushThreads.Application.ViewModels.OrderAnalytics;
using LushThreads.Infrastructure.Data;
using LushThreads.Application.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace LushThreads.Infrastructure.Persistence.Repository
{
    /// <summary>
    /// Repository implementation for OrderHeader entity.
    /// </summary>
    public class OrderRepository : Repository<OrderHeader>, IOrderRepository
    {
        #region Fields

        private readonly ApplicationDbContext _db;

        #endregion

        #region Constructor

        public OrderRepository(ApplicationDbContext db, ILogger<Repository<OrderHeader>> logger)
            : base(db, logger)
        {
            _db = db;
        }

        #endregion

        #region Existing Methods

        public async Task<OrderHeader?> GetOrderWithUserAsync(int orderId)
        {
            return await _db.OrderHeaders
                .Include(o => o.ApplicationUser)
                .FirstOrDefaultAsync(o => o.Id == orderId);
        }

        public async Task<IEnumerable<OrderHeader>> GetAllOrdersWithUserAsync()
        {
            return await _db.OrderHeaders
                .Include(o => o.ApplicationUser)
                .OrderByDescending(o => o.Id)
                .ToListAsync();
        }

        public async Task<IEnumerable<OrderDetail>> GetOrderDetailsAsync(int orderId)
        {
            return await _db.OrderDetails
                .Where(od => od.OrderHeaderId == orderId)
                .ToListAsync();
        }

        public async Task<IEnumerable<OrderDetail>> GetOrderDetailsWithProductAsync(int orderId)
        {
            return await _db.OrderDetails
                .Where(od => od.OrderHeaderId == orderId)
                .Include(od => od.Product)
                .ToListAsync();
        }

        public async Task UpdateStockForOrderDetailsAsync(IEnumerable<OrderDetail> orderDetails, bool increase)
        {
            foreach (var detail in orderDetails)
            {
                var stock = await _db.Stocks
                    .FirstOrDefaultAsync(s => s.Product_Id == detail.ProductId && s.Size == detail.Size);

                if (stock == null)
                    throw new InvalidOperationException($"Stock not found for Product ID {detail.ProductId} with size {detail.Size}.");

                if (increase)
                    stock.Quantity += detail.Count;
                else
                {
                    if (stock.Quantity < detail.Count)
                        throw new InvalidOperationException($"Insufficient stock for Product ID {detail.ProductId} (Size: {detail.Size}). Available: {stock.Quantity}, Requested: {detail.Count}.");
                    stock.Quantity -= detail.Count;
                }

                _db.Stocks.Update(stock);
            }
        }

        #endregion

        #region Analytics Methods

        /// <inheritdoc />
        public async Task<List<RevenueTrendItem>> GetRevenueTrendAsync(DateTime startDate, DateTime endDate, OrderAnalyticsFilter filter, string interval)
        {
            var query = BuildFilteredQuery(startDate, endDate, filter)
                .AsNoTracking()
                .Where(o => o.OrderDate >= startDate && o.OrderDate <= endDate);

            // Fetch all matching order monetary fields in a single SQL query instead of 1 query per bucket
            var rows = await query
                .Select(o => new
                {
                    o.OrderDate,
                    o.OrderTotal,
                    o.Subtotal,
                    o.ShippingFee,
                    o.Tax
                })
                .ToListAsync();

            var results = new List<RevenueTrendItem>();
            var currentDate = startDate;

            while (currentDate <= endDate)
            {
                var (nextDate, label) = GetNextInterval(currentDate, interval);

                decimal revenue = 0m, subtotal = 0m, shipping = 0m, taxes = 0m;
                int count = 0;

                foreach (var r in rows)
                {
                    if (r.OrderDate >= currentDate && r.OrderDate < nextDate)
                    {
                        revenue += r.OrderTotal;
                        subtotal += r.Subtotal;
                        shipping += r.ShippingFee;
                        taxes += r.Tax;
                        count++;
                    }
                }

                results.Add(new RevenueTrendItem
                {
                    Period = currentDate,
                    Label = label,
                    Revenue = revenue,
                    Subtotal = subtotal,
                    ShippingFees = shipping,
                    Taxes = taxes,
                    OrderCount = count
                });

                currentDate = nextDate;
            }

            return results;
        }

        /// <inheritdoc />
        public async Task<List<OrderStatusGroup>> GetOrderStatusDistributionAsync(DateTime startDate, DateTime endDate, OrderAnalyticsFilter filter)
        {
            var query = BuildFilteredQuery(startDate, endDate, filter);

            return await query
                .GroupBy(o => o.OrderStatus ?? "Unknown")
                .Select(g => new OrderStatusGroup
                {
                    Status = g.Key,
                    Count = g.Count(),
                    Revenue = g.Sum(o => o.OrderTotal)
                })
                .ToListAsync();
        }

        /// <inheritdoc />
        public async Task<List<PaymentStatusGroup>> GetPaymentStatusDistributionAsync(DateTime startDate, DateTime endDate, OrderAnalyticsFilter filter)
        {
            var query = BuildFilteredQuery(startDate, endDate, filter);

            return await query
                .GroupBy(o => o.PaymentStatus ?? "Unknown")
                .Select(g => new PaymentStatusGroup
                {
                    Status = g.Key,
                    Count = g.Count()
                })
                .OrderByDescending(g => g.Count)
                .ToListAsync();
        }

        /// <inheritdoc />
        public async Task<(List<OrderHeader> currentOrders, List<OrderHeader> previousOrders)> GetOrdersForMetricsAsync(
            DateTime startDate, DateTime endDate, OrderAnalyticsFilter filter)
        {
            var periodLength = (endDate - startDate).TotalDays;
            var previousStartDate = startDate.AddDays(-periodLength);
            var previousEndDate = startDate;

            var currentQuery = BuildFilteredQuery(startDate, endDate, filter);
            var previousQuery = BuildFilteredQuery(previousStartDate, previousEndDate, filter);

            var currentOrders = await currentQuery.ToListAsync();
            var previousOrders = await previousQuery.ToListAsync();

            return (currentOrders, previousOrders);
        }

        /// <inheritdoc />
        public async Task<int> GetNewCustomerCountAsync(DateTime startDate, DateTime endDate, OrderAnalyticsFilter filter)
        {
            var query = _db.OrderHeaders
                .Where(o => o.OrderDate >= startDate && o.OrderDate <= endDate)
                .GroupBy(o => o.ApplicationUserId)
                .Where(g => g.Min(o => o.OrderDate) >= startDate)
                .Select(g => g.Key);

            if (!string.IsNullOrEmpty(filter.Country))
            {
                query = query.Where(userId => _db.OrderHeaders
                    .Any(o => o.ApplicationUserId == userId && o.Country == filter.Country));
            }

            return await query.CountAsync();
        }

        /// <inheritdoc />
        public async Task<List<DayOfWeekSales>> GetSalesByDayOfWeekAsync(DateTime startDate, DateTime endDate, OrderAnalyticsFilter filter)
        {
            var query = BuildFilteredQuery(startDate, endDate, filter);

            var rows = await query
                .Select(o => new { o.OrderDate, o.OrderTotal })
                .ToListAsync();

            var results = rows
                .GroupBy(o => o.OrderDate.DayOfWeek)
                .Select(g => new DayOfWeekSales
                {
                    DayOfWeek = g.Key,
                    Revenue = g.Sum(o => o.OrderTotal),
                    OrderCount = g.Count()
                })
                .ToList();

            return results;
        }

        /// <inheritdoc />
        public async Task<List<HourlySales>> GetSalesByHourAsync(DateTime startDate, DateTime endDate, OrderAnalyticsFilter filter)
        {
            var query = BuildFilteredQuery(startDate, endDate, filter);

            var results = await query
                .GroupBy(o => o.OrderDate.Hour)
                .Select(g => new HourlySales
                {
                    Hour = g.Key,
                    Revenue = g.Sum(o => o.OrderTotal),
                    OrderCount = g.Count()
                })
                .OrderBy(g => g.Hour)
                .ToListAsync();

            return results;
        }

        #endregion

        #region Private Helper Methods

        private IQueryable<OrderHeader> BuildFilteredQuery(DateTime startDate, DateTime endDate, OrderAnalyticsFilter filter)
        {
            var query = _db.OrderHeaders
                .Where(o => o.OrderDate >= startDate && o.OrderDate <= endDate);

            if (!string.IsNullOrEmpty(filter.OrderStatus))
                query = query.Where(o => o.OrderStatus == filter.OrderStatus);

            if (!string.IsNullOrEmpty(filter.PaymentStatus))
                query = query.Where(o => o.PaymentStatus == filter.PaymentStatus);

            if (!string.IsNullOrEmpty(filter.Country))
                query = query.Where(o => o.Country == filter.Country);

            return query;
        }

        private (DateTime nextDate, string label) GetNextInterval(DateTime currentDate, string interval)
        {
            return interval switch
            {
                "day" => (currentDate.AddDays(1), currentDate.ToString("MMM dd")),
                "week" => (currentDate.AddDays(7), $"Week {GetWeekOfMonth(currentDate)}"),
                _ => (currentDate.AddMonths(1), currentDate.ToString("MMM yyyy"))
            };
        }

        private static readonly SemaphoreSlim InMemoryOrderLock = new(1, 1);

        private int GetWeekOfMonth(DateTime date)
        {
            date = date.Date;
            DateTime firstDayOfMonth = new(date.Year, date.Month, 1);
            DateTime firstMonday = firstDayOfMonth.AddDays((DayOfWeek.Monday + 7 - firstDayOfMonth.DayOfWeek) % 7);
            if (firstMonday > date)
            {
                firstDayOfMonth = firstDayOfMonth.AddMonths(-1);
                firstMonday = firstDayOfMonth.AddDays((DayOfWeek.Monday + 7 - firstDayOfMonth.DayOfWeek) % 7);
            }
            return (date - firstMonday).Days / 7 + 1;
        }

        public async Task<bool> TryTransitionOrderStatusAsync(
            int orderId,
            string expectedOrderStatus,
            string newOrderStatus,
            string? newPaymentStatus = null,
            DateTime? paymentDate = null,
            DateTime? shippingDate = null,
            string? sessionId = null,
            string? paymentIntentId = null,
            CancellationToken cancellationToken = default)
        {
            if (_db.Database.IsRelational())
            {
                var rows = await _db.OrderHeaders
                    .Where(o => o.Id == orderId && o.OrderStatus == expectedOrderStatus)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(o => o.OrderStatus, newOrderStatus)
                        .SetProperty(o => o.PaymentStatus, o => newPaymentStatus ?? o.PaymentStatus)
                        .SetProperty(o => o.PaymentDate, o => paymentDate ?? o.PaymentDate)
                        .SetProperty(o => o.ShippingDate, o => shippingDate ?? o.ShippingDate)
                        .SetProperty(o => o.SessionId, o => sessionId ?? o.SessionId)
                        .SetProperty(o => o.PaymentIntentId, o => paymentIntentId ?? o.PaymentIntentId),
                        cancellationToken);

                DetachTrackedOrder(orderId);
                return rows == 1;
            }

            await InMemoryOrderLock.WaitAsync(cancellationToken);
            try
            {
                var order = await _db.OrderHeaders.FirstOrDefaultAsync(
                    o => o.Id == orderId && o.OrderStatus == expectedOrderStatus,
                    cancellationToken);

                if (order == null)
                    return false;

                order.OrderStatus = newOrderStatus;
                if (newPaymentStatus != null) order.PaymentStatus = newPaymentStatus;
                if (paymentDate.HasValue) order.PaymentDate = paymentDate.Value;
                if (shippingDate.HasValue) order.ShippingDate = shippingDate.Value;
                if (sessionId != null) order.SessionId = sessionId;
                if (paymentIntentId != null) order.PaymentIntentId = paymentIntentId;

                await _db.SaveChangesAsync(cancellationToken);
                DetachTrackedOrder(orderId);
                return true;
            }
            finally
            {
                InMemoryOrderLock.Release();
            }
        }

        public async Task<bool> TryTransitionPaymentStatusAsync(
            int orderId,
            string expectedPaymentStatus,
            string newPaymentStatus,
            string? newOrderStatus = null,
            CancellationToken cancellationToken = default)
        {
            if (_db.Database.IsRelational())
            {
                var rows = await _db.OrderHeaders
                    .Where(o => o.Id == orderId && o.PaymentStatus == expectedPaymentStatus)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(o => o.PaymentStatus, newPaymentStatus)
                        .SetProperty(o => o.OrderStatus, o => newOrderStatus ?? o.OrderStatus),
                        cancellationToken);

                DetachTrackedOrder(orderId);
                return rows == 1;
            }

            await InMemoryOrderLock.WaitAsync(cancellationToken);
            try
            {
                var order = await _db.OrderHeaders.FirstOrDefaultAsync(
                    o => o.Id == orderId && o.PaymentStatus == expectedPaymentStatus,
                    cancellationToken);

                if (order == null)
                    return false;

                order.PaymentStatus = newPaymentStatus;
                if (newOrderStatus != null) order.OrderStatus = newOrderStatus;

                await _db.SaveChangesAsync(cancellationToken);
                DetachTrackedOrder(orderId);
                return true;
            }
            finally
            {
                InMemoryOrderLock.Release();
            }
        }

        private void DetachTrackedOrder(int orderId)
        {
            foreach (var entry in _db.ChangeTracker.Entries<OrderHeader>()
                .Where(e => e.Entity.Id == orderId)
                .ToList())
            {
                entry.State = EntityState.Detached;
            }
        }

        #endregion
    }
}