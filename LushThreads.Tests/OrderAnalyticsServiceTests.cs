using LushThreads.Application.Interfaces;
using LushThreads.Application.Services;
using LushThreads.Application.ViewModels.OrderAnalytics;
using LushThreads.Domain.Constants;
using LushThreads.Domain.Entites;
using Microsoft.Extensions.Logging;
using Moq;

namespace LushThreads.Tests
{
    public class OrderAnalyticsServiceTests
    {
        private readonly Mock<IOrderRepository> _orderRepoMock = new();
        private readonly Mock<IOrderDetailRepository> _detailRepoMock = new();
        private readonly Mock<ILogger<OrderAnalyticsService>> _loggerMock = new();
        private readonly OrderAnalyticsService _sut;

        public OrderAnalyticsServiceTests()
        {
            _sut = new OrderAnalyticsService(_orderRepoMock.Object, _detailRepoMock.Object, _loggerMock.Object);
        }

        [Fact]
        public async Task GetOrderStatusData_MapsCountsAndStatuses()
        {
            _orderRepoMock
                .Setup(r => r.GetOrderStatusDistributionAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<OrderAnalyticsFilter>()))
                .ReturnsAsync(new List<OrderStatusGroup>
                {
                    new() { Status = "Delivered", Count = 10, Revenue = 500.0m },
                    new() { Status = "Pending", Count = 2, Revenue = 80.0m }
                });

            var result = await _sut.GetOrderStatusData(DateTime.UtcNow.AddDays(-30), DateTime.UtcNow);

            Assert.NotEmpty(result.Statuses);
            var deliveredIdx = result.Statuses.IndexOf("Delivered");
            Assert.True(deliveredIdx >= 0);
            Assert.Equal(10, result.Counts[deliveredIdx]);
        }

        [Fact]
        public async Task GetRevenueTrendData_ReturnsLabelsAndRevenue()
        {
            _orderRepoMock
                .Setup(r => r.GetRevenueTrendAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<OrderAnalyticsFilter>(), It.IsAny<string>()))
                .ReturnsAsync(new List<RevenueTrendItem>
                {
                    new() { Label = "2026-11-25", Revenue = 120.0m, OrderCount = 3 }
                });

            var result = await _sut.GetRevenueTrendData(DateTime.UtcNow.AddDays(-7), DateTime.UtcNow, 7);

            Assert.Single(result.Labels);
            Assert.Equal(120m, result.Revenue[0]);
        }

        [Fact]
        public async Task GetDashboardData_ExcludesCancelledRefundedAndUnpaidCodFromCollectedRevenue()
        {
            var start = DateTime.UtcNow.AddDays(-7);
            var end = DateTime.UtcNow;
            var filter = new OrderAnalyticsFilter { StartDate = start, EndDate = end };

            _orderRepoMock.Setup(r => r.GetOrdersForMetricsAsync(start, end, filter))
                .ReturnsAsync((
                    new List<OrderHeader>
                    {
                        new() { Id = 1, OrderTotal = 200m, OrderStatus = OrderStatuses.Approved, PaymentStatus = PaymentStatuses.Approved },
                        new() { Id = 2, OrderTotal = 150m, OrderStatus = OrderStatuses.Approved, PaymentStatus = PaymentStatuses.DelayedPayment },
                        new() { Id = 3, OrderTotal = 100m, OrderStatus = OrderStatuses.Cancelled, PaymentStatus = PaymentStatuses.Refunded },
                        new() { Id = 4, OrderTotal = 50m, OrderStatus = OrderStatuses.Cancelled, PaymentStatus = PaymentStatuses.Pending },
                        new() { Id = 5, OrderTotal = 100m, OrderStatus = OrderStatuses.Delivered, PaymentStatus = PaymentStatuses.DelayedPayment }
                    },
                    new List<OrderHeader>()));
            _orderRepoMock.Setup(r => r.GetRevenueTrendAsync(start, end, filter, It.IsAny<string>())).ReturnsAsync(new List<RevenueTrendItem>());
            _orderRepoMock.Setup(r => r.GetOrderStatusDistributionAsync(start, end, filter)).ReturnsAsync(new List<OrderStatusGroup>());
            _orderRepoMock.Setup(r => r.GetPaymentStatusDistributionAsync(start, end, filter)).ReturnsAsync(new List<PaymentStatusGroup>());
            _orderRepoMock.Setup(r => r.GetSalesByDayOfWeekAsync(start, end, filter)).ReturnsAsync(new List<DayOfWeekSales>());
            _orderRepoMock.Setup(r => r.GetSalesByHourAsync(start, end, filter)).ReturnsAsync(new List<HourlySales>());
            _detailRepoMock.Setup(r => r.GetTopProductsAsync(start, end, It.IsAny<int>(), filter)).ReturnsAsync(new List<TopProductItem>());
            _detailRepoMock.Setup(r => r.GetSalesByCategoryAsync(start, end, filter)).ReturnsAsync(new List<CategorySalesItem>());

            var result = await _sut.GetDashboardData(filter);

            Assert.Equal(300m, result.KeyMetrics.TotalRevenue);
            Assert.Equal(3, result.KeyMetrics.TotalOrders);
            Assert.Equal(100m / 400m, result.KeyMetrics.RefundRate);
        }
    }
}
