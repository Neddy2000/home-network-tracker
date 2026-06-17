using System;
using System.ComponentModel.DataAnnotations;

namespace HomeNetworkTracker.Processor.Data
{
    public class NetworkDevice
    {
        [Key]
        [MaxLength(17)]
        public string MacAddress { get; set; } = string.Empty; // Format: AA:BB:CC:DD:EE:FF
        
        [MaxLength(45)]
        public string IpAddress { get; set; } = string.Empty;
        
        [MaxLength(100)]
        public string Hostname { get; set; } = "Unknown Device";
        
        [MaxLength(50)]
        public string DeviceType { get; set; } = "Unknown"; // e.g., IoT, Mobile, Workstation, Server
        
        public DateTime FirstSeen { get; set; }
        
        public DateTime LastSeen { get; set; }
        
        public bool IsTrusted { get; set; } = false;
    }
}
