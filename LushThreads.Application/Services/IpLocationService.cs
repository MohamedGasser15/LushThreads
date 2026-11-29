using LushThreads.Application.ServiceInterfaces;
using Microsoft.Extensions.Caching.Memory;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace LushThreads.Application.Services
{
    /// <summary>
    /// Implementation of IIpLocationService using ip-api.com with private-IP short-circuiting and short-TTL caching.
    /// </summary>
    public class IpLocationService : IIpLocationService
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IMemoryCache? _cache;

        public IpLocationService(IHttpClientFactory httpClientFactory, IMemoryCache? cache = null)
        {
            _httpClientFactory = httpClientFactory;
            _cache = cache;
        }

        public async Task<string> GetLocationFromIpAsync(string ipAddress)
        {
            if (string.IsNullOrWhiteSpace(ipAddress) ||
                ipAddress == "::1" ||
                ipAddress == "127.0.0.1" ||
                ipAddress == "Unknown" ||
                IsPrivateOrLoopbackIp(ipAddress))
            {
                return "Local Development";
            }

            var cacheKey = $"ip-loc:{ipAddress}";
            if (_cache != null && _cache.TryGetValue(cacheKey, out string? cachedLocation) && cachedLocation != null)
            {
                return cachedLocation;
            }

            try
            {
                var client = _httpClientFactory.CreateClient();
                client.Timeout = TimeSpan.FromSeconds(2);
                var response = await client.GetFromJsonAsync<IpApiResponse>($"https://ipapi.co/{Uri.EscapeDataString(ipAddress)}/json/");

                var country = !string.IsNullOrWhiteSpace(response?.CountryName) ? response.CountryName : response?.Country;
                var location = !string.IsNullOrWhiteSpace(response?.City) && !string.IsNullOrWhiteSpace(country)
                    ? $"{response.City}, {country}"
                    : "Unknown Location";
                _cache?.Set(cacheKey, location, TimeSpan.FromMinutes(30));
                return location;
            }
            catch
            {
                return "Location Unavailable";
            }
        }

        private static bool IsPrivateOrLoopbackIp(string ipAddress)
        {
            if (!IPAddress.TryParse(ipAddress, out var ip))
                return false;

            if (IPAddress.IsLoopback(ip))
                return true;

            var bytes = ip.GetAddressBytes();
            if (bytes.Length != 4)
                return false;

            return bytes[0] == 10 ||
                   (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) ||
                   (bytes[0] == 192 && bytes[1] == 168) ||
                   (bytes[0] == 169 && bytes[1] == 254);
        }

        private record IpApiResponse(
            [property: JsonPropertyName("country_name")] string? CountryName,
            [property: JsonPropertyName("country")] string? Country,
            [property: JsonPropertyName("city")] string? City);
    }
}
