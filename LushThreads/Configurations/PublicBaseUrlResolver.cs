using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using System;

namespace LushThreads.Web.Configurations
{
    /// <summary>
    /// Resolves and validates the application's trusted public base URL for external links
    /// (Stripe checkout callbacks, password reset links, 2FA verification links, and order emails).
    /// </summary>
    public interface IPublicBaseUrlResolver
    {
        /// <summary>
        /// Returns the validated public base URL (without trailing slash).
        /// Falls back to the incoming request host only in Development or Testing environments.
        /// </summary>
        string GetBaseUrl(HttpRequest? request);

        /// <summary>
        /// Combines the trusted public base URL with a relative application path.
        /// </summary>
        string BuildAbsoluteUrl(HttpRequest? request, string? relativePath);
    }

    /// <summary>
    /// Default implementation of <see cref="IPublicBaseUrlResolver"/> backed by <c>App:PublicBaseUrl</c>.
    /// </summary>
    public sealed class PublicBaseUrlResolver : IPublicBaseUrlResolver
    {
        private readonly IConfiguration _configuration;
        private readonly IHostEnvironment _environment;

        public PublicBaseUrlResolver(IConfiguration configuration, IHostEnvironment environment)
        {
            _configuration = configuration;
            _environment = environment;
        }

        /// <summary>
        /// Validates <c>App:PublicBaseUrl</c> at startup or resolution time.
        /// Fails fast outside Development/Testing if missing or malformed.
        /// </summary>
        public static string? ValidateConfiguration(IConfiguration configuration, IHostEnvironment environment)
        {
            var raw = configuration["App:PublicBaseUrl"];
            var isDevOrTest = environment.IsDevelopment() || environment.IsEnvironment("Testing");

            if (string.IsNullOrWhiteSpace(raw))
            {
                if (isDevOrTest)
                    return null;

                throw new InvalidOperationException(
                    "App:PublicBaseUrl must be configured to a valid absolute HTTP or HTTPS URL outside Development/Testing environments.");
            }

            if (!Uri.TryCreate(raw.Trim(), UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
                string.IsNullOrWhiteSpace(uri.Host) ||
                !string.IsNullOrEmpty(uri.Query) ||
                !string.IsNullOrEmpty(uri.Fragment))
            {
                throw new InvalidOperationException(
                    $"App:PublicBaseUrl '{raw}' is invalid. It must be an absolute HTTP or HTTPS URL without query string or fragment.");
            }

            if (!isDevOrTest && uri.Scheme != Uri.UriSchemeHttps)
            {
                throw new InvalidOperationException(
                    $"App:PublicBaseUrl '{raw}' must use HTTPS outside Development/Testing environments.");
            }

            var authority = uri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
            var basePath = uri.AbsolutePath.TrimEnd('/');
            return authority + basePath;
        }

        /// <inheritdoc />
        public string GetBaseUrl(HttpRequest? request)
        {
            var configured = ValidateConfiguration(_configuration, _environment);
            if (!string.IsNullOrEmpty(configured))
                return configured;

            var scheme = string.IsNullOrWhiteSpace(request?.Scheme) ? "https" : request.Scheme;
            var host = request?.Host.HasValue == true ? request.Host.Value : "localhost";
            return $"{scheme}://{host}";
        }

        /// <inheritdoc />
        public string BuildAbsoluteUrl(HttpRequest? request, string? relativePath)
        {
            var baseUrl = GetBaseUrl(request).TrimEnd('/');
            if (string.IsNullOrWhiteSpace(relativePath))
                return baseUrl;

            var normalizedPath = relativePath.StartsWith('/') ? relativePath : "/" + relativePath;
            return baseUrl + normalizedPath;
        }
    }
}
