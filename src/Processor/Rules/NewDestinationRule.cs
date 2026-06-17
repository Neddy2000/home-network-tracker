using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using HomeNetworkTracker.Shared;
using StackExchange.Redis;

namespace HomeNetworkTracker.Processor.Rules
{
    public class NewDestinationRule : ITrafficRule
    {
        public string RuleId => "RULE_NEW_DESTINATION";

        private static readonly HashSet<string> WhitelistedIps = new()
        {
            "8.8.8.8", "8.8.4.4", "1.1.1.1", "1.0.0.1", "9.9.9.9", "127.0.0.1"
        };

        public async Task<RuleResult?> EvaluateAsync(PacketMetadataEvent packet, IDatabase redisDb)
        {
            // Only alert on outbound traffic to external IPs (skip local network communication)
            if (packet.DestinationIp.StartsWith("192.168.") || 
                packet.DestinationIp.StartsWith("10.") || 
                packet.DestinationIp.StartsWith("172.") ||
                packet.SourceIp.StartsWith("8.8.") ||
                packet.SourceIp.StartsWith("1.1.") ||
                WhitelistedIps.Contains(packet.DestinationIp))
            {
                return null;
            }

            var key = $"seen_dests:{packet.SourceIp}";
            
            // Check if this destination IP is already seen
            var isNew = await redisDb.SetAddAsync(key, packet.DestinationIp);
            
            if (isNew)
            {
                // Set TTL of 1 day for the destination set memory
                await redisDb.KeyExpireAsync(key, TimeSpan.FromDays(1));

                return new RuleResult
                {
                    AlertType = "Unusual Destination",
                    Severity = "Info",
                    Details = $"Device {packet.SourceIp} contacted a new external destination: {packet.DestinationIp} ({packet.Protocol} port {packet.DestinationPort})."
                };
            }

            return null;
        }
    }
}
