using System;
using System.ComponentModel.DataAnnotations;

namespace HomeNetworkTracker.Processor.Data
{
    public class TrafficLog
    {
        public int Id { get; set; }
        
        [MaxLength(45)]
        public string SourceIp { get; set; } = string.Empty;
        
        [MaxLength(45)]
        public string DestinationIp { get; set; } = string.Empty;
        
        [MaxLength(10)]
        public string Protocol { get; set; } = string.Empty;
        
        public long BytesTransferred { get; set; }
        
        public int PacketsCount { get; set; }
        
        public DateTime TimestampBucket { get; set; } // Truncated to the minute/hour
    }
}
