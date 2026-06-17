using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MassTransit;
using SharpPcap;
using PacketDotNet;
using HomeNetworkTracker.Shared;

namespace HomeNetworkTracker.Sniffer
{
    public class CaptureWorker : BackgroundService
    {
        private readonly ILogger<CaptureWorker> _logger;
        private readonly IPublishEndpoint _publishEndpoint;
        private ILiveDevice? _device;
        private readonly bool _mockMode;
        private readonly string _interfaceName;

        public CaptureWorker(ILogger<CaptureWorker> logger, IPublishEndpoint publishEndpoint)
        {
            _logger = logger;
            _publishEndpoint = publishEndpoint;
            
            var mockEnv = Environment.GetEnvironmentVariable("MOCK_MODE");
            _mockMode = !string.IsNullOrEmpty(mockEnv) && mockEnv.Equals("true", StringComparison.OrdinalIgnoreCase);
            _interfaceName = Environment.GetEnvironmentVariable("INTERFACE_NAME") ?? "";
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (_mockMode)
            {
                _logger.LogWarning("Sniffer is running in MOCK MODE. Generating synthetic home network traffic.");
                await RunMockTrafficGeneratorAsync(stoppingToken);
                return;
            }

            try
            {
                _logger.LogInformation("Retrieving physical network device list...");
                var devices = CaptureDeviceList.Instance;
                if (devices.Count == 0)
                {
                    _logger.LogWarning("No network interfaces found. Falling back to MOCK MODE.");
                    await RunMockTrafficGeneratorAsync(stoppingToken);
                    return;
                }

                foreach (var dev in devices)
                {
                    _logger.LogInformation("Device: {Name} - {Description}", dev.Name, dev.Description);
                }

                _device = SelectDevice(devices);
                if (_device == null)
                {
                    _logger.LogWarning("Could not select an interface. Falling back to MOCK MODE.");
                    await RunMockTrafficGeneratorAsync(stoppingToken);
                    return;
                }

                _logger.LogInformation("Opening network interface: {Name}", _device.Name);
                
                // Open device in promiscuous mode (1000ms read timeout)
                _device.Open(DeviceModes.Promiscuous, 1000);
                
                // Set BPF filter (exclude loopback if needed, capture IPv4 / IPv6 traffic)
                _device.Filter = "ip or ip6";
                _device.OnPacketArrival += OnPacketArrival;
                
                _device.StartCapture();
                _logger.LogInformation("Packet sniffing started successfully on {Name}.", _device.Name);

                // Wait until cancellation is requested
                while (!stoppingToken.IsCancellationRequested)
                {
                    await Task.Delay(1000, stoppingToken);
                }

                _logger.LogInformation("Stopping packet sniffer...");
                _device.StopCapture();
                _device.Close();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to capture packets physically. Defaulting to MOCK MODE.");
                await RunMockTrafficGeneratorAsync(stoppingToken);
            }
        }

        private ILiveDevice? SelectDevice(CaptureDeviceList devices)
        {
            if (!string.IsNullOrEmpty(_interfaceName))
            {
                foreach (var dev in devices)
                {
                    var name = dev.Name ?? string.Empty;
                    var desc = dev.Description ?? string.Empty;

                    if (name.Contains(_interfaceName, StringComparison.OrdinalIgnoreCase) || 
                        desc.Contains(_interfaceName, StringComparison.OrdinalIgnoreCase))
                    {
                        _logger.LogInformation("Selected device by name match: {Name} - {Description}", name, desc);
                        return dev;
                    }
                }

                _logger.LogWarning("INTERFACE_NAME '{InterfaceName}' did not match any captured device.", _interfaceName);
            }

            // Fallback: search for active ethernet/wifi interfaces, ignore loopback
            foreach (var dev in devices)
            {
                var name = dev.Name ?? string.Empty;
                var desc = dev.Description ?? string.Empty;

                if (!name.Contains("loopback", StringComparison.OrdinalIgnoreCase) && 
                    !desc.Contains("loopback", StringComparison.OrdinalIgnoreCase))
                {
                    _logger.LogInformation("Selected device by fallback: {Name} - {Description}", name, desc);
                    return dev;
                }
            }

            _logger.LogWarning("No suitable physical interface found in device list.");
            return null;
        }

