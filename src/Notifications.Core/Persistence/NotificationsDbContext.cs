using Microsoft.EntityFrameworkCore;
using Notifications.Core.Domain;

namespace Notifications.Core.Persistence;

public class NotificationsDbContext(DbContextOptions<NotificationsDbContext> options) : DbContext(options)
{
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<DeliveryRecord> Deliveries => Set<DeliveryRecord>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Notification>(e =>
        {
            e.ToTable("notifications");
            e.HasKey(x => x.Id);
            e.Property(x => x.Recipient).HasMaxLength(320).IsRequired();
            e.Property(x => x.Content).HasMaxLength(4000).IsRequired();
            e.Property(x => x.TimeZoneId).HasMaxLength(100).IsRequired();
            e.Property(x => x.Channel).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Priority).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.HangfireJobId).HasMaxLength(64);
            e.Property(x => x.LastError).HasMaxLength(2000);
            e.HasIndex(x => new { x.Status, x.SendAtUtc });
            e.HasIndex(x => x.Recipient);
            e.HasOne(x => x.Delivery)
                .WithOne()
                .HasForeignKey<DeliveryRecord>(d => d.NotificationId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<DeliveryRecord>(e =>
        {
            e.ToTable("deliveries");
            e.HasKey(x => x.Id);
            // Exactly-once guarantee: at most one delivery per notification.
            e.HasIndex(x => x.NotificationId).IsUnique();
            e.HasIndex(x => x.Recipient);
            e.Property(x => x.Recipient).HasMaxLength(320).IsRequired();
            e.Property(x => x.Content).HasMaxLength(4000).IsRequired();
            e.Property(x => x.Channel).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Priority).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.DeliveredAtLocal).HasMaxLength(64);
            e.Property(x => x.WorkerInstance).HasMaxLength(200);
        });
    }
}
