using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Notifications.Core.Persistence;

public static class PersistenceExtensions
{
    public static IServiceCollection AddNotificationsDb(this IServiceCollection services, IConfiguration configuration)
    {
        var cs = configuration.GetConnectionString("Notifications")
                 ?? throw new InvalidOperationException("Missing connection string 'ConnectionStrings:Notifications'.");
        services.AddDbContext<NotificationsDbContext>(o => o.UseNpgsql(cs));
        return services;
    }

    public static bool IsUniqueViolation(this DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
