using LushThreads.Application.ServiceInterfaces;
using LushThreads.Domain.Constants;
using LushThreads.Domain.Entites;
using LushThreads.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using System.Collections.Concurrent;
using System.Net;
using System.Text.RegularExpressions;
using System.Web;

namespace LushThreads.Tests
{
    public class SecurityIntegrationTests : IClassFixture<SecurityIntegrationTests.TestWebAppFactory>
    {
        private readonly TestWebAppFactory _factory;

        public SecurityIntegrationTests(TestWebAppFactory factory)
        {
            _factory = factory;
        }

        public class TestWebAppFactory : WebApplicationFactory<LushThreads.Web.Areas.Customer.Controllers.HomeController>
        {
            private readonly string _dbName = "LushThreads-SecurityTests-" + Guid.NewGuid().ToString("N");
            public ConcurrentDictionary<string, string> LastEmailByRecipient { get; } = new(StringComparer.OrdinalIgnoreCase);

            protected override void ConfigureWebHost(IWebHostBuilder builder)
            {
                builder.UseEnvironment("Development");
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll(typeof(IDbContextOptionsConfiguration<ApplicationDbContext>));
                    services.RemoveAll(typeof(DbContextOptions<ApplicationDbContext>));
                    services.RemoveAll(typeof(ApplicationDbContext));
                    services.AddDbContext<ApplicationDbContext>(options =>
                        options.UseInMemoryDatabase(_dbName));

                    services.RemoveAll(typeof(IEmailSender));
                    services.AddSingleton<IEmailSender>(new CapturingEmailSender(LastEmailByRecipient));
                });
            }

