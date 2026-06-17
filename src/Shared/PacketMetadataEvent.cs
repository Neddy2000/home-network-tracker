using System;

namespace HomeNetworkTracker.Shared
{
    public class PacketMetadataEvent
    {
        public string SourceIp { get; set; } = string.Empty;
        public int SourcePort { get; set; }
        public string DestinationIp { get; set; } = string.Empty;
        public int DestinationPort { get; set; }
        public string Protocol { get; set; } = string.Empty;
        public int Length { get; set; }
        public DateTime Timestamp { get; set; }
        public string InterfaceName { get; set; } = string.Empty;

        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
    }
}
