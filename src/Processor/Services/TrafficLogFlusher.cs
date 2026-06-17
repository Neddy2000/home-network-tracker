using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using HomeNetworkTracker.Processor.Data;
using StackExchange.Redis;

namespace HomeNetworkTracker.Processor.Services
{
    public class TrafficLogFlusher : BackgroundService
    {
        private readonly ILogger<TrafficLogFlusher> _logger;
        private readonly IConnectionMultiplexer _redis;
        private readonly IServiceProvider _serviceProvider;

        public TrafficLogFlusher(
            ILogger<TrafficLogFlusher> logger,
            IConnectionMultiplexer redis,
            IServiceProvider serviceProvider)
        {
            _logger = logger;
            _redis = redis;
            _serviceProvider = serviceProvider;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("Traffic Log Flusher background service started.");

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    // Run every 30 seconds
                    await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
                    
                    await FlushLogsAsync();
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error occurred while flushing traffic logs to PostgreSQL.");
                }
            }
        }

        private async Task FlushLogsAsync()
        {
            var db = _redis.GetDatabase();
            
            // Get all pending aggregate keys
            var pendingKeys = await db.SetMembersAsync("pending_aggregates");
            if (pendingKeys.Length == 0) return;

            _logger.LogInformation("Flushing {Count} traffic log aggregates from Redis to PostgreSQL...", pendingKeys.Length);

            using var scope = _serviceProvider.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<DefenderDbContext>();

            var keysToRemove = new List<RedisValue>();

            foreach (var redisKey in pendingKeys)
            {
                var keyStr = redisKey.ToString();
                // Format: aggregate:{srcIp}:{dstIp}:{protocol}:{yyyyMMddHHmm}
                var parts = keyStr.Split(':');
                if (parts.Length < 5) continue;

                var srcIp = parts[1];
                var dstIp = parts[2];
                var protocol = parts[3];
                var timeStr = parts[4];

                if (!DateTime.TryParseExact(timeStr, "yyyyMMddHHmm", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var timestamp))
                {
                    timestamp = DateTime.UtcNow;
                }

                // Get hash values
                var bytesVal = await db.HashGetAsync(keyStr, "bytes");
                var packetsVal = await db.HashGetAsync(keyStr, "packets");

                if (bytesVal.HasValue && packetsVal.HasValue)
                {
                    long bytes = (long)bytesVal;
                    int packets = (int)packetsVal;

                    // Log aggregate to EF Core
                    dbContext.TrafficLogs.Add(new TrafficLog
                    {
                        SourceIp = srcIp,
                        DestinationIp = dstIp,
                        Protocol = protocol,
                        BytesTransferred = bytes,
                        PacketsCount = packets,
                        TimestampBucket = timestamp
                    });

                    keysToRemove.Add(redisKey);
                    
                    // Delete the hash key itself
                    await db.KeyDeleteAsync(keyStr);
                }
            }

            if (keysToRemove.Count > 0)
            {
                // Commit to PG database
                await dbContext.SaveChangesAsync();

                // Remove processed keys from the set
                await db.SetRemoveAsync("pending_aggregates", keysToRemove.ToArray());
                _logger.LogInformation("Successfully persisted {Count} aggregates to PostgreSQL.", keysToRemove.Count);
            }
        }
    }
}
