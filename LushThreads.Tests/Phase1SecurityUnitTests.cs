using LushThreads.Application.Interfaces;
using LushThreads.Application.ServiceInterfaces;
using LushThreads.Application.Services;
using LushThreads.Application.ViewModels.Products;
using LushThreads.Domain.Constants;
using LushThreads.Domain.Entites;
using LushThreads.Infrastructure.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SkiaSharp;
using System.Net;
using System.Text;

namespace LushThreads.Tests
{
    public class Phase1SecurityUnitTests
    {
        [Fact]
        public async Task DemoAdmin_CannotBeDeletedLockedOrDemoted_InUserService()
        {
            var userManager = TestHelpers.CreateUserManagerMock();
            var roleManager = TestHelpers.CreateRoleManagerMock();
            var roleRepo = new Mock<IRoleRepository>();
            var deviceRepo = new Mock<IUserDeviceRepository>();
            var activity = new Mock<IAdminActivityService>();

            var demoAdmin = new ApplicationUser { Id = "demo-1", Email = SD.DemoAdminEmail, Name = "Demo Admin" };
            userManager.Setup(m => m.FindByIdAsync("demo-1")).ReturnsAsync(demoAdmin);
            roleManager.Setup(m => m.FindByIdAsync("role-user")).ReturnsAsync(new IdentityRole { Id = "role-user", Name = SD.User });

            var sut = new UserService(
                userManager.Object,
                roleManager.Object,
                roleRepo.Object,
                deviceRepo.Object,
                activity.Object,
                NullLogger<UserService>.Instance);

            Assert.False(await sut.DeleteUserAsync("demo-1", "admin-2", "127.0.0.1"));
            var (lockSuccess, _, _) = await sut.LockUnlockUserAsync("demo-1", "admin-2", "127.0.0.1");
            Assert.False(lockSuccess);
            Assert.False(await sut.UpdateUserAsync(new ApplicationUser { Id = "demo-1", Name = "Changed", RoleId = "role-user" }, "admin-2", "127.0.0.1"));

            userManager.Verify(m => m.DeleteAsync(It.IsAny<ApplicationUser>()), Times.Never);
        }

        [Fact]
        public async Task DemoAdmin_ProtectedInProfileService_FromPasswordEmailPhoneAnd2FAChanges()
        {
            var userManager = TestHelpers.CreateUserManagerMock();
            var demoAdmin = new ApplicationUser { Id = "demo-1", Email = SD.DemoAdminEmail, EmailConfirmed = true };
            userManager.Setup(m => m.FindByIdAsync("demo-1")).ReturnsAsync(demoAdmin);

            var sut = new ProfileService(
                userManager.Object,
                new Mock<IOrderRepository>().Object,
                new Mock<IOrderDetailRepository>().Object,
                new Mock<IStockRepository>().Object,
                new Mock<IStripePaymentGateway>().Object,
                new Mock<IAppTransactionManager>().Object,
                new Mock<IUserDeviceRepository>().Object,
                new Mock<ISecurityActivityRepository>().Object,
                new Mock<IAdminActivityService>().Object,
                new Mock<IEmailSender>().Object,
                new Mock<IEmailTemplateService>().Object,
                new Mock<IOtpService>().Object,
                NullLogger<ProfileService>.Instance);

            await Assert.ThrowsAsync<InvalidOperationException>(() => sut.UpdateEmailAsync("demo-1", "evil@test.com"));
            await Assert.ThrowsAsync<InvalidOperationException>(() => sut.UpdatePhoneAsync("demo-1", "01000000000"));
            await Assert.ThrowsAsync<InvalidOperationException>(() => sut.ChangePasswordAsync("demo-1", "Admin1234@", "NewPass123!", "127.0.0.1"));
            await Assert.ThrowsAsync<InvalidOperationException>(() => sut.Initiate2FASetupAsync("demo-1"));
            await Assert.ThrowsAsync<InvalidOperationException>(() => sut.Disable2FAAsync("demo-1"));
            Assert.False(await sut.VerifyAndEnable2FAAsync("demo-1", "123456"));
        }

