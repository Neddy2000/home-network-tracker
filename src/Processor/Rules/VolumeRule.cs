using System;
using System.Threading.Tasks;
using HomeNetworkTracker.Shared;
using StackExchange.Redis;

namespace HomeNetworkTracker.Processor.Rules
{
    public class VolumeRule : ITrafficRule
    {
        public string RuleId => "RULE_VOLUME_FLOOD";
        private const long ThresholdBytes = 10 * 1024 * 1024; // 10 MB limit
        private const int WindowSeconds = 10;

        public async Task<RuleResult?> EvaluateAsync(PacketMetadataEvent packet, IDatabase redisDb)
        {
            // Only measure outbound or inbound volume per local IP
            var key = $"volume:{packet.SourceIp}";
            
            // Increment the byte count
            var currentVolume = await redisDb.StringIncrementAsync(key, packet.Length);
            
            if (currentVolume == packet.Length)
            {
                // First packet in window, set TTL
                await redisDb.KeyExpireAsync(key, TimeSpan.FromSeconds(WindowSeconds));
            }

            if (currentVolume > ThresholdBytes)
            {
                // Check if alert was recently triggered to avoid spamming alerts (using a lockout TTL in Redis)
                var cooldownKey = $"cooldown:volume:{packet.SourceIp}";
                if (await redisDb.KeyExistsAsync(cooldownKey))
                {
                    return null;
                }

                await redisDb.StringSetAsync(cooldownKey, "1", TimeSpan.FromSeconds(30));

                double mb = Math.Round((double)currentVolume / (1024 * 1024), 2);
                return new RuleResult
                {
                    AlertType = "Traffic Volume Flood",
                    Severity = "Critical",
                    Details = $"Device {packet.SourceIp} exceeded traffic volume threshold. Transferred {mb} MB in under {WindowSeconds} seconds."
                };
            }

            return null;
        }
    }
}
