using System;
using System.ComponentModel.DataAnnotations;

namespace HomeNetworkTracker.Processor.Data
{
    public class SecurityAlert
    {
        public int Id { get; set; }
        
        [MaxLength(100)]
        public string AlertType { get; set; } = string.Empty; // VolumeFlood, ConnRateLimit, UnseenDestination, UnknownDevice
        
        [MaxLength(20)]
        public string Severity { get; set; } = "Warning"; // Info, Warning, Critical
        
        public DateTime Timestamp { get; set; }
        
        public string Details { get; set; } = string.Empty;
        
        [MaxLength(45)]
        public string SourceIp { get; set; } = string.Empty;
        
        [MaxLength(45)]
        public string DestinationIp { get; set; } = string.Empty;
        
        [MaxLength(20)]
        public string Status { get; set; } = "Open"; // Open, Acknowledged, Resolved
        
        public bool IsFalsePositive { get; set; } = false;
    }
}
