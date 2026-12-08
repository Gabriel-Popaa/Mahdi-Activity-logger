using ActivityLogger.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace ActivityLogger.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<ActivityEvent> Events => Set<ActivityEvent>();
    public DbSet<Device> Devices => Set<Device>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<ActivityEvent>(e =>
        {
            e.HasIndex(x => x.ClientId).IsUnique();
            e.HasIndex(x => x.Timestamp);
            e.HasIndex(x => new { x.DeviceId, x.Timestamp });
            e.HasIndex(x => x.Type);
            e.Property(x => x.Type).HasMaxLength(64);
            e.Property(x => x.DeviceId).HasMaxLength(128);
        });

        b.Entity<Device>(d =>
        {
            d.HasKey(x => x.Id);
            d.Property(x => x.Id).HasMaxLength(128);
        });
    }
}
