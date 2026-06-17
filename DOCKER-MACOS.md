Development on macOS

Why this matters

Docker for mac runs inside a Linux VM. A container started with `network_mode: "host"` will bind to the VM's network interfaces, not the macOS host's physical adapters. That means a packet-capture container using host networking will not see traffic from your Mac's network devices.

Recommended macOS workflow

1) Run the infrastructure (Postgres, Redis, RabbitMQ, Processor) in Docker, but do NOT run the Sniffer container.

   ```bash
   # start the infra and processor only
   docker compose up -d --build postgres redis rabbitmq processor
   ```

2) Run the Packet Sniffer natively on macOS so it can bind to your physical network interfaces.

   ```bash
   # from the repo root
   cd src/Sniffer
   # run the sniffer locally and point it at the RabbitMQ service on localhost
   RABBITMQ_HOST=localhost dotnet run --project HomeNetworkTracker.Sniffer.csproj --configuration Release
   ```

Notes and tips

- The `docker-compose.yml` includes `MOCK_MODE` environment variable on the `sniffer` service. For development and testing you can set `MOCK_MODE=true` to avoid requiring physical packet capture.
- If you want the sniffer to talk to services in Docker and the services expose ports on the macOS host (they do in the provided compose file), use `localhost` for `RABBITMQ_HOST` (and other services).

Production on Linux

- On a Linux host you can deploy the Sniffer container with `network_mode: "host"` and add the following capabilities to allow packet capture:

  ```yaml
  cap_add:
    - NET_ADMIN
    - NET_RAW
  network_mode: "host"
  ```

- The Sniffer `Dockerfile` must install libpcap development libraries (already handled in `src/Sniffer/Dockerfile` via `libpcap-dev`).

Security and privileges

- Running with `NET_ADMIN`/`NET_RAW` and host networking grants elevated privileges. Only run this configuration on trusted, controlled hosts.

