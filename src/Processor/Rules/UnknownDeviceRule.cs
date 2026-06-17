using System;
using System.Net;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using HomeNetworkTracker.Shared;
using HomeNetworkTracker.Processor.Data;
using StackExchange.Redis;
using Microsoft.EntityFrameworkCore;

namespace HomeNetworkTracker.Processor.Rules
{
    public class UnknownDeviceRule : ITrafficRule
    {
        public string RuleId => "RULE_UNKNOWN_DEVICE";
        private readonly IServiceProvider _serviceProvider;

        public UnknownDeviceRule(IServiceProvider serviceProvider)
        {
            _serviceProvider = serviceProvider;
        }

        public async Task<RuleResult?> EvaluateAsync(PacketMetadataEvent packet, IDatabase redisDb)
        {
            // Only examine local IP sources (e.g., 192.168.x.x)
            if (!packet.SourceIp.StartsWith("192.168.") && !packet.SourceIp.StartsWith("10.") && !packet.SourceIp.StartsWith("172."))
            {
                return null;
            }

            var key = "known_devices";
            
            // Check Redis cache first
            var isKnown = await redisDb.SetContainsAsync(key, packet.SourceIp);
            if (isKnown)
            {
                return null;
            }

            // If not in cache, resolve DB and check
            using var scope = _serviceProvider.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<DefenderDbContext>();
            
            // Generate a virtual MAC for display purposes since we are tracking by IP here
            string fakeMac = GenerateFakeMac(packet.SourceIp);

            var device = await dbContext.NetworkDevices.FirstOrDefaultAsync(d => d.IpAddress == packet.SourceIp);
            if (device == null)
            {
                // Create a new network device entry
                device = new NetworkDevice
                {
                    MacAddress = fakeMac,
                    IpAddress = packet.SourceIp,
                    Hostname = $"Device-{packet.SourceIp.Replace(".", "-")}",
                    DeviceType = "Unknown",
                    FirstSeen = DateTime.UtcNow,
                    LastSeen = DateTime.UtcNow,
                    IsTrusted = false
                };

                dbContext.NetworkDevices.Add(device);
                await dbContext.SaveChangesAsync();

                // Add to Redis cache
                await redisDb.SetAddAsync(key, packet.SourceIp);

                return new RuleResult
                {
                    AlertType = "Unknown Device Detected",
                    Severity = "Warning",
                    Details = $"A new unregistered device has connected to the local network: {packet.SourceIp} (Assigned MAC: {fakeMac})"
                };
            }
            else
            {
                // Update last seen
                device.LastSeen = DateTime.UtcNow;
                await dbContext.SaveChangesAsync();

                // Add to Redis cache to prevent subsequent DB hits
                await redisDb.SetAddAsync(key, packet.SourceIp);
            }

            return null;
        }

        private static string GenerateFakeMac(string ip)
        {
            // Simple deterministic fake MAC generator based on IP
            var bytes = IPAddress.Parse(ip).GetAddressBytes();
            return $"02:11:22:{bytes[1]:X2}:{bytes[2]:X2}:{bytes[3]:X2}";
        }
    }
}
