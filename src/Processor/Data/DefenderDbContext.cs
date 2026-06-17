using Microsoft.EntityFrameworkCore;

namespace HomeNetworkTracker.Processor.Data
{
    public class DefenderDbContext : DbContext
    {
        public DefenderDbContext(DbContextOptions<DefenderDbContext> options) : base(options)
        {
        }

        public DbSet<NetworkDevice> NetworkDevices => Set<NetworkDevice>();
        public DbSet<TrafficLog> TrafficLogs => Set<TrafficLog>();
        public DbSet<SecurityAlert> SecurityAlerts => Set<SecurityAlert>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Indexes for faster lookups
            modelBuilder.Entity<NetworkDevice>()
                .HasIndex(d => d.IpAddress);

            modelBuilder.Entity<TrafficLog>()
                .HasIndex(l => new { l.SourceIp, l.TimestampBucket });

            modelBuilder.Entity<SecurityAlert>()
                .HasIndex(a => a.Status);
        }
    }
}
