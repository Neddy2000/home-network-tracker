using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace HomeNetworkTracker.Processor.Services
{
    /// <summary>
    /// Background worker that periodically reads unique external destination IPs
    /// from the live connection metrics and resolves their geographic locations
    /// via the GeoIpService. Results are cached in Redis for the world map dashboard.
    /// </summary>
    public class GeoIpResolverWorker : BackgroundService
    {
        private readonly GeoIpService _geoIpService;
        private readonly IConnectionMultiplexer _redis;
        private readonly ILogger<GeoIpResolverWorker> _logger;

        public GeoIpResolverWorker(
            GeoIpService geoIpService,
            IConnectionMultiplexer redis,
            ILogger<GeoIpResolverWorker> logger)
        {
            _geoIpService = geoIpService;
            _redis = redis;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("GeoIP Resolver Worker started.");

            // Wait for the system to initialize
            await Task.Delay(5000, stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await ResolveActiveConnections(stoppingToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error in GeoIP resolver loop.");
                }

                // Run every 10 seconds to stay within ip-api.com's 45 req/min rate limit
                await Task.Delay(10_000, stoppingToken);
            }
        }

        private async Task ResolveActiveConnections(CancellationToken ct)
        {
            var redisDb = _redis.GetDatabase();
            var nowBucket = DateTime.UtcNow.ToString("yyyyMMddHHmm");

            // Read the top 40 active connections from the current bucket
            var connEntries = await redisDb.SortedSetRangeByScoreWithScoresAsync(
                $"metrics:connections:{nowBucket}",
                order: Order.Descending,
                take: 40);

            if (connEntries.Length == 0) return;

            // Extract unique destination IPs
            var destinationIps = connEntries
                .Select(e => e.Element.ToString().Split('>'))
                .Where(parts => parts.Length == 2)
                .Select(parts => parts[1])
                .Distinct()
                .ToList();

            int resolved = 0;

            foreach (var ip in destinationIps)
            {
                if (ct.IsCancellationRequested) break;

                var cacheKey = $"geo:ip:{ip}";
                var cached = await redisDb.HashGetAsync(cacheKey, new RedisValue[] { "city", "country" });
                if (cached.Length == 2 && cached[0].HasValue && cached[1].HasValue)
                {
                    var city = cached[0].ToString() ?? string.Empty;
                    var country = cached[1].ToString() ?? string.Empty;
                    if (!string.IsNullOrWhiteSpace(city)
                        && !string.IsNullOrWhiteSpace(country)
                        && !city.StartsWith("Region-", StringComparison.OrdinalIgnoreCase)
                        && !country.Equals("Simulated", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                }

                // Resolve (this will cache the result)
                var geo = await _geoIpService.ResolveAsync(ip);
                if (geo != null)
                {
                    resolved++;
                    // Rate limit: small delay between API calls
                    await Task.Delay(1500, ct);
                }

                // Don't resolve more than 5 per cycle to respect rate limits
                if (resolved >= 5) break;
            }

            if (resolved > 0)
            {
                _logger.LogInformation("GeoIP Resolver: resolved {Count} new IPs this cycle.", resolved);
            }
        }
    }
}
