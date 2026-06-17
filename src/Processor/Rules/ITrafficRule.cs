using System.Threading.Tasks;
using HomeNetworkTracker.Shared;
using StackExchange.Redis;

namespace HomeNetworkTracker.Processor.Rules
{
    public interface ITrafficRule
    {
        string RuleId { get; }
        Task<RuleResult?> EvaluateAsync(PacketMetadataEvent packet, IDatabase redisDb);
    }

    public class RuleResult
    {
        public string AlertType { get; set; } = string.Empty;
        public string Severity { get; set; } = "Warning"; // Info, Warning, Critical
        public string Details { get; set; } = string.Empty;
    }
}
