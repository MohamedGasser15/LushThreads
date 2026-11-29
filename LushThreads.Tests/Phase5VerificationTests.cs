using LushThreads.Application.Interfaces;
using LushThreads.Application.ServiceInterfaces;
using LushThreads.Application.Services;
using LushThreads.Application.ViewModels.OrderAnalytics;
using LushThreads.Domain.Entites;
using LushThreads.Web.Areas.Admin.Controllers;
using LushThreads.Web.Configurations;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace LushThreads.Tests
{
    public class Phase5VerificationTests
    {
        private sealed class FakeHostEnvironment : IWebHostEnvironment
        {
            public string EnvironmentName { get; set; } = Environments.Production;
            public string ApplicationName { get; set; } = "LushThreads";
            public string WebRootPath { get; set; } = Path.GetTempPath();
            public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
            public string ContentRootPath { get; set; } = Path.GetTempPath();
            public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        }

        [Fact]
        public void PublicBaseUrlResolver_RequiresHttpsInProduction_AllowsHttpInDevelopment()
        {
            var prodEnv = new FakeHostEnvironment { EnvironmentName = Environments.Production };
            var devEnv = new FakeHostEnvironment { EnvironmentName = Environments.Development };

            var httpConfig = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["App:PublicBaseUrl"] = "http://shop.lushthreads.com"
                })
                .Build();

            Assert.Throws<InvalidOperationException>(() =>
                PublicBaseUrlResolver.ValidateConfiguration(httpConfig, prodEnv));

            Assert.Equal("http://shop.lushthreads.com",
                PublicBaseUrlResolver.ValidateConfiguration(httpConfig, devEnv));
        }

        [Fact]
        public async Task OrderController_DoesNotLeakTechnicalExceptionMessages_InTempData()
        {
            var orderServiceMock = new Mock<IOrderService>();
            orderServiceMock
                .Setup(s => s.ShipOrderAsync(42, "admin-1", It.IsAny<string>()))
                .ThrowsAsync(new Exception("SqlException: Server=10.0.0.5;Password=secret failed"));

            var userManagerMock = TestHelpers.CreateUserManagerMock();
            userManagerMock
                .Setup(m => m.GetUserAsync(It.IsAny<System.Security.Claims.ClaimsPrincipal>()))
                .ReturnsAsync(new ApplicationUser { Id = "admin-1", Email = "admin@example.com" });

            var controller = new OrderController(
                orderServiceMock.Object,
                userManagerMock.Object,
                NullLogger<OrderController>.Instance);

            var httpContext = new DefaultHttpContext();
            controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
            controller.TempData = new TempDataDictionary(httpContext, Mock.Of<ITempDataProvider>());

            var result = await controller.ShipOrder(42);

            Assert.IsType<RedirectToActionResult>(result);
            var error = controller.TempData["Error"]?.ToString() ?? string.Empty;
            Assert.DoesNotContain("SqlException", error, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("secret", error, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Unable to ship order", error);

            // Verify technical InvalidOperationException (e.g., EF/LINQ or SMTP config) is ALSO masked
            orderServiceMock
                .Setup(s => s.ShipOrderAsync(43, "admin-1", It.IsAny<string>()))
                .ThrowsAsync(new InvalidOperationException("Sequence contains no elements in DbSet<OrderHeader>"));

            await controller.ShipOrder(43);
            var techInvalidOpError = controller.TempData["Error"]?.ToString() ?? string.Empty;
            Assert.DoesNotContain("Sequence", techInvalidOpError, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Unable to ship order", techInvalidOpError);
        }

        [Fact]
        public async Task AnalyticsServices_HandleEmptyDatasetsGracefully()
        {
            var userRepoMock = new Mock<IUserRepository>();
            var roleRepoMock = new Mock<IRoleRepository>();
            var secRepoMock = new Mock<ISecurityActivityRepository>();
            var orderRepoMock = new Mock<IOrderRepository>();
            var userManagerMock = TestHelpers.CreateUserManagerMock();

            userRepoMock.Setup(r => r.GetTotalUsersCountAsync()).ReturnsAsync(0);
            userRepoMock.Setup(r => r.GetUsersByDateRangeAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>())).ReturnsAsync(new List<ApplicationUser>());
            roleRepoMock.Setup(r => r.GetAllRoleNamesAsync()).ReturnsAsync(new List<string>());

            var userAnalytics = new UserAnalyticsService(
                userRepoMock.Object,
                roleRepoMock.Object,
                secRepoMock.Object,
                orderRepoMock.Object,
                userManagerMock.Object);

            var userResult = await userAnalytics.GetUserAnalytics(7);
            Assert.Equal(0, userResult.TotalUsers);
            Assert.Empty(userResult.RegistrationSources.Sources);

            var detailRepoMock = new Mock<IOrderDetailRepository>();
            orderRepoMock.Setup(r => r.GetOrdersForMetricsAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<OrderAnalyticsFilter>()))
                .ReturnsAsync((new List<OrderHeader>(), new List<OrderHeader>()));
            orderRepoMock.Setup(r => r.GetRevenueTrendAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<OrderAnalyticsFilter>(), It.IsAny<string>()))
                .ReturnsAsync(new List<RevenueTrendItem>());
            orderRepoMock.Setup(r => r.GetOrderStatusDistributionAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<OrderAnalyticsFilter>()))
                .ReturnsAsync(new List<OrderStatusGroup>());
            orderRepoMock.Setup(r => r.GetPaymentStatusDistributionAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<OrderAnalyticsFilter>()))
                .ReturnsAsync(new List<PaymentStatusGroup>());
            orderRepoMock.Setup(r => r.GetSalesByDayOfWeekAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<OrderAnalyticsFilter>()))
                .ReturnsAsync(new List<DayOfWeekSales>());
            orderRepoMock.Setup(r => r.GetSalesByHourAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<OrderAnalyticsFilter>()))
                .ReturnsAsync(new List<HourlySales>());
            detailRepoMock.Setup(r => r.GetTopProductsAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<OrderAnalyticsFilter>()))
                .ReturnsAsync(new List<TopProductItem>());
            detailRepoMock.Setup(r => r.GetSalesByCategoryAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<OrderAnalyticsFilter>()))
                .ReturnsAsync(new List<CategorySalesItem>());

            var orderAnalytics = new OrderAnalyticsService(orderRepoMock.Object, detailRepoMock.Object, NullLogger<OrderAnalyticsService>.Instance);
            var orderResult = await orderAnalytics.GetDashboardData(new OrderAnalyticsFilter());
            Assert.Equal(0m, orderResult.KeyMetrics.TotalRevenue);
            Assert.Equal(0, orderResult.KeyMetrics.TotalOrders);
            Assert.Equal(0m, orderResult.KeyMetrics.RefundRate);
        }
    }
}
