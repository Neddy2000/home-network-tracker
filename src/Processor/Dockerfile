FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /app

# Copy csproj files and restore
COPY src/Shared/HomeNetworkTracker.Shared.csproj src/Shared/
COPY src/Processor/HomeNetworkTracker.Processor.csproj src/Processor/
RUN dotnet restore src/Processor/HomeNetworkTracker.Processor.csproj

# Copy code files and publish
COPY src/Shared/ src/Shared/
COPY src/Processor/ src/Processor/
RUN dotnet publish src/Processor/HomeNetworkTracker.Processor.csproj -c Release -o /app/out

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/out ./

EXPOSE 8080

ENTRYPOINT ["dotnet", "HomeNetworkTracker.Processor.dll"]