            private sealed class CapturingEmailSender(ConcurrentDictionary<string, string> store) : IEmailSender
            {
                public Task SendEmailAsync(string email, string subject, string htmlMessage)
                {
                    store[email] = htmlMessage;
                    return Task.CompletedTask;
                }
            }
        }

        private async Task<(string UserId, string VictimId)> SeedTwoUsersAsync()
        {
            using var scope = _factory.Services.CreateScope();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            var attacker = await userManager.FindByEmailAsync("attacker@test.local");
            if (attacker == null)
            {
                attacker = new ApplicationUser
                {
                    UserName = "attacker@test.local",
                    Email = "attacker@test.local",
                    Name = "Attacker User",
                    EmailConfirmed = true,
                    StreetAddress = "Attacker St 1"
                };
                await userManager.CreateAsync(attacker, "TestPass123!");
                await userManager.AddToRoleAsync(attacker, SD.User);
            }

            var victim = await userManager.FindByEmailAsync("victim@test.local");
            if (victim == null)
            {
                victim = new ApplicationUser
                {
                    UserName = "victim@test.local",
                    Email = "victim@test.local",
                    Name = "Victim User",
                    EmailConfirmed = false,
                    StreetAddress = "Victim Original St"
                };
                await userManager.CreateAsync(victim, "VictimPass123!");
                await userManager.AddToRoleAsync(victim, SD.User);
            }

            return (attacker.Id, victim.Id);
        }

        private static async Task<string> ExtractAntiForgeryTokenAsync(HttpClient client, string url)
        {
            var html = await client.GetStringAsync(url);
            var match = Regex.Match(html, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""");
            Assert.True(match.Success, $"Antiforgery token not found in {url}");
            return match.Groups[1].Value;
        }

        private async Task SignInClientAsync(HttpClient client, string email, string password)
        {
            var token = await ExtractAntiForgeryTokenAsync(client, "/Customer/Account/Login");
            var response = await client.PostAsync("/Customer/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
                ["Email"] = email,
                ["Password"] = password
            }));
            Assert.True(
                response.StatusCode == HttpStatusCode.Redirect || response.StatusCode == HttpStatusCode.OK,
                $"Login failed with {response.StatusCode}");
        }

        [Fact]
        public async Task ResetPassword_WithoutValidToken_CannotChangeVictimPassword()
        {
            await SeedTwoUsersAsync();
            var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

            var token = await ExtractAntiForgeryTokenAsync(client, "/Customer/Account/ForgotPassword");
            var response = await client.PostAsync("/Customer/Account/ResetPassword", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
                ["Email"] = "victim@test.local",
                ["Token"] = "forged-or-empty-token",
                ["NewPassword"] = "Hacked1234!",
                ["ConfirmPassword"] = "Hacked1234!"
            }));

            Assert.Equal(HttpStatusCode.OK, response.StatusCode); // Returns View with ModelState error

            using var scope = _factory.Services.CreateScope();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var victim = await userManager.FindByEmailAsync("victim@test.local");
            Assert.NotNull(victim);
            Assert.True(await userManager.CheckPasswordAsync(victim!, "VictimPass123!"));
            Assert.False(await userManager.CheckPasswordAsync(victim!, "Hacked1234!"));
        }

        [Fact]
        public async Task SettingController_UpdatePrimaryAddress_IgnoresCallerSuppliedUserId()
        {
            var (_, victimId) = await SeedTwoUsersAsync();
            var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            await SignInClientAsync(client, "attacker@test.local", "TestPass123!");

            var token = await ExtractAntiForgeryTokenAsync(client, "/Customer/Setting/Index");
            var response = await client.PostAsync("/Customer/Setting/UpdatePrimaryAddress", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
                ["userId"] = victimId,
                ["addressValue"] = "Hijacked Address 999"
            }));

            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

            using var scope = _factory.Services.CreateScope();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var victim = await userManager.FindByIdAsync(victimId);
            Assert.Equal("Victim Original St", victim!.StreetAddress);
        }

        [Fact]
        public async Task PostEndpoints_WithoutAntiForgeryToken_Return400BadRequest()
        {
            await SeedTwoUsersAsync();
            var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            await SignInClientAsync(client, "attacker@test.local", "TestPass123!");

            var cartResp = await client.PostAsync("/Customer/Cart/AddToCart", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["productId"] = "1",
                ["quantity"] = "1"
            }));
            Assert.Equal(HttpStatusCode.BadRequest, cartResp.StatusCode);

            var settingResp = await client.PostAsync("/Customer/Setting/ChangeLanguage", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["PreferredLanguage"] = "ar"
            }));
            Assert.Equal(HttpStatusCode.BadRequest, settingResp.StatusCode);
        }

        [Fact]
        public async Task AdminGetMutations_AreRejected()
        {
            var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            await SignInClientAsync(client, SD.DemoAdminEmail, "Admin1234@");

            Assert.Equal(HttpStatusCode.MethodNotAllowed, (await client.GetAsync("/Admin/Brand/Delete/1")).StatusCode);
            Assert.Equal(HttpStatusCode.MethodNotAllowed, (await client.GetAsync("/Admin/Category/Delete/1")).StatusCode);
            Assert.Equal(HttpStatusCode.MethodNotAllowed, (await client.GetAsync("/Admin/Product/Delete/1")).StatusCode);
            Assert.Equal(HttpStatusCode.MethodNotAllowed, (await client.GetAsync("/Admin/User/LockUnlock?userId=1")).StatusCode);
        }

        [Fact]
        public async Task LegitimateWorkflows_DemoAdminDashboardAndCartWithAntiforgery_Succeed()
        {
            var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            await SignInClientAsync(client, SD.DemoAdminEmail, "Admin1234@");

            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Admin/Product/Index")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Admin/Order/Index")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Admin/User/Index")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Admin/Activity/Index")).StatusCode);

            var token = await ExtractAntiForgeryTokenAsync(client, "/Customer/Home/Shop");
            var cartResp = await client.PostAsync("/Customer/Cart/AddToCart", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
                ["productId"] = "1",
                ["quantity"] = "1",
                ["size"] = "M"
            }));
            Assert.NotEqual(HttpStatusCode.BadRequest, cartResp.StatusCode);
            Assert.NotEqual(HttpStatusCode.Unauthorized, cartResp.StatusCode);
        }

        [Fact]
        public async Task LegitimateWorkflow_ForgotPasswordOtpAndReset_AllowsLoginWithNewPassword()
        {
            const string email = "resetflow@test.local";
            using (var scope = _factory.Services.CreateScope())
            {
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                if (await userManager.FindByEmailAsync(email) == null)
                {
                    await userManager.CreateAsync(new ApplicationUser
                    {
                        UserName = email,
                        Email = email,
                        Name = "Reset Flow User",
                        EmailConfirmed = true
                    }, "OldPass123!");
                }
            }

            var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

            // 1. Request password reset OTP
            var forgotToken = await ExtractAntiForgeryTokenAsync(client, "/Customer/Account/ForgotPassword");
            var forgotResp = await client.PostAsync("/Customer/Account/ForgotPassword", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = forgotToken,
                ["Email"] = email
            }));
            Assert.Equal(HttpStatusCode.Redirect, forgotResp.StatusCode);

            Assert.True(_factory.LastEmailByRecipient.TryGetValue(email, out var emailBody));
            var otpMatch = Regex.Match(emailBody!, @"(?<![#\w])(\d{6})(?!\w)");
            Assert.True(otpMatch.Success, "Expected 6-digit OTP code in captured email.");
            var otpCode = otpMatch.Groups[1].Value;

            // 2. Verify OTP code
            var verifyPageToken = await ExtractAntiForgeryTokenAsync(client, $"/Customer/Account/VerifyResetCode?email={Uri.EscapeDataString(email)}");
            var verifyResp = await client.PostAsync("/Customer/Account/VerifyResetCode", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = verifyPageToken,
                ["Email"] = email,
                ["Code"] = otpCode
            }));
            Assert.Equal(HttpStatusCode.Redirect, verifyResp.StatusCode);
            var resetLocation = verifyResp.Headers.Location!.ToString();

            // 3. Submit new password using verified reset token from the ResetPassword form
            var resetPageHtml = await (await client.GetAsync(resetLocation)).Content.ReadAsStringAsync();
            var resetPageToken = Regex.Match(resetPageHtml, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""").Groups[1].Value;
            var formResetToken = WebUtility.HtmlDecode(
                Regex.Match(resetPageHtml, @"name=""Token""[^>]*value=""([^""]+)""").Groups[1].Value);
            Assert.False(string.IsNullOrWhiteSpace(formResetToken));

            var resetResp = await client.PostAsync("/Customer/Account/ResetPassword", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = resetPageToken,
                ["Email"] = email,
                ["Token"] = formResetToken,
                ["NewPassword"] = "NewPass123!",
                ["ConfirmPassword"] = "NewPass123!"
            }));
            Assert.Equal(HttpStatusCode.Redirect, resetResp.StatusCode);

            // 4. Sign in with the new password
            var freshClient = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            var loginToken = await ExtractAntiForgeryTokenAsync(freshClient, "/Customer/Account/Login");
            var loginResp = await freshClient.PostAsync("/Customer/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = loginToken,
                ["Email"] = email,
                ["Password"] = "NewPass123!"
            }));
            Assert.Equal(HttpStatusCode.Redirect, loginResp.StatusCode);
            Assert.DoesNotContain("Login", loginResp.Headers.Location?.ToString() ?? "", StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task EndToEndCheckout_AndUnauthorizedOrderAccess_BehaveCorrectly()
        {
            var stripeMock = new Mock<IStripePaymentGateway>();
            PaymentSessionCreateRequest? capturedCreate = null;
            stripeMock.Setup(s => s.CreateCheckoutSessionAsync(It.IsAny<PaymentSessionCreateRequest>(), default))
                .Callback<PaymentSessionCreateRequest, CancellationToken>((req, _) => capturedCreate = req)
                .ReturnsAsync((PaymentSessionCreateRequest req, CancellationToken _) =>
                    new PaymentSessionResult($"cs_e2e_{req.OrderId}", $"pi_e2e_{req.OrderId}", req.SuccessUrl.Replace("{CHECKOUT_SESSION_ID}", $"cs_e2e_{req.OrderId}")));

            stripeMock.Setup(s => s.GetCheckoutSessionAsync(It.IsAny<string>(), default))
                .ReturnsAsync((string sid, CancellationToken _) =>
                    new PaymentSessionDetails(
                        sid,
                        "paid",
                        "usd",
                        capturedCreate!.LineItems.Sum(li => li.UnitAmountCents * li.Quantity),
                        $"pi_e2e_{capturedCreate.OrderId}",
                        "cus_e2e",
                        new Dictionary<string, string>
                        {
                            ["orderId"] = capturedCreate.OrderId.ToString(),
                            ["userId"] = capturedCreate.UserId
                        }));

            using var factory = _factory.WithWebHostBuilder(builder =>
            {
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll(typeof(IStripePaymentGateway));
                    services.AddSingleton(stripeMock.Object);
                });
            });

            var (attackerId, _) = await SeedTwoUsersAsync();
            int seededProductId;
            string buyerId;
            using (var scope = factory.Services.CreateScope())
            {
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                var buyer = await userManager.FindByEmailAsync("e2ebuyer@test.local");
                if (buyer == null)
                {
                    buyer = new ApplicationUser
                    {
                        UserName = "e2ebuyer@test.local",
                        Email = "e2ebuyer@test.local",
                        Name = "E2E Buyer",
                        EmailConfirmed = true
                    };
                    await userManager.CreateAsync(buyer, "BuyerPass123!");
                    await userManager.AddToRoleAsync(buyer, SD.User);
                }
                buyerId = buyer.Id;

                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var prod = new Product
                {
                    Product_Name = "E2E Hoodie",
                    Product_Description = "Desc",
                    Product_Price = 50m,
                    Product_Color = "Black",
                    imgUrl = "/img/e2e.png",
                    Category_Id = 1,
                    brand_Id = 1
                };
                db.Products.Add(prod);
                await db.SaveChangesAsync();
                db.Stocks.Add(new Stock { Product_Id = prod.Product_Id, Size = "M", Quantity = 4 });
                await db.SaveChangesAsync();
                seededProductId = prod.Product_Id;
            }

            // Buyer adds to cart and checks out via Stripe
            var victimClient = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            await SignInClientAsync(victimClient, "e2ebuyer@test.local", "BuyerPass123!");

            var shopToken = await ExtractAntiForgeryTokenAsync(victimClient, "/Customer/Home/Shop");
            var addResp = await victimClient.PostAsync("/Customer/Cart/AddToCart", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = shopToken,
                ["productId"] = seededProductId.ToString(),
                ["quantity"] = "2",
                ["size"] = "M"
            }));
            Assert.Equal(HttpStatusCode.OK, addResp.StatusCode);

            var summaryToken = await ExtractAntiForgeryTokenAsync(victimClient, "/Customer/Cart/Summary");
            var checkoutResp = await victimClient.PostAsync("/Customer/Cart/Summary", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = summaryToken,
                ["selectedPaymentMethod"] = "credit",
                ["isFinalSubmission"] = "true",
                ["OrderHeader.Name"] = "Victim User",
                ["OrderHeader.PhoneNumber"] = "555-0100",
                ["OrderHeader.StreetAddress"] = "123 Main St",
                ["OrderHeader.Country"] = "US",
                ["OrderHeader.PostalCode"] = "10001"
            }));
            Assert.Equal(HttpStatusCode.Redirect, checkoutResp.StatusCode);
            Assert.NotNull(capturedCreate);

            var orderId = capturedCreate!.OrderId;
            var sessionId = $"cs_e2e_{orderId}";

            // Attacker tries to confirm or cancel victim's order -> rejected
            var attackerClient = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            await SignInClientAsync(attackerClient, "attacker@test.local", "TestPass123!");

            var attackerConfirm = await attackerClient.GetAsync($"/Customer/Cart/OrderConfirmation/{orderId}?session_id={sessionId}");
            Assert.Equal(HttpStatusCode.Redirect, attackerConfirm.StatusCode); // Redirected to Cart/Index with Error

            var attackerCancelToken = await ExtractAntiForgeryTokenAsync(attackerClient, "/Customer/Setting/Index");
            var attackerCancel = await attackerClient.PostAsync("/Customer/Profile/CancelOrder", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = attackerCancelToken,
                ["id"] = orderId.ToString()
            }));
            Assert.Equal(HttpStatusCode.Redirect, attackerCancel.StatusCode);

            // Victim confirms their own order -> 200 OK, Approved, stock deducted once (4 - 2 = 2)
            var confirmResp = await victimClient.GetAsync($"/Customer/Cart/OrderConfirmation/{orderId}?session_id={sessionId}");
            Assert.Equal(HttpStatusCode.OK, confirmResp.StatusCode);

            using (var verifyScope = factory.Services.CreateScope())
            {
                var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var order = await db.OrderHeaders.AsNoTracking().SingleAsync(o => o.Id == orderId);
                var stock = await db.Stocks.AsNoTracking().SingleAsync(s => s.Product_Id == seededProductId && s.Size == "M");
                Assert.Equal(SD.StatusApproved, order.OrderStatus);
                Assert.Equal(SD.PaymentStatusApproved, order.PaymentStatus);
                Assert.Equal(2, stock.Quantity);
                Assert.False(await db.CartItems.AnyAsync(c => c.UserId == buyerId));
            }
        }
    }
}
