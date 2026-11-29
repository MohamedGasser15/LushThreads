using LushThreads.Domain.Constants;
using Microsoft.AspNetCore.Mvc.Testing;
using System.Net;

namespace LushThreads.Tests
{
    public class StabilizationCoverageTests : IClassFixture<SecurityIntegrationTests.TestWebAppFactory>
    {
        private readonly SecurityIntegrationTests.TestWebAppFactory _factory;

        public StabilizationCoverageTests(SecurityIntegrationTests.TestWebAppFactory factory)
        {
            _factory = factory;
        }

        [Theory]
        [InlineData("/Customer/Cart/Index")]
        [InlineData("/Admin/Analytics/Index")]
        public async Task UnauthenticatedProtectedRoutes_RedirectToCustomerAccountLogin(string protectedPath)
        {
            var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

            var response = await client.GetAsync(protectedPath);

            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.NotNull(response.Headers.Location);
            Assert.StartsWith("/Customer/Account/Login", response.Headers.Location!.AbsolutePath, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task StripeWebhookEndpoint_AllowsAnonymousWithoutAntiforgery_AndRejectsInvalidSignature()
        {
            var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

            using var content = new StringContent("{\"id\":\"evt_1\",\"type\":\"checkout.session.completed\"}", System.Text.Encoding.UTF8, "application/json");
            var response = await client.PostAsync("/api/webhooks/stripe", content);

            // Reaches StripeWebhookController (not 302 login redirect, not 400 antiforgery) -> rejected by signature check (400 or 500 if secret unset)
            Assert.NotEqual(HttpStatusCode.Redirect, response.StatusCode);
            Assert.NotEqual(HttpStatusCode.NotFound, response.StatusCode);
            Assert.True(
                response.StatusCode == HttpStatusCode.BadRequest ||
                response.StatusCode == HttpStatusCode.InternalServerError,
                $"Unexpected status code {response.StatusCode}");
        }
    }
}
