using LushThreads.Application.Interfaces;
using LushThreads.Application.ServiceInterfaces;
using LushThreads.Application.Services;
using LushThreads.Application.ViewModels.Common;
using LushThreads.Domain.Entites;
using Moq;
using System.Linq.Expressions;

namespace LushThreads.Tests
{
    public class DeviceTrackingServiceTests
    {
        private readonly Mock<IUserDeviceRepository> _deviceRepoMock = new();
        private readonly Mock<ISecurityActivityRepository> _securityRepoMock = new();
        private readonly Mock<IIpLocationService> _ipLocationMock = new();
        private readonly DeviceTrackingService _sut;

        public DeviceTrackingServiceTests()
        {
            _sut = new DeviceTrackingService(_deviceRepoMock.Object, _securityRepoMock.Object, _ipLocationMock.Object);
        }

        [Fact]
        public void NormalizeIpAddress_NormalizesLoopbackAndInvalidValues()
        {
            Assert.Equal("127.0.0.1", _sut.NormalizeIpAddress("::1"));
            Assert.Equal("203.0.113.5", _sut.NormalizeIpAddress("::ffff:203.0.113.5"));
            Assert.Equal("Unknown", _sut.NormalizeIpAddress(null));
            Assert.Equal("Unknown", _sut.NormalizeIpAddress("not-an-ip"));
        }

        [Fact]
        public async Task TrackUserDeviceAsync_CreatesNewDevice_WhenTokenNotFound()
        {
            var user = new ApplicationUser { Id = "u-1" };
            var clientInfo = new ClientRequestInfo(
                "127.0.0.1",
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) Chrome/124.0",
                null);

            _ipLocationMock.Setup(x => x.GetLocationFromIpAsync(It.IsAny<string>())).ReturnsAsync("Cairo, Egypt");
            _deviceRepoMock
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<UserDevice, bool>>>(), null, false, default))
                .ReturnsAsync((UserDevice)null!);

            var token = await _sut.TrackUserDeviceAsync(user, clientInfo);

            Assert.False(string.IsNullOrWhiteSpace(token));
            _deviceRepoMock.Verify(r => r.CreateAsync(It.Is<UserDevice>(d => d.UserId == "u-1"), default), Times.Once);
            _securityRepoMock.Verify(r => r.CreateAsync(It.Is<SecurityActivity>(s => s.UserId == "u-1"), default), Times.Once);
        }
    }
}