        private void OnPacketArrival(object sender, PacketCapture e)
        {
            try
            {
                var rawPacket = e.GetPacket();
                var packet = Packet.ParsePacket(rawPacket.LinkLayerType, rawPacket.Data);
                
                var ipPacket = packet.Extract<IPPacket>();
                if (ipPacket == null) return;

                var srcIp = ipPacket.SourceAddress.ToString();
                var dstIp = ipPacket.DestinationAddress.ToString();
                
                var protocol = ipPacket.Protocol.ToString();
                int srcPort = 0;
                int dstPort = 0;

                if (ipPacket.Protocol.ToString() == "TCP")
                {
                    var tcpPacket = packet.Extract<TcpPacket>();
                    if (tcpPacket != null)
                    {
                        srcPort = tcpPacket.SourcePort;
                        dstPort = tcpPacket.DestinationPort;
                    }
                }
                else if (ipPacket.Protocol.ToString() == "UDP")
                {
                    var udpPacket = packet.Extract<UdpPacket>();
                    if (udpPacket != null)
                    {
                        srcPort = udpPacket.SourcePort;
                        dstPort = udpPacket.DestinationPort;
                    }
                }

                var evt = new PacketMetadataEvent
                {
                    SourceIp = srcIp,
                    SourcePort = srcPort,
                    DestinationIp = dstIp,
                    DestinationPort = dstPort,
                    Protocol = protocol,
                    Length = rawPacket.Data.Length,
                    Timestamp = DateTime.UtcNow,
                    InterfaceName = _device?.Name ?? "unknown"
                };

                // Non-blocking publish
                _publishEndpoint.Publish(evt);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Error decoding packet");
            }
        }

        private async Task RunMockTrafficGeneratorAsync(CancellationToken stoppingToken)
        {
            var random = new Random();
            
            // Mock home network IP pools
            string[] localIps = { "192.168.1.50", "192.168.1.100", "192.168.1.101", "192.168.1.152" };
            string[] externalIps = { "8.8.8.8", "1.1.1.1", "142.250.190.46", "23.221.22.10" };
            string[] protocols = { "TCP", "UDP", "TCP", "TCP", "UDP" };

            _logger.LogInformation("Mock Traffic Generator is running.");

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    // Generate random packet metadata
                    var isOutbound = random.Next(100) < 70; // 70% outbound
                    var srcIp = isOutbound ? localIps[random.Next(localIps.Length)] : externalIps[random.Next(externalIps.Length)];
                    var dstIp = isOutbound ? externalIps[random.Next(externalIps.Length)] : localIps[random.Next(localIps.Length)];
                    
                    var protocol = protocols[random.Next(protocols.Length)];
                    var srcPort = random.Next(1024, 65535);
                    var dstPort = protocol == "TCP" ? (random.Next(10) > 7 ? 443 : 80) : 53;

                    // Random size (normally Web traffic is larger, DNS UDP is smaller)
                    var length = protocol == "TCP" ? random.Next(100, 1500) : random.Next(40, 500);

                    // Periodically generate a simulated traffic anomaly (e.g. huge volume flood or unseen IP)
                    if (random.Next(100) < 5)
                    {
                        _logger.LogInformation("Injecting a simulated network anomaly packet flood...");
                        // Flood packets from a specific local IP to external
                        for (int i = 0; i < 50; i++)
                        {
                            await _publishEndpoint.Publish(new PacketMetadataEvent
                            {
                                SourceIp = "192.168.1.200", // A specific "IoT" device IP
                                SourcePort = random.Next(4000, 5000),
                                DestinationIp = "198.51.100.4", // Suspicious external destination
                                DestinationPort = 8080,
                                Protocol = "TCP",
                                Length = 1500, // Max packet size
                                Timestamp = DateTime.UtcNow,
                                InterfaceName = "mock0"
                            }, stoppingToken);
                        }
                    }

                    // Standard packet
                    var evt = new PacketMetadataEvent
                    {
                        SourceIp = srcIp,
                        SourcePort = srcPort,
                        DestinationIp = dstIp,
                        DestinationPort = dstPort,
                        Protocol = protocol,
                        Length = length,
                        Timestamp = DateTime.UtcNow,
                        InterfaceName = "mock0"
                    };

                    await _publishEndpoint.Publish(evt, stoppingToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error in mock traffic loop.");
                }

                // Wait between 100ms and 500ms for next packet
                await Task.Delay(random.Next(100, 500), stoppingToken);
            }
        }
    }
}
