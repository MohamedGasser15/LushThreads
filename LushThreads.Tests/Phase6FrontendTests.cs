using System.Diagnostics;
using Xunit.Abstractions;

namespace LushThreads.Tests
{
    public class Phase6FrontendTests : IClassFixture<SecurityIntegrationTests.TestWebAppFactory>
    {
        private readonly SecurityIntegrationTests.TestWebAppFactory _factory;
        private readonly ITestOutputHelper _output;

        public Phase6FrontendTests(SecurityIntegrationTests.TestWebAppFactory factory, ITestOutputHelper output)
        {
            _factory = factory;
            _output = output;
        }

        [Fact]
        public async Task MeasureFrontendRoutes_AndVerifyCompiledAssetsAndAccessibility()
        {
            using var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false
            });

            var routes = new[]
            {
                "/",
                "/Customer/Home/Shop",
                "/Customer/Home/Search?searchTerm=Nike",
                "/Customer/Account/Login",
                "/Customer/Account/Register"
            };

            foreach (var route in routes)
            {
                // Cold + warm request timing
                var swCold = Stopwatch.StartNew();
                var response = await client.GetAsync(route);
                var html = await response.Content.ReadAsStringAsync();
                swCold.Stop();

                var swWarm = Stopwatch.StartNew();
                var warmResponse = await client.GetAsync(route);
                await warmResponse.Content.ReadAsStringAsync();
                swWarm.Stop();

                Assert.True(response.IsSuccessStatusCode, $"Route {route} returned {response.StatusCode}");
                Assert.DoesNotContain("cdn.tailwindcss.com", html, StringComparison.OrdinalIgnoreCase);
                Assert.Contains("tailwind.output.css", html, StringComparison.OrdinalIgnoreCase);

                if (route == "/" || route == "/Customer/Home/Shop")
                {
                    Assert.Contains("id=\"quickViewModal\"", html);
                    Assert.Contains("role=\"dialog\" aria-modal=\"true\"", html);
                    Assert.Contains("id=\"sizeModal\"", html);
                    Assert.Contains("storefront-modals.js", html);
                    Assert.Contains("flowbite@3.1.2", html);
                    Assert.Contains("integrity=\"sha384-", html);
                }

                _output.WriteLine($"ROUTE {route} | Status={(int)response.StatusCode} | HtmlBytes={html.Length} | ColdMs={swCold.ElapsedMilliseconds} | WarmMs={swWarm.ElapsedMilliseconds}");
            }

            var staticAssets = new[]
            {
                "/css/tailwind.output.css",
                "/css/home.css",
                "/css/shop.css",
                "/css/catalog-shared.css",
                "/css/profile-orders.css",
                "/css/cart-summary.css",
                "/js/shared/storefront-modals.js",
                "/js/customer/home.js",
                "/js/customer/shop.js",
                "/js/customer/catalog-actions.js",
                "/js/customer/profile-orders.js",
                "/js/customer/cart-summary.js",
                "/js/admin/order-details.js",
                "/js/admin/order-index.js",
                "/js/admin/category-index.js",
                "/js/admin/product-index.js",
                "/js/admin/user-index.js"
            };

            foreach (var asset in staticAssets)
            {
                var res = await client.GetAsync(asset);
                var bytes = await res.Content.ReadAsByteArrayAsync();
                Assert.True(res.IsSuccessStatusCode, $"Static asset {asset} returned {res.StatusCode}");
                Assert.True(bytes.Length > 0, $"Static asset {asset} was empty");
                _output.WriteLine($"ASSET {asset} | Bytes={bytes.Length}");
            }
        }

        [Fact]
        public async Task StorefrontModalsJs_NormalizesBackslashImagePaths_AndPlaceholderSvgExists()
        {
            var client = _factory.CreateClient();

            var jsResp = await client.GetAsync("/js/shared/storefront-modals.js");
            jsResp.EnsureSuccessStatusCode();
            var jsContent = await jsResp.Content.ReadAsStringAsync();

            Assert.Contains("replace(/\\\\/g, '/')", jsContent);
            Assert.Contains("startsWith('//')", jsContent);
            Assert.Contains("normalizeSafeImageUrl", jsContent);

            var svgResp = await client.GetAsync("/img/placeholder.svg");
            svgResp.EnsureSuccessStatusCode();
            var svgContent = await svgResp.Content.ReadAsStringAsync();
            Assert.Contains("<svg", svgContent);
        }
    }
}
