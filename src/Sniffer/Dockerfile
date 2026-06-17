FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /app

# Copy csproj and restore dependencies
COPY src/Shared/HomeNetworkTracker.Shared.csproj src/Shared/
COPY src/Sniffer/HomeNetworkTracker.Sniffer.csproj src/Sniffer/
RUN dotnet restore src/Sniffer/HomeNetworkTracker.Sniffer.csproj

# Copy code files and publish
COPY src/Shared/ src/Shared/
COPY src/Sniffer/ src/Sniffer/
RUN dotnet publish src/Sniffer/HomeNetworkTracker.Sniffer.csproj -c Release -o /app/out

# Runtime stage
FROM mcr.microsoft.com/dotnet/runtime:10.0 AS runtime
WORKDIR /app

# Install libpcap for SharpPcap packet capture
RUN apt-get update && apt-get install -y --no-install-recommends \
    libpcap-dev \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/out ./

ENTRYPOINT ["dotnet", "HomeNetworkTracker.Sniffer.dll"]
