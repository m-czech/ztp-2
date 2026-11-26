using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Notifications.Core.Persistence;

/// <summary>Used only by the "dotnet ef" tooling to generate migrations.</summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<NotificationsDbContext>
{
    public NotificationsDbContext CreateDbContext(string[] args)
    {
        var cs = Environment.GetEnvironmentVariable("ConnectionStrings__Notifications")
                 ?? "Host=localhost;Port=5432;Database=notifications;Username=notifications;Password=notifications";
        var options = new DbContextOptionsBuilder<NotificationsDbContext>().UseNpgsql(cs).Options;
        return new NotificationsDbContext(options);
    }
}
