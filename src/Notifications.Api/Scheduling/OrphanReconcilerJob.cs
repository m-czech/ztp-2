using Hangfire;
using Microsoft.EntityFrameworkCore;
using Notifications.Core.Domain;
using Notifications.Core.Persistence;

namespace Notifications.Api.Scheduling;

/// <summary>
/// Safety net (recurring every minute): a notification is first stored, then its Hangfire job is created.
/// If the process crashed between those two steps, the notification would never be sent; this job
/// finds such notifications and schedules them.
/// </summary>
public class OrphanReconcilerJob(
    NotificationsDbContext db,
    INotificationScheduler scheduler,
    TimeProvider clock,
    ILogger<OrphanReconcilerJob> logger)
{
    public const string RecurringJobId = "orphan-reconciler";
    private static readonly TimeSpan GracePeriod = TimeSpan.FromMinutes(1);

    [DisableConcurrentExecution(timeoutInSeconds: 60)]
    [AutomaticRetry(Attempts = 0)]
    public async Task RunAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var cutoff = now - GracePeriod;

        var orphans = await db.Notifications.AsNoTracking()
            .Where(n => n.Status == NotificationStatus.Scheduled && n.HangfireJobId == null && n.CreatedAtUtc < cutoff)
            .OrderBy(n => n.SendAtUtc)
            .Take(500)
            .ToListAsync(ct);

        foreach (var n in orphans)
        {
            var at = n.SendAtUtc > now ? n.SendAtUtc : now;
            var jobId = scheduler.Schedule(n.Id, at, n.Priority);
            var updated = await db.Notifications
                .Where(x => x.Id == n.Id && x.HangfireJobId == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.HangfireJobId, jobId), ct);

            if (updated == 0) scheduler.Delete(jobId); // someone else scheduled it meanwhile
            else logger.LogWarning("Reconciler: orphaned notification {Id} scheduled (job {JobId})", n.Id, jobId);
        }
    }
}
