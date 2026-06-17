using System;
using System.Threading.Tasks;
using HomeNetworkTracker.Shared;
using StackExchange.Redis;

namespace HomeNetworkTracker.Processor.Rules
{
    public class ConnectionRateRule : ITrafficRule
    {
        public string RuleId => "RULE_CONN_RATE";
        private const int ThresholdConnections = 150; // packets count in window
        private const int WindowSeconds = 5;

        public async Task<RuleResult?> EvaluateAsync(PacketMetadataEvent packet, IDatabase redisDb)
        {
            var key = $"connrate:{packet.SourceIp}";
            
            var currentCount = await redisDb.StringIncrementAsync(key);
            
            if (currentCount == 1)
            {
                await redisDb.KeyExpireAsync(key, TimeSpan.FromSeconds(WindowSeconds));
            }

            if (currentCount > ThresholdConnections)
            {
                var cooldownKey = $"cooldown:connrate:{packet.SourceIp}";
                if (await redisDb.KeyExistsAsync(cooldownKey))
                {
                    return null;
                }

                await redisDb.StringSetAsync(cooldownKey, "1", TimeSpan.FromSeconds(30));

                return new RuleResult
                {
                    AlertType = "High Connection Rate",
                    Severity = "Warning",
                    Details = $"Device {packet.SourceIp} initiated {currentCount} packets/connections in under {WindowSeconds} seconds. Possible port scan or DDoS behavior."
                };
            }

            return null;
        }
    }
}