        [Fact]
        public async Task AccountService_ProtectsDemoAdmin_AndEnforcesLockoutForRegularUsers()
        {
            var userManager = TestHelpers.CreateUserManagerMock();
            var signInManager = TestHelpers.CreateSignInManagerMock(userManager.Object);
            var roleManager = TestHelpers.CreateRoleManagerMock();

            var demoAdmin = new ApplicationUser { Id = "demo-1", Email = SD.DemoAdminEmail };
            var regularUser = new ApplicationUser { Id = "u-1", Email = "user@test.com" };

            userManager.Setup(m => m.FindByEmailAsync(SD.DemoAdminEmail)).ReturnsAsync(demoAdmin);
            userManager.Setup(m => m.CheckPasswordAsync(demoAdmin, "wrong")).ReturnsAsync(false);

            userManager.Setup(m => m.FindByEmailAsync("user@test.com")).ReturnsAsync(regularUser);
            userManager.Setup(m => m.IsLockedOutAsync(regularUser)).ReturnsAsync(true);

            var sut = new AccountService(
                userManager.Object,
                signInManager.Object,
                roleManager.Object,
                new Mock<IEmailSender>().Object,
                new Mock<IEmailTemplateService>().Object,
                new Mock<ISecurityActivityRepository>().Object,
                new Mock<IUserDeviceRepository>().Object,
                new Mock<IOtpService>().Object,
                NullLogger<AccountService>.Instance);

            // Wrong password on demo admin must NOT trigger AccessFailedAsync lockout
            var demoLogin = await sut.ValidateLoginAsync(SD.DemoAdminEmail, "wrong");
            Assert.False(demoLogin.success);
            userManager.Verify(m => m.AccessFailedAsync(demoAdmin), Times.Never);

            // Demo admin cannot be reset
            var resetInit = await sut.InitiateForgotPasswordAsync(SD.DemoAdminEmail);
            Assert.False(resetInit.success);
            var resetExec = await sut.ResetPasswordAsync(SD.DemoAdminEmail, "any-token", "NewPass123!");
            Assert.False(resetExec.success);

            // Regular locked user is blocked
            var lockedLogin = await sut.ValidateLoginAsync("user@test.com", "Pass1234!");
            Assert.False(lockedLogin.success);
            Assert.Contains("locked", lockedLogin.errorMessage, StringComparison.OrdinalIgnoreCase);

            // Empty reset token is rejected
            var missingToken = await sut.ResetPasswordAsync("user@test.com", "", "NewPass123!");
            Assert.False(missingToken.success);
        }

        [Fact]
        public async Task ProductService_RejectsSvgAndInvalidImagePayloads()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), "lushthreads-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
            try
            {
                var envMock = new Mock<IWebHostEnvironment>();
                envMock.Setup(e => e.WebRootPath).Returns(tempRoot);

                var catRepo = new Mock<ICategoryRepository>();
                catRepo.Setup(r => r.GetAsync(It.IsAny<System.Linq.Expressions.Expression<Func<Category, bool>>>(), null, false, default))
                    .ReturnsAsync(new Category { Category_Id = 2, ParentCategoryId = 1 });

                var imageStorage = new LocalProductImageStorage(envMock.Object, NullLogger<LocalProductImageStorage>.Instance);
                var sut = new ProductService(
                    new Mock<IProductRepository>().Object,
                    new Mock<IBrandRepository>().Object,
                    catRepo.Object,
                    new Mock<IStockRepository>().Object,
                    imageStorage,
                    new Mock<IAdminActivityService>().Object,
                    NullLogger<ProductService>.Instance);

                var svgBytes = Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg'><script>alert(1)</script></svg>");
                using var ms = new MemoryStream(svgBytes);
                var svgFile = new ImageUploadInput(ms, "xss.svg", svgBytes.Length);

                var vm = new ProductViewModel
                {
                    Product = new Product
                    {
                        Product_Name = "Test",
                        Product_Description = "Desc",
                        Product_Price = 20m,
                        Product_Color = "Black",
                        Category_Id = 2,
                        brand_Id = 1
                    }
                };

                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    sut.UpsertProductAsync(vm, svgFile, null, "admin-1", "127.0.0.1"));

