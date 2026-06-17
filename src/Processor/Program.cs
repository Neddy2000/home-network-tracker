using System;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.EntityFrameworkCore;
using StackExchange.Redis;
using MassTransit;
using HomeNetworkTracker.Processor.Data;
using HomeNetworkTracker.Processor.Hubs;
using HomeNetworkTracker.Processor.Rules;
using HomeNetworkTracker.Processor.Consumers;
using HomeNetworkTracker.Processor.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorPages();
builder.Services.AddServerSideBlazor();

// Database Configuration
var pgHost = Environment.GetEnvironmentVariable("POSTGRES_HOST") ?? "localhost";
var pgDb = Environment.GetEnvironmentVariable("POSTGRES_DB") ?? "hnt_db";
var pgUser = Environment.GetEnvironmentVariable("POSTGRES_USER") ?? "postgres";
var pgPass = Environment.GetEnvironmentVariable("POSTGRES_PASSWORD") ?? "postgres";
var connString = $"Host={pgHost};Database={pgDb};Username={pgUser};Password={pgPass};Timeout=15;CommandTimeout=15";

builder.Services.AddDbContextFactory<DefenderDbContext>(options =>
    options.UseNpgsql(connString));

// Redis Configuration
var redisHost = Environment.GetEnvironmentVariable("REDIS_HOST") ?? "localhost";
builder.Services.AddSingleton<IConnectionMultiplexer>(sp =>
{
    var configuration = ConfigurationOptions.Parse(redisHost);
    configuration.ResolveDns = true;
    return ConnectionMultiplexer.Connect(configuration);
});

// Pluggable Rules Engine Injection
builder.Services.AddSingleton<ITrafficRule, VolumeRule>();
builder.Services.AddSingleton<ITrafficRule, ConnectionRateRule>();
builder.Services.AddSingleton<ITrafficRule, NewDestinationRule>();
builder.Services.AddSingleton<ITrafficRule, UnknownDeviceRule>();

// GeoIP lookup services
builder.Services.AddHttpClient<GeoIpService>();
builder.Services.AddHostedService<GeoIpResolverWorker>();

// MassTransit with RabbitMQ Setup
builder.Services.AddMassTransit(x =>
{
    x.AddConsumer<PacketMetadataConsumer>();

    x.UsingRabbitMq((context, cfg) =>
    {
        var mqHost = Environment.GetEnvironmentVariable("RABBITMQ_HOST") ?? "localhost";
        var mqUser = Environment.GetEnvironmentVariable("RABBITMQ_USER") ?? "guest";
        var mqPass = Environment.GetEnvironmentVariable("RABBITMQ_PASS") ?? "guest";

        cfg.Host(mqHost, "/", h =>
        {
            h.Username(mqUser);
            h.Password(mqPass);
        });

        cfg.ReceiveEndpoint("packet-events", e =>
        {
            e.ConfigureConsumer<PacketMetadataConsumer>(context);
        });
    });
});

// Periodic Background Aggregate Flusher
builder.Services.AddHostedService<TrafficLogFlusher>();

var app = builder.Build();

// Auto-run DB migrations/EnsureCreated on Startup
using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<DefenderDbContext>();
    try
    {
        Console.WriteLine("Verifying database schema...");
        dbContext.Database.EnsureCreated();
        Console.WriteLine("Database verified successfully.");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Database initialization failed: {ex.Message}");
    }
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseStaticFiles();

app.UseRouting();

app.MapBlazorHub();
app.MapHub<AlertHub>("/alerthub");
app.MapFallbackToPage("/_Host");

app.Run();
