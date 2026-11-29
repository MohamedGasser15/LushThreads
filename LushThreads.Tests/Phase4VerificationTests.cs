using LushThreads.Application.ServiceInterfaces;
using LushThreads.Domain.Entites;
using LushThreads.Infrastructure.Services;
using LushThreads.Web.Configurations;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace LushThreads.Tests
{
    public class Phase4VerificationTests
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
        public void PublicBaseUrlResolver_RequiresValidUrlInProduction()
        {
            var prodEnv = new FakeHostEnvironment { EnvironmentName = Environments.Production };

            var missingConfig = new ConfigurationBuilder().Build();
            Assert.Throws<InvalidOperationException>(() =>
                PublicBaseUrlResolver.ValidateConfiguration(missingConfig, prodEnv));

            var invalidConfig = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["App:PublicBaseUrl"] = "ftp://invalid.example.com"
                })
                .Build();
            Assert.Throws<InvalidOperationException>(() =>
                PublicBaseUrlResolver.ValidateConfiguration(invalidConfig, prodEnv));

            var queryConfig = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["App:PublicBaseUrl"] = "https://lushthreads.example.com?foo=bar"
                })
                .Build();
            Assert.Throws<InvalidOperationException>(() =>
                PublicBaseUrlResolver.ValidateConfiguration(queryConfig, prodEnv));
        }

        [Fact]
        public void PublicBaseUrlResolver_IgnoresMaliciousHostHeader_WhenConfigured()
        {
            var prodEnv = new FakeHostEnvironment { EnvironmentName = Environments.Production };
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["App:PublicBaseUrl"] = "https://shop.lushthreads.com/"
                })
                .Build();

            var resolver = new PublicBaseUrlResolver(config, prodEnv);
            var httpContext = new DefaultHttpContext();
            httpContext.Request.Scheme = "http";
            httpContext.Request.Host = new HostString("evil-attacker.com");

            var url = resolver.BuildAbsoluteUrl(httpContext.Request, "/Customer/Account/VerifyResetCode?email=a%40b.com");

            Assert.Equal("https://shop.lushthreads.com/Customer/Account/VerifyResetCode?email=a%40b.com", url);
            Assert.DoesNotContain("evil-attacker.com", url);
        }

        [Fact]
        public void PublicBaseUrlResolver_AllowsFallbackOnlyInDevelopmentOrTesting()
        {
            var devEnv = new FakeHostEnvironment { EnvironmentName = Environments.Development };
            var emptyConfig = new ConfigurationBuilder().Build();

            var resolver = new PublicBaseUrlResolver(emptyConfig, devEnv);
            var httpContext = new DefaultHttpContext();
            httpContext.Request.Scheme = "https";
            httpContext.Request.Host = new HostString("localhost:5001");

            Assert.Equal("https://localhost:5001", resolver.GetBaseUrl(httpContext.Request));
        }

        [Fact]
        public async Task LocalProductImageStorage_RejectsInvalidBytes_AndSafelyHandlesPathTraversalDelete()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), "LushThreadsStorageTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
            try
            {
                var env = new FakeHostEnvironment { WebRootPath = tempRoot };
                var storage = new LocalProductImageStorage(env, NullLogger<LocalProductImageStorage>.Instance);

                using var ms = new MemoryStream(new byte[] { 1, 2, 3, 4, 5 });
                var invalidInput = new ImageUploadInput(ms, "fake.png", ms.Length);
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    storage.SaveProductImageAsync(invalidInput, null));

                // Path traversal deletion should safely no-op without throwing or deleting outside webroot
                storage.TryDeleteProductImage("../../windows/system32/drivers/etc/hosts");
                storage.TryDeleteProductImage(null);
            }
            finally
            {
                if (Directory.Exists(tempRoot))
                    Directory.Delete(tempRoot, true);
            }
        }
    }
}
