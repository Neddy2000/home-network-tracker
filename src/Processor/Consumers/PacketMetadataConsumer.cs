using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MassTransit;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using HomeNetworkTracker.Shared;
using HomeNetworkTracker.Processor.Data;
using HomeNetworkTracker.Processor.Hubs;
using HomeNetworkTracker.Processor.Rules;
using HomeNetworkTracker.Processor.Services;
using StackExchange.Redis;

namespace HomeNetworkTracker.Processor.Consumers
{
    public class PacketMetadataConsumer : IConsumer<PacketMetadataEvent>
    {
        private readonly ILogger<PacketMetadataConsumer> _logger;
        private readonly IEnumerable<ITrafficRule> _rules;
        private readonly IConnectionMultiplexer _redis;
        private readonly IHubContext<AlertHub> _hubContext;
        private readonly IServiceProvider _serviceProvider;
        private readonly GeoIpService _geoIpService;

        public PacketMetadataConsumer(
            ILogger<PacketMetadataConsumer> logger,
            IEnumerable<ITrafficRule> rules,
            IConnectionMultiplexer redis,
            IHubContext<AlertHub> hubContext,
            IServiceProvider serviceProvider,
            GeoIpService geoIpService)
        {
            _logger = logger;
            _rules = rules;
            _redis = redis;
            _hubContext = hubContext;
            _serviceProvider = serviceProvider;
            _geoIpService = geoIpService;
        }

        public async Task Consume(ConsumeContext<PacketMetadataEvent> context)
        {
            var packet = context.Message;
            var redisDb = _redis.GetDatabase();

            // 1. Update live bandwidth metrics in Redis for real-time dashboard chart
            var nowBucket = DateTime.UtcNow.ToString("yyyyMMddHHmm"); // 1-minute bucket
            await redisDb.HashIncrementAsync($"metrics:bandwidth:{nowBucket}", "bytes", packet.Length);
            await redisDb.HashIncrementAsync($"metrics:bandwidth:{nowBucket}", "packets", 1);
            await redisDb.KeyExpireAsync($"metrics:bandwidth:{nowBucket}", TimeSpan.FromHours(1)); // Expire after 1 hr

            // 2. Track top protocols
            await redisDb.SortedSetIncrementAsync($"metrics:top_protos:{nowBucket}", packet.Protocol, 1);
            await redisDb.KeyExpireAsync($"metrics:top_protos:{nowBucket}", TimeSpan.FromHours(1));

            // 3. Track top applications by destination port
            var appName = ResolveApplication(packet.DestinationPort, packet.Protocol);
            await redisDb.SortedSetIncrementAsync($"metrics:top_apps:{nowBucket}", appName, 1);
            await redisDb.KeyExpireAsync($"metrics:top_apps:{nowBucket}", TimeSpan.FromHours(1));

            // 4. Track per-device traffic (bytes sent)
            await redisDb.SortedSetIncrementAsync($"metrics:device_traffic:{nowBucket}", packet.SourceIp, packet.Length);
            await redisDb.KeyExpireAsync($"metrics:device_traffic:{nowBucket}", TimeSpan.FromHours(1));

            // 5. Track connection pairs for network map
            var connPair = $"{packet.SourceIp}>{packet.DestinationIp}";
            await redisDb.SortedSetIncrementAsync($"metrics:connections:{nowBucket}", connPair, 1);
            await redisDb.KeyExpireAsync($"metrics:connections:{nowBucket}", TimeSpan.FromHours(1));

            // 6. Increment aggregation keys for PostgreSQL flusher
            // Key format: aggregate:{srcIp}:{dstIp}:{protocol}:{yyyyMMddHHmm}
            var aggKey = $"aggregate:{packet.SourceIp}:{packet.DestinationIp}:{packet.Protocol}:{nowBucket}";
            await redisDb.HashIncrementAsync(aggKey, "bytes", packet.Length);
            await redisDb.HashIncrementAsync(aggKey, "packets", 1);
            await redisDb.KeyExpireAsync(aggKey, TimeSpan.FromMinutes(10)); // Keep alive long enough for flusher (e.g. 10m)
            await redisDb.SetAddAsync("pending_aggregates", aggKey);

            // 7. Geo-locate external destination IPs for the heatmap
            try
            {
                if (!IsPrivateIp(packet.DestinationIp))
                {
                    var geo = await _geoIpService.ResolveAsync(packet.DestinationIp);
                    if (geo != null)
                    {
                        packet.Latitude = geo.Lat;
                        packet.Longitude = geo.Lon;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to resolve geolocation for {IP}", packet.DestinationIp);
            }

            // Broadcast packet event to live dashboard
            await _hubContext.Clients.Group("DashboardGroup").SendAsync("ReceivePacket", packet);

            // 8. Evaluate pluggable intrusion detection rules
            foreach (var rule in _rules)
            {
                try
                {
                    var result = await rule.EvaluateAsync(packet, redisDb);
                    if (result != null)
                    {
                        _logger.LogWarning("ALERT [{Type}] Severity: {Severity} - {Details}", result.AlertType, result.Severity, result.Details);

                        // Save Alert to database
                        using var scope = _serviceProvider.CreateScope();
                        var dbContext = scope.ServiceProvider.GetRequiredService<DefenderDbContext>();

                        var alert = new SecurityAlert
                        {
                            AlertType = result.AlertType,
                            Severity = result.Severity,
                            Timestamp = DateTime.UtcNow,
                            Details = result.Details,
                            SourceIp = packet.SourceIp,
                            DestinationIp = packet.DestinationIp,
                            Status = "Open"
                        };

                        dbContext.SecurityAlerts.Add(alert);
                        await dbContext.SaveChangesAsync();

                        // Broadcast Alert via SignalR
                        await _hubContext.Clients.Group("DashboardGroup").SendAsync("ReceiveAlert", alert);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error executing rule {RuleId}", rule.RuleId);
                }
            }
        }

        private bool IsPrivateIp(string ip)
        {
            if (string.IsNullOrEmpty(ip)) return true;
            if (ip == "127.0.0.1" || ip == "::1") return true;

            // Standard private ranges
            if (ip.StartsWith("192.168.") || ip.StartsWith("10.")) return true;

            // More accurate check for 172.16.0.0 - 172.31.255.255
            if (ip.StartsWith("172."))
            {
                var parts = ip.Split('.');
                if (parts.Length >= 2 && int.TryParse(parts[1], out int secondOctet))
                {
                    return secondOctet >= 16 && secondOctet <= 31;
                }
            }

            return false;
        }

        private static string ResolveApplication(int destinationPort, string protocol)
        {
            return destinationPort switch
            {
                80 => "HTTP",
                443 => "HTTPS",
                53 => "DNS",
                22 => "SSH",
                21 => "FTP",
                25 or 587 or 465 => "SMTP",
                110 or 995 => "POP3",
                143 or 993 => "IMAP",
                3306 => "MySQL",
                5432 => "PostgreSQL",
                6379 => "Redis",
                5672 or 15672 => "RabbitMQ",
                8080 or 8443 => "HTTP-Alt",
                3389 => "RDP",
                1883 or 8883 => "MQTT",
                123 => "NTP",
                67 or 68 => "DHCP",
                161 or 162 => "SNMP",
                _ => $"Port-{destinationPort}"
            };
        }
    }
}