                // Fake PNG extension with invalid bytes
                var fakePng = Encoding.UTF8.GetBytes("not-actually-a-png-file");
                using var ms2 = new MemoryStream(fakePng);
                var fakeFile = new ImageUploadInput(ms2, "fake.png", fakePng.Length);
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    sut.UpsertProductAsync(vm, fakeFile, null, "admin-1", "127.0.0.1"));
            }
            finally
            {
                if (Directory.Exists(tempRoot))
                    Directory.Delete(tempRoot, recursive: true);
            }
        }

        [Fact]
        public void EmailTemplateService_HtmlEncodesUserFields_AndUsesLushThreadsBranding()
        {
            var sut = new EmailTemplateService();
            var user = new ApplicationUser { Name = "<script>alert(1)</script>", Email = "u@test.com" };

            var html = sut.Generate2FACodeEmail(user, "123456", "https://localhost/2fa");

            Assert.DoesNotContain("<script>alert(1)</script>", html);
            Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", html);
            Assert.DoesNotContain("Trendsvalley", html, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("LushThreads", html);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("YOUR_OTP_SECRET_KEY")]
        [InlineData("short-secret")]
        public void OtpSecretConfig_ThrowsInProduction_WhenMissingPlaceholderOrWeak(string? secret)
        {
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Otp:SecretKey"] = secret })
                .Build();
            var prodEnv = new StubHostEnvironment { EnvironmentName = Environments.Production };

            Assert.Throws<InvalidOperationException>(() => OtpService.ResolveHmacKey(config, prodEnv));
        }

        [Fact]
        public void OtpSecretConfig_AllowsEphemeralFallbackInDevelopmentAndTesting_AndAcceptsStrongSecretInProduction()
        {
            var emptyConfig = new ConfigurationBuilder().Build();
            var devEnv = new StubHostEnvironment { EnvironmentName = Environments.Development };
            var testEnv = new StubHostEnvironment { EnvironmentName = "Testing" };

            Assert.Equal(32, OtpService.ResolveHmacKey(emptyConfig, devEnv).Length);
            Assert.Equal(32, OtpService.ResolveHmacKey(emptyConfig, testEnv).Length);

            var strongConfig = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Otp:SecretKey"] = "prod-hmac-secret-key-with-more-than-32-bytes"
                })
                .Build();
            var prodEnv = new StubHostEnvironment { EnvironmentName = Environments.Production };

            Assert.True(OtpService.ResolveHmacKey(strongConfig, prodEnv).Length >= 32);
        }

        [Fact]
        public void DeviceTrackingService_IgnoresSpoofedXForwardedFor_AndNormalizesLoopback()
        {
            var sut = new DeviceTrackingService(
                new Mock<IUserDeviceRepository>().Object,
                new Mock<ISecurityActivityRepository>().Object,
                new Mock<IIpLocationService>().Object);

            var controller = new LushThreads.Web.Areas.Customer.Controllers.BaseController(
                TestHelpers.CreateUserManagerMock().Object,
                sut);
            var context = new DefaultHttpContext();
            context.Request.Headers["X-Forwarded-For"] = "203.0.113.99";
            context.Connection.RemoteIpAddress = IPAddress.IPv6Loopback;
            controller.ControllerContext = new Microsoft.AspNetCore.Mvc.ControllerContext { HttpContext = context };

            Assert.Equal("127.0.0.1", controller.GetClientIpAddress());

            context.Connection.RemoteIpAddress = IPAddress.Parse("198.51.100.42");
            Assert.Equal("198.51.100.42", controller.GetClientIpAddress());
        }

        [Fact]
        public async Task ProductService_RejectsCorruptedPngPayloadWithValidHeader_AndAcceptsValidDecodedPng()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), "lushthreads-img-decode-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
            try
            {
                var env = new Mock<IWebHostEnvironment>();
                env.Setup(e => e.WebRootPath).Returns(tempRoot);
                var prodRepo = new Mock<IProductRepository>();
                var catRepo = new Mock<ICategoryRepository>();
                catRepo.Setup(r => r.GetAsync(It.IsAny<System.Linq.Expressions.Expression<Func<Category, bool>>>(), null, false, default))
                    .ReturnsAsync(new Category { Category_Id = 2, ParentCategoryId = 1 });

                var imageStorage = new LocalProductImageStorage(env.Object, NullLogger<LocalProductImageStorage>.Instance);
                var sut = new ProductService(
                    prodRepo.Object,
                    new Mock<IBrandRepository>().Object,
                    catRepo.Object,
                    new Mock<IStockRepository>().Object,
                    imageStorage,
                    new Mock<IAdminActivityService>().Object,
                    NullLogger<ProductService>.Instance);

                var vm = new ProductViewModel
                {
                    Product = new Product
                    {
                        Product_Id = 0,
                        Product_Name = "Test",
                        Product_Description = "Desc",
                        Product_Price = 20m,
                        Product_Color = "Black",
                        Category_Id = 2,
                        brand_Id = 1
                    }
                };

                // Valid PNG signature + IHDR (1x1) but truncated/corrupted IDAT payload
                byte[] headerOnlyPng =
                [
                    0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
                    0x00, 0x00, 0x00, 0x0D, (byte)'I', (byte)'H', (byte)'D', (byte)'R',
                    0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01,
                    0x08, 0x06, 0x00, 0x00, 0x00, 0x1F, 0x15, 0xC4, 0x89
                ];
                using (var ms = new MemoryStream(headerOnlyPng))
                {
                    var corruptedFile = new ImageUploadInput(ms, "corrupt.png", headerOnlyPng.Length);
                    await Assert.ThrowsAsync<InvalidOperationException>(() =>
                        sut.UpsertProductAsync(vm, corruptedFile, null, "admin-1", "127.0.0.1"));
                }

                // Real 1x1 PNG encoded by SkiaSharp
                using var bitmap = new SKBitmap(1, 1);
                bitmap.SetPixel(0, 0, SKColors.Black);
                using var image = SKImage.FromBitmap(bitmap);
                using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);
                var validPngBytes = encoded.ToArray();

                using var validMs = new MemoryStream(validPngBytes);
                var validFile = new ImageUploadInput(validMs, "valid.png", validPngBytes.Length);
                await sut.UpsertProductAsync(vm, validFile, null, "admin-1", "127.0.0.1");

                prodRepo.Verify(r => r.CreateAsync(It.IsAny<Product>()), Times.Once);
            }
            finally
            {
                if (Directory.Exists(tempRoot))
                    Directory.Delete(tempRoot, recursive: true);
            }
        }

        [Fact]
        public async Task DemoAdmin_CannotDeleteOtherAdmins_InUserService()
        {
            var userManager = TestHelpers.CreateUserManagerMock();
            var roleManager = TestHelpers.CreateRoleManagerMock();

            var demoAdmin = new ApplicationUser { Id = "demo-1", Email = SD.DemoAdminEmail };
            var otherAdmin = new ApplicationUser { Id = "admin-2", Email = "realadmin@test.com" };

            userManager.Setup(m => m.FindByIdAsync("admin-2")).ReturnsAsync(otherAdmin);
            userManager.Setup(m => m.FindByIdAsync("demo-1")).ReturnsAsync(demoAdmin);
            userManager.Setup(m => m.IsInRoleAsync(otherAdmin, SD.Admin)).ReturnsAsync(true);

            var sut = new UserService(
                userManager.Object,
                roleManager.Object,
                new Mock<IRoleRepository>().Object,
                new Mock<IUserDeviceRepository>().Object,
                new Mock<IAdminActivityService>().Object,
                NullLogger<UserService>.Instance);

            Assert.False(await sut.DeleteUserAsync("admin-2", "demo-1", "127.0.0.1"));
            userManager.Verify(m => m.DeleteAsync(It.IsAny<ApplicationUser>()), Times.Never);
        }

        private sealed class StubHostEnvironment : IHostEnvironment
        {
            public string EnvironmentName { get; set; } = Environments.Development;
            public string ApplicationName { get; set; } = "LushThreads.Tests";
            public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
            public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        }
    }
}
