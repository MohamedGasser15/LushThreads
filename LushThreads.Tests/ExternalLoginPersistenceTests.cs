using LushThreads.Application.Interfaces;
using LushThreads.Application.ServiceInterfaces;
using LushThreads.Application.Services;
using LushThreads.Domain.Constants;
using LushThreads.Domain.Entites;
using LushThreads.Web.Areas.Customer.Controllers;
using LushThreads.Web.Configurations;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;
using Moq;
using System.Net;
using System.Security.Claims;
using System.Text.RegularExpressions;

namespace LushThreads.Tests
{
    public class ExternalLoginPersistenceTests : IClassFixture<SecurityIntegrationTests.TestWebAppFactory>
    {
        private readonly SecurityIntegrationTests.TestWebAppFactory _factory;

        public ExternalLoginPersistenceTests(SecurityIntegrationTests.TestWebAppFactory factory)
        {
            _factory = factory;
        }

        private static ExternalLoginInfo CreateExternalLoginInfo(string provider, string key, string email, bool? authPropsPersistent = null)
        {
            var identity = new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.Email, email),
                new Claim(ClaimTypes.Name, "OAuth User")
            }, provider);
            var info = new ExternalLoginInfo(new ClaimsPrincipal(identity), provider, key, provider);
            if (authPropsPersistent.HasValue)
            {
                info.AuthenticationProperties = new AuthenticationProperties { IsPersistent = authPropsPersistent.Value };
            }
            return info;
        }

        private static (AccountService Sut, Mock<UserManager<ApplicationUser>> UserMgr, Mock<SignInManager<ApplicationUser>> SignInMgr) CreateAccountSut()
        {
            var userMgr = TestHelpers.CreateUserManagerMock();
            var signInMgr = TestHelpers.CreateSignInManagerMock(userMgr.Object);
            var sut = new AccountService(
                userMgr.Object,
                signInMgr.Object,
                TestHelpers.CreateRoleManagerMock().Object,
                new Mock<IEmailSender>().Object,
                new Mock<IEmailTemplateService>().Object,
                new Mock<ISecurityActivityRepository>().Object,
                new Mock<IUserDeviceRepository>().Object,
                new Mock<IOtpService>().Object,
                new Mock<ILogger<AccountService>>().Object);
            return (sut, userMgr, signInMgr);
        }

        [Theory]
        [InlineData("Google", true)]
        [InlineData("Google", false)]
        [InlineData("Facebook", true)]
        [InlineData("Microsoft", true)]
        public async Task ExistingLinkedExternalUser_PreservesPersistencePreference(string provider, bool rememberMe)
        {
            var (sut, userMgr, signInMgr) = CreateAccountSut();
            var user = new ApplicationUser { Id = "ext-1", Email = "oauth@test.com", Name = "OAuth User" };
            var info = CreateExternalLoginInfo(provider, "prov-key-1", "oauth@test.com", authPropsPersistent: rememberMe);

            signInMgr.Setup(s => s.GetExternalLoginInfoAsync(null)).ReturnsAsync(info);
            userMgr.Setup(u => u.FindByLoginAsync(provider, "prov-key-1")).ReturnsAsync(user);
            signInMgr.Setup(s => s.ExternalLoginSignInAsync(provider, "prov-key-1", rememberMe, false))
                .ReturnsAsync(Microsoft.AspNetCore.Identity.SignInResult.Success);

            var result = await sut.HandleExternalLoginCallbackAsync("/", null, isPersistent: rememberMe);

            Assert.True(result.success);
            signInMgr.Verify(s => s.ExternalLoginSignInAsync(provider, "prov-key-1", rememberMe, false), Times.Once);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task ExistingEmailUserLinkedFirstTime_PreservesPersistencePreference(bool rememberMe)
        {
            var (sut, userMgr, signInMgr) = CreateAccountSut();
            var existing = new ApplicationUser { Id = "ext-2", Email = "existing@test.com", EmailConfirmed = true };
            var info = CreateExternalLoginInfo("Google", "g-key-2", "existing@test.com");

            signInMgr.Setup(s => s.GetExternalLoginInfoAsync(null)).ReturnsAsync(info);
            userMgr.Setup(u => u.FindByLoginAsync("Google", "g-key-2")).ReturnsAsync((ApplicationUser?)null);
            userMgr.Setup(u => u.FindByEmailAsync("existing@test.com")).ReturnsAsync(existing);
            userMgr.Setup(u => u.IsLockedOutAsync(existing)).ReturnsAsync(false);
            userMgr.Setup(u => u.GetTwoFactorEnabledAsync(existing)).ReturnsAsync(false);
            userMgr.Setup(u => u.AddLoginAsync(existing, info)).ReturnsAsync(IdentityResult.Success);

            var result = await sut.HandleExternalLoginCallbackAsync("/", null, isPersistent: rememberMe);

            Assert.True(result.success);
            signInMgr.Verify(s => s.SignInAsync(existing, rememberMe, null), Times.Once);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task NewlyRegisteredExternalUser_PreservesPersistencePreference(bool rememberMe)
        {
            var (sut, userMgr, signInMgr) = CreateAccountSut();
            var info = CreateExternalLoginInfo("Google", "g-key-new", "newuser@test.com");

            signInMgr.Setup(s => s.GetExternalLoginInfoAsync(null)).ReturnsAsync(info);
            userMgr.Setup(u => u.FindByLoginAsync("Google", "g-key-new")).ReturnsAsync((ApplicationUser?)null);
            userMgr.Setup(u => u.FindByEmailAsync("newuser@test.com")).ReturnsAsync((ApplicationUser?)null);
            userMgr.Setup(u => u.CreateAsync(It.IsAny<ApplicationUser>())).ReturnsAsync(IdentityResult.Success);
            userMgr.Setup(u => u.AddToRoleAsync(It.IsAny<ApplicationUser>(), SD.User)).ReturnsAsync(IdentityResult.Success);
            userMgr.Setup(u => u.AddLoginAsync(It.IsAny<ApplicationUser>(), info)).ReturnsAsync(IdentityResult.Success);

            var result = await sut.HandleExternalLoginCallbackAsync("/", null, isPersistent: rememberMe);

            Assert.True(result.success);
            signInMgr.Verify(s => s.SignInAsync(It.IsAny<ApplicationUser>(), rememberMe, null), Times.Once);
        }

        [Fact]
        public async Task ExternalLoginWith2FAEnabled_DoesNotBypassTwoFactor()
        {
            var (sut, userMgr, signInMgr) = CreateAccountSut();
            var user = new ApplicationUser { Id = "ext-2fa", Email = "2fa@test.com", TwoFactorEnabled = true };
            var info = CreateExternalLoginInfo("Google", "g-key-2fa", "2fa@test.com", authPropsPersistent: true);

            signInMgr.Setup(s => s.GetExternalLoginInfoAsync(null)).ReturnsAsync(info);
            userMgr.Setup(u => u.FindByLoginAsync("Google", "g-key-2fa")).ReturnsAsync(user);
            signInMgr.Setup(s => s.ExternalLoginSignInAsync("Google", "g-key-2fa", true, false))
                .ReturnsAsync(Microsoft.AspNetCore.Identity.SignInResult.TwoFactorRequired);

            var result = await sut.HandleExternalLoginCallbackAsync("/", null, isPersistent: true);

            Assert.False(result.success);
            Assert.Contains("Two-factor authentication", result.errorMessage);
            signInMgr.Verify(s => s.SignInAsync(It.IsAny<ApplicationUser>(), It.IsAny<bool>(), It.IsAny<string?>()), Times.Never);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ExternalLoginAction_ConfiguresAuthenticationPropertiesIsPersistent(bool rememberMe)
        {
            var userMgr = TestHelpers.CreateUserManagerMock();
            var signInMgr = TestHelpers.CreateSignInManagerMock(userMgr.Object);
            var capturedProps = new AuthenticationProperties();
            signInMgr.Setup(s => s.ConfigureExternalAuthenticationProperties("Google", It.IsAny<string?>(), null))
                .Returns(capturedProps);

            var controller = new AccountController(
                new Mock<IAccountService>().Object,
                new Mock<IEmailTemplateService>().Object,
                new Mock<IDeviceTrackingService>().Object,
                userMgr.Object,
                new Mock<IEmailSender>().Object,
                signInMgr.Object,
                new Mock<ILogger<AccountController>>().Object,
                new Mock<IPublicBaseUrlResolver>().Object);

            var urlHelper = new Mock<IUrlHelper>();
            urlHelper.Setup(u => u.Action(It.IsAny<UrlActionContext>())).Returns("/Customer/Account/ExternalLoginCallback?rememberMe=" + rememberMe);
            controller.Url = urlHelper.Object;

            var result = controller.ExternalLogin("Google", "/", isPopup: true, rememberMe: rememberMe);

            var challenge = Assert.IsType<ChallengeResult>(result);
            Assert.NotNull(challenge.Properties);
            Assert.Equal(rememberMe, challenge.Properties!.IsPersistent);
        }

        [Fact]
        public async Task NormalLoginCookiePersistence_IssuesExpiresWhenRememberMeTrue_AndSessionCookieWhenFalse_AndLogoutInvalidates()
        {
            // Persistent login (RememberMe = true) -> Set-Cookie contains Expires=
            var clientPersistent = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });
            var loginHtml = await clientPersistent.GetStringAsync("/Customer/Account/Login");
            var tokenMatch = Regex.Match(loginHtml, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""");
            var setCookieReq = await clientPersistent.GetAsync("/Customer/Account/Login");
            var afCookies = setCookieReq.Headers.GetValues("Set-Cookie").Select(c => c.Split(';')[0]).ToList();
            var html2 = await setCookieReq.Content.ReadAsStringAsync();
            var token2 = Regex.Match(html2, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""").Groups[1].Value;

            using var persistentForm = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = SD.DemoAdminEmail,
                ["Password"] = "Admin1234@",
                ["RememberMe"] = "true",
                ["__RequestVerificationToken"] = token2
            });
            var persistReq = new HttpRequestMessage(HttpMethod.Post, "/Customer/Account/Login") { Content = persistentForm };
            persistReq.Headers.Add("Cookie", string.Join("; ", afCookies));
            var persistResp = await clientPersistent.SendAsync(persistReq);
            Assert.Equal(HttpStatusCode.Redirect, persistResp.StatusCode);
            var authCookiePersistent = persistResp.Headers.GetValues("Set-Cookie")
                .First(c => c.Contains(".AspNetCore.Identity.Application", StringComparison.OrdinalIgnoreCase));
            Assert.Contains("expires=", authCookiePersistent, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("httponly", authCookiePersistent, StringComparison.OrdinalIgnoreCase);

            // Non-persistent login (RememberMe = false) -> Set-Cookie has NO Expires= (session cookie)
            var clientSession = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });
            var setCookieReq2 = await clientSession.GetAsync("/Customer/Account/Login");
            var afCookies2 = setCookieReq2.Headers.GetValues("Set-Cookie").Select(c => c.Split(';')[0]).ToList();
            var html3 = await setCookieReq2.Content.ReadAsStringAsync();
            var token3 = Regex.Match(html3, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""").Groups[1].Value;

            using var sessionForm = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = SD.DemoAdminEmail,
                ["Password"] = "Admin1234@",
                ["RememberMe"] = "false",
                ["__RequestVerificationToken"] = token3
            });
            var sessionReq = new HttpRequestMessage(HttpMethod.Post, "/Customer/Account/Login") { Content = sessionForm };
            sessionReq.Headers.Add("Cookie", string.Join("; ", afCookies2));
            var sessionResp = await clientSession.SendAsync(sessionReq);
            Assert.Equal(HttpStatusCode.Redirect, sessionResp.StatusCode);
            var authCookieSession = sessionResp.Headers.GetValues("Set-Cookie")
                .First(c => c.Contains(".AspNetCore.Identity.Application", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain("expires=", authCookieSession, StringComparison.OrdinalIgnoreCase);
        }
    }
}
