using LushThreads.Application.Interfaces;
using LushThreads.Application.Services;
using LushThreads.Domain.Entites;
using Microsoft.AspNetCore.Identity;
using Moq;
using System.Linq.Expressions;

namespace LushThreads.Tests
{
    public class UserAnalyticsServiceTests
    {
        private readonly Mock<IUserRepository> _userRepoMock = new();
        private readonly Mock<IRoleRepository> _roleRepoMock = new();
        private readonly Mock<ISecurityActivityRepository> _securityRepoMock = new();
        private readonly Mock<IOrderRepository> _orderRepoMock = new();
        private readonly Mock<UserManager<ApplicationUser>> _userManagerMock = TestHelpers.CreateUserManagerMock();
        private readonly UserAnalyticsService _sut;

        public UserAnalyticsServiceTests()
        {
            _sut = new UserAnalyticsService(
                _userRepoMock.Object,
                _roleRepoMock.Object,
                _securityRepoMock.Object,
                _orderRepoMock.Object,
                _userManagerMock.Object);
        }

        [Fact]
        public async Task GetUserGrowthData_ReturnsAlignedLabelsAndCounts()
        {
            var start = new DateTime(2026, 11, 1);
            var end = new DateTime(2026, 11, 3);

            _userRepoMock
                .Setup(r => r.GetTotalUsersCountAsync())
                .ReturnsAsync(100);

            _userRepoMock
                .Setup(r => r.GetUsersByDateRangeAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>()))
                .ReturnsAsync(new List<ApplicationUser>
                {
                    new() { Id = "u-1", CreatedDate = new DateTime(2026, 11, 1) },
                    new() { Id = "u-2", CreatedDate = new DateTime(2026, 11, 3) }
                });

            var result = await _sut.GetUserGrowthData(start, end, 3);

            Assert.NotEmpty(result.Labels);
            Assert.NotEmpty(result.NewUsers);
        }

        [Fact]
        public async Task GetUserAnalytics_UsesRealDbCounts_AndDoesNotFabricateRegistrationSources()
        {
            _userRepoMock.Setup(r => r.GetTotalUsersCountAsync()).ReturnsAsync(17);
            _userRepoMock.Setup(r => r.GetUsersByDateRangeAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>())).ReturnsAsync(new List<ApplicationUser>());
            _roleRepoMock.Setup(r => r.GetAllRoleNamesAsync()).ReturnsAsync(new List<string>());
            _userRepoMock.Setup(r => r.GetNewUsersCountAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>())).ReturnsAsync(3);
            _securityRepoMock.Setup(r => r.CountAsync(It.IsAny<Expression<Func<SecurityActivity, bool>>>(), default)).ReturnsAsync(9);
            _orderRepoMock.Setup(r => r.CountAsync(It.IsAny<Expression<Func<OrderHeader, bool>>>(), default)).ReturnsAsync(4);

            var result = await _sut.GetUserAnalytics(7);

            Assert.Equal(17, result.TotalUsers);
            Assert.Equal(3, result.RecentActivity.NewUsersToday);
            Assert.Equal(9, result.RecentActivity.LoginsLast24Hours);
            Assert.Equal(4, result.RecentActivity.PurchasesYesterday);
            Assert.Single(result.RegistrationSources.Sources);
            Assert.Equal("Unknown (Not Recorded)", result.RegistrationSources.Sources[0]);
            Assert.Equal(17, result.RegistrationSources.Counts[0]);
        }
    }
}
