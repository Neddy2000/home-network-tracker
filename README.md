# Home Network Tracker

Real-time network intrusion monitoring and analytics dashboard for your home network. Captures live Wi-Fi traffic, detects anomalies, and visualizes outbound connections on an interactive world map.

## Features

- **Live Packet Capture**: Real-time network packet sniffing via macOS Wi-Fi interface (`en1`)
- **Geolocation Intelligence**: Resolve destination IPs to geographic coordinates and cities
- **Interactive Dark-Mode Map**: High-contrast world map with "Cyberpunk" intensity heatmaps
- **Security Alerts**: Rule-based intrusion detection (volume anomalies, new destinations, connection rates, unknown devices)
- **Live Dashboard**: Real-time metrics, protocols, applications, and device inventory
- **Persistent Storage**: PostgreSQL for alerts and device history
- **Message Queue**: RabbitMQ for async packet processing
- **Cache Layer**: Redis for metrics and geolocation data

## Architecture

### Services

| Service | Purpose | Technology |
|---------|---------|------------|
| **Sniffer** | Captures live Wi-Fi packets | SharpPcap, .NET 10 |
| **Processor** | Enriches packets, applies rules, serves dashboard | ASP.NET Core Blazor Server, .NET 10 |
| **Database** | Persistent alert and device storage | PostgreSQL 15 |
| **Cache** | Real-time metrics and geolocation cache | Redis 7 |
| **Message Broker** | Async packet event distribution | RabbitMQ 3 |

### Data Flow

```
Sniffer (en1 Wi-Fi capture)
  ↓
RabbitMQ (PacketMetadataEvent)
  ↓
Processor (PacketMetadataConsumer)
  ├─ Update Redis metrics (bandwidth, protocols, apps, connections)
  ├─ Resolve destination IP geolocation
  ├─ Evaluate security rules
  └─ Broadcast to Blazor dashboard via SignalR
  ↓
PostgreSQL (SecurityAlerts, NetworkDevices)
↓
Dashboard (http://localhost:8080)
```

## System Requirements

- **macOS 10.15+** (for Wi-Fi packet capture)
- **.NET 10 SDK**
- **Docker Desktop** (for containerized services)
- **Sudo access** (for packet capture via libpcap)

## Installation

### 1. Prerequisites

Install .NET 10:

```bash
# Using Homebrew on macOS
brew install dotnet@10

# Or download from https://dotnet.microsoft.com/download/dotnet/10.0
```

Install Docker Desktop for macOS:

```bash
# Via Homebrew
brew install --cask docker

# Or download from https://www.docker.com/products/docker-desktop
```

### 2. Clone and Navigate

```bash
git clone <repository-url>
cd home-network-tracker
```

### 3. Start Infrastructure Services

Start PostgreSQL, Redis, and RabbitMQ using Docker Compose:

```bash
docker-compose up -d postgres redis rabbitmq
```

Verify services are healthy:

```bash
docker-compose logs postgres redis rabbitmq
```

### 4. Run the Processor (Dashboard)

In a terminal, start the Blazor dashboard:

```bash
cd /Users/neddy/Documents/workspace/code/home-network-tracker
dotnet run --project src/Processor/HomeNetworkTracker.Processor.csproj
```

The dashboard will be available at **http://localhost:8080**.

### 5. Run the Sniffer (Real Wi-Fi Capture)

In a **separate terminal**, start the packet sniffer with elevated privileges:

```bash
cd /Users/neddy/Documents/workspace/code/home-network-tracker
sudo INTERFACE_NAME=en1 dotnet run --project src/Sniffer/HomeNetworkTracker.Sniffer.csproj
```

Expected startup output:

```
info: HomeNetworkTracker.Sniffer.CaptureWorker[0]
      Retrieving physical network device list...
info: HomeNetworkTracker.Sniffer.CaptureWorker[0]
      Device: en1 - (null)
info: HomeNetworkTracker.Sniffer.CaptureWorker[0]
      Selected device by fallback: en1 - ...
info: HomeNetworkTracker.Sniffer.CaptureWorker[0]
      Opening network interface: en1
info: HomeNetworkTracker.Sniffer.CaptureWorker[0]
      Packet sniffing started successfully on en1.
```

## Configuration

### Sniffer Environment Variables

