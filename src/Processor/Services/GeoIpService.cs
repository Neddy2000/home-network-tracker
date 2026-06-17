using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace HomeNetworkTracker.Processor.Services
{
    public class GeoLocation
    {
        public string Ip { get; set; } = "";
        public double Lat { get; set; }
        public double Lon { get; set; }
        public string Country { get; set; } = "";
        public string City { get; set; } = "";
        public string Isp { get; set; } = "";
    }

    public class GeoIpService
    {
        private readonly HttpClient _httpClient;
        private readonly IConnectionMultiplexer _redis;
        private readonly ILogger<GeoIpService> _logger;

        public GeoIpService(HttpClient httpClient, IConnectionMultiplexer redis, ILogger<GeoIpService> logger)
        {
            _httpClient = httpClient;
            _redis = redis;
            _logger = logger;
        }

        /// <summary>
        /// Resolve an IP address to geographic coordinates.
        /// Uses Redis cache first, falls back to ip-api.com (free, no API key, 45 req/min).
        /// </summary>
        public async Task<GeoLocation?> ResolveAsync(string ip)
        {
            if (IsPrivateIp(ip)) return null;

            var redisDb = _redis.GetDatabase();
            var cacheKey = $"geo:ip:{ip}";

            // Check cache first
            var cached = await redisDb.HashGetAllAsync(cacheKey);
            if (cached.Length > 0)
            {
                var latString = cached.FirstOrDefault(h => h.Name == "lat").Value.ToString() ?? string.Empty;
                var lonString = cached.FirstOrDefault(h => h.Name == "lon").Value.ToString() ?? string.Empty;
                var city = cached.FirstOrDefault(h => h.Name == "city").Value.ToString() ?? string.Empty;
                var country = cached.FirstOrDefault(h => h.Name == "country").Value.ToString() ?? string.Empty;
                var isp = cached.FirstOrDefault(h => h.Name == "isp").Value.ToString() ?? string.Empty;

                if (double.TryParse(latString, out var lat) && double.TryParse(lonString, out var lon))
                {
                    var hasRealLocation = !string.IsNullOrWhiteSpace(city)
                        && !string.IsNullOrWhiteSpace(country)
                        && !city.StartsWith("Region-", StringComparison.OrdinalIgnoreCase)
                        && !country.Equals("Simulated", StringComparison.OrdinalIgnoreCase);

                    if (hasRealLocation)
                    {
                        return new GeoLocation
                        {
                            Ip = ip,
                            Lat = lat,
                            Lon = lon,
                            Country = country,
                            City = city,
                            Isp = isp
                        };
                    }

                    // Placeholder entry exists, but we need to refresh it from the API below.
                }
            }

            // Call ip-api.com (free tier, no API key needed)
            try
            {
                var response = await _httpClient.GetAsync($"http://ip-api.com/json/{ip}?fields=status,country,city,lat,lon,isp");
                if (!response.IsSuccessStatusCode) return null;

                var json = await response.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                if (root.GetProperty("status").GetString() != "success") return null;

                var geo = new GeoLocation
                {
                    Ip = ip,
                    Lat = root.GetProperty("lat").GetDouble(),
                    Lon = root.GetProperty("lon").GetDouble(),
                    Country = root.GetProperty("country").GetString() ?? "",
                    City = root.GetProperty("city").GetString() ?? "",
                    Isp = root.GetProperty("isp").GetString() ?? ""
                };

                // Cache in Redis for 7 days
                await redisDb.HashSetAsync(cacheKey, new HashEntry[]
                {
                    new("lat", geo.Lat.ToString()),
                    new("lon", geo.Lon.ToString()),
                    new("country", geo.Country),
                    new("city", geo.City),
                    new("isp", geo.Isp)
                });
                await redisDb.KeyExpireAsync(cacheKey, TimeSpan.FromDays(7));

                _logger.LogInformation("GeoIP resolved {Ip} → {City}, {Country} ({Lat}, {Lon})", ip, geo.City, geo.Country, geo.Lat, geo.Lon);
                return geo;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Failed to resolve GeoIP for {Ip}", ip);
                return null;
            }
        }

        private static bool IsPrivateIp(string ip)
        {
            return ip.StartsWith("192.168.") || ip.StartsWith("10.") || ip.StartsWith("172.16.") ||
                   ip.StartsWith("172.17.") || ip.StartsWith("172.18.") || ip.StartsWith("172.19.") ||
                   ip.StartsWith("172.2") || ip.StartsWith("172.3") || ip == "127.0.0.1" || ip == "0.0.0.0";
        }
    }
}
