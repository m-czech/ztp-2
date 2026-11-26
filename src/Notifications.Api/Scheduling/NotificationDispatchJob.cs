using Hangfire;
using Microsoft.EntityFrameworkCore;
using Notifications.Core.Domain;
using Notifications.Core.Persistence;
using Notifications.Core.Scheduling;

namespace Notifications.Api.Scheduling;

/// <summary>
/// Hangfire job executed at the notification's send time. It hands the notification over to the
/// channel queue. The job is idempotent: running it twice (Hangfire retry, crash recovery,
/// "send now" racing the original job) never results in two deliveries.
/// </summary>
public class NotificationDispatchJob(
    NotificationsDbContext db,
    DeliveryPublisher publisher,
    INotificationScheduler scheduler,
    QuietHoursPolicy quietHours,
    TimeProvider clock,
    ILogger<NotificationDispatchJob> logger)
{
    // Infrastructure failures (DB/RabbitMQ down) are retried by Hangfire. These are NOT delivery attempts.
    [AutomaticRetry(Attempts = 10, DelaysInSeconds = [2, 5, 10, 20, 30, 60, 60, 120, 300, 600])]
    [JobDisplayName("Dispatch notification {0}")]
    public async Task DispatchAsync(Guid notificationId, CancellationToken ct)
    {
        var n = await db.Notifications.AsNoTracking().FirstOrDefaultAsync(x => x.Id == notificationId, ct);
        if (n is null)
        {
            logger.LogWarning("Dispatch: notification {Id} does not exist", notificationId);
            return;
        }

        if (n.Status != NotificationStatus.Scheduled)
        {
            logger.LogInformation("Dispatch: notification {Id} skipped, status is {Status}", n.Id, n.Status);
            return;
        }

        var now = clock.GetUtcNow();

        // Re-check quiet hours: a backlog or downtime could have pushed the dispatch into the night.
        if (!n.IgnoreQuietHours && TimeZones.TryResolve(n.TimeZoneId, out var tz))
        {
            var allowedAt = quietHours.NextAllowed(now, tz);
            if (allowedAt > now)
            {
                var jobId = scheduler.Schedule(n.Id, allowedAt, n.Priority);
                await db.Notifications
                    .Where(x => x.Id == n.Id && x.Status == NotificationStatus.Scheduled)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.SendAtUtc, allowedAt)
                        .SetProperty(x => x.HangfireJobId, jobId), ct);
                logger.LogInformation(
                    "Dispatch: notification {Id} falls into recipient's quiet hours ({Tz}), postponed to {At:o}",
                    n.Id, n.TimeZoneId, allowedAt);
                return;
            }
        }

        // Publish FIRST, then mark as Queued. A crash in between makes Hangfire re-run the job and
        // publish again; the channel consumer drops the duplicate (idempotent by NotificationId).
        // The reverse order could lose the message, which is worse than a duplicate.
        await publisher.PublishAsync(n, now, ct);

        var updated = await db.Notifications
            .Where(x => x.Id == n.Id && x.Status == NotificationStatus.Scheduled)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, NotificationStatus.Queued)
                .SetProperty(x => x.QueuedAtUtc, now), ct);

        logger.LogInformation(
            "Dispatch: notification {Id} published to {Channel} queue (priority {Priority}){Note}",
            n.Id, n.Channel, n.Priority, updated == 0 ? " - status changed concurrently" : "");
    }
}