| Variable | Default | Description |
|----------|---------|-------------|
| `INTERFACE_NAME` | (auto-select) | Wi-Fi interface to capture (e.g., `en1`, `en0`) |
| `MOCK_MODE` | `false` | Set to `true` for synthetic traffic (testing only) |
| `RABBITMQ_HOST` | `localhost` | RabbitMQ broker host |
| `RABBITMQ_USER` | `guest` | RabbitMQ username |
| `RABBITMQ_PASS` | `guest` | RabbitMQ password |

### Processor Environment Variables

| Variable | Default | Description |
|----------|---------|-------------|
| `ASPNETCORE_ENVIRONMENT` | `Development` | Set to `Production` for release builds |
| `POSTGRES_HOST` | `localhost` | PostgreSQL host |
| `POSTGRES_DB` | `defender_db` | Database name |
| `POSTGRES_USER` | `postgres` | DB username |
| `POSTGRES_PASSWORD` | `postgres` | DB password |
| `REDIS_HOST` | `localhost` | Redis host |
| `RABBITMQ_HOST` | `localhost` | RabbitMQ broker host |

### Identify Your Wi-Fi Interface

Find your Wi-Fi interface name:

```bash
networksetup -listallhardwareports | grep -A 1 "Wi-Fi"
```

Output example:

```
Hardware Port: Wi-Fi
Device: en1
```

Use `en1` (or your actual device) in `INTERFACE_NAME`.

## Building

Build all projects:

```bash
dotnet build HomeNetworkTracker.sln
```

Build specific project:

```bash
dotnet build src/Processor/HomeNetworkTracker.Processor.csproj
```

## Dashboard Usage

### Home Screen

- **Active Security Alerts**: Count of open, unacknowledged alerts
- **Discovered Devices**: Unique local network devices detected
- **Bandwidth (1m Bucket)**: Live bytes and packet count for current minute
- **Top Protocols**: TCP, UDP, ICMP distribution
- **Top Applications**: DNS, HTTP, HTTPS, SSH, etc.
- **Global Traffic Heatmap**: Interactive dark-themed map showing destination intensity
  - **Cyan**: Low traffic (1-10 connections)
  - **Purple**: Moderate (11-25)
  - **Pink**: High (26-50)
  - **Gold**: Critical (50+)
- **Live Traffic Stream**: Real-time packet log
- **Recent Alerts**: Latest security events

### Map Interactions

- **Zoom**: Scroll wheel or pinch
- **Pan**: Click and drag
- **Home Marker**: Blue dot showing your local IP location
- **Destination Areas**: Colored circles showing outbound traffic intensity
- **City Labels**: Destination city and country names
- **Hover**: Click destination areas for IP and connection count

## Security Rules

The processor evaluates the following rules on each packet:

### 1. Volume Rule

**Trigger**: Local IP sends >100 packets to single external destination in 1 minute.

**Action**: Generate alert `VolumeAnomaly` with severity `Warning`.

### 2. Connection Rate Rule

**Trigger**: Local IP makes >50 unique external destination connections in 1 minute.

**Action**: Generate alert `HighConnectionRate` with severity `Warning`.

### 3. New Destination Rule

**Trigger**: Local IP connects to external destination not seen before.

**Action**: Generate alert `NewDestination` with severity `Info`.

### 4. Unknown Device Rule

**Trigger**: Packet originates from local IP not in device inventory.

**Action**: Create new `NetworkDevice` record with `IsTrusted=false`.

## Troubleshooting

### Sniffer fails with permission error

```
Error Code: PermissionDenied
```

**Solution**: Run with `sudo`:

```bash
sudo INTERFACE_NAME=en1 dotnet run --project src/Sniffer/HomeNetworkTracker.Sniffer.csproj
```

### Sniffer falls back to MOCK_MODE

Check the sniffer logs for:

```
Could not select an interface. Falling back to MOCK MODE.
```

**Causes**:
- `INTERFACE_NAME` does not match any physical device
- Device selection logic skipped all non-loopback interfaces

**Solution**: Verify interface name:

```bash
networksetup -listallhardwareports
```

Then set explicitly:

```bash
sudo INTERFACE_NAME=en1 dotnet run --project src/Sniffer/HomeNetworkTracker.Sniffer.csproj
```

### Map shows only "Simulated" locations

**Cause**: Destination IPs have not yet been resolved to real geolocation data.

**Solution**: Wait for the `GeoIpResolverWorker` to resolve IPs. Check processor logs for:

```
GeoIP Resolver: resolved X new IPs this cycle.
```

This runs every 10 seconds and resolves up to 5 IPs per cycle (respecting ip-api.com rate limit of 45 req/min).

### Dashboard shows no devices

**Causes**:
- Sniffer is in MOCK_MODE (check logs)
- No local network traffic captured
- Packets not flowing through the processor

**Solution**:
1. Verify sniffer logs show real packet capture on `en1`
2. Generate network activity (browse the web, ping local IPs)
3. Check processor logs for packet processing

### Redis cache contains stale simulated entries

**Solution**: Clear old geo cache entries:

```bash
python3 - <<'PY'
import redis
r = redis.Redis(host='localhost', port=6379, decode_responses=True)
for key in r.keys('geo:ip:*'):
    r.delete(key)
print('Cleared geo cache')
PY
```

## Database Schema

### SecurityAlerts

```sql
CREATE TABLE security_alerts (
    id SERIAL PRIMARY KEY,
    alert_type VARCHAR(100),
    severity VARCHAR(20),
    timestamp TIMESTAMP,
    details TEXT,
    source_ip VARCHAR(45),
    destination_ip VARCHAR(45),
    status VARCHAR(20)
);
```

### NetworkDevices

```sql
CREATE TABLE network_devices (
    id SERIAL PRIMARY KEY,
    ip_address VARCHAR(45) UNIQUE,
    device_type VARCHAR(100),
    is_trusted BOOLEAN,
    last_seen TIMESTAMP
);
```

## Redis Keys

| Key | TTL | Contents |
|-----|-----|----------|
| `metrics:bandwidth:{yyyyMMddHHmm}` | 1 hour | `bytes`, `packets` |
| `metrics:top_protos:{yyyyMMddHHmm}` | 1 hour | Protocol counts |
| `metrics:top_apps:{yyyyMMddHHmm}` | 1 hour | Application counts |
| `metrics:connections:{yyyyMMddHHmm}` | 1 hour | `srcIp>dstIp` scores |
| `geo:ip:{ip}` | 7 days | `lat`, `lon`, `city`, `country`, `isp` |
| `pending_aggregates` | — | Hourly aggregate keys to flush |

## Development Workflow

### Clean Build

```bash
dotnet clean HomeNetworkTracker.sln
dotnet build HomeNetworkTracker.sln
```

### Run All Services Locally

Terminal 1 (Docker services):

```bash
docker-compose up postgres redis rabbitmq
```

Terminal 2 (Processor):

```bash
dotnet run --project src/Processor/HomeNetworkTracker.Processor.csproj
```

Terminal 3 (Sniffer):

```bash
sudo INTERFACE_NAME=en1 dotnet run --project src/Sniffer/HomeNetworkTracker.Sniffer.csproj
```

Terminal 4 (Monitor logs):

```bash
docker-compose logs -f processor sniffer
```

### Inspect Docker Services

```bash
# View running services
docker-compose ps

# View logs
docker-compose logs -f

# Stop all
docker-compose down

# Stop and remove volumes (clean slate)
docker-compose down -v
```

## Performance Tuning

### Reduce GeoIP API calls

Adjust resolver cycle interval in `src/Processor/Services/GeoIpResolverWorker.cs`:

```csharp
await Task.Delay(10_000, stoppingToken); // Change to 15_000 or higher
```

### Increase map refresh frequency

Adjust metrics timer in `src/Processor/Pages/Index.razor`:

```csharp
metricsTimer = new Timer(async _ => ..., null, 2000, 3000); // Interval in ms
```

### Optimize database queries

Add indices to frequently queried columns in `DefenderDbContext.cs`.

## Future Enhancements

- [ ] IP geolocation via MaxMind GeoIP2 (higher accuracy)
- [ ] Device fingerprinting (OS, browser detection)
- [ ] VPN/Tunnel detection
- [ ] Dark-mode toggle for dashboard
- [ ] Alert suppression rules (allowlist/blocklist)
- [ ] Historical traffic analysis and trends
- [ ] Export alerts as CSV/PDF
- [ ] Multi-network support (multiple Wi-Fi captures)

## License

[Your License Here]

## Support

For issues, questions, or contributions, please open an issue or pull request on the repository.

---

**Last Updated**: 2026-06-16  
**Version**: 1.0.0  
**.NET Target**: 10.0
