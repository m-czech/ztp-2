using Microsoft.EntityFrameworkCore;
using Notifications.Api.Models;
using Notifications.Api.Scheduling;
using Notifications.Core.Domain;
using Notifications.Core.Persistence;
using Notifications.Core.Scheduling;

namespace Notifications.Api.Services;

public enum CommandOutcome
{
    Ok,
    NotFound,
    Conflict
}

public record CreateResult(Notification? Notification, Dictionary<string, string[]> Errors);

public class NotificationService(
    NotificationsDbContext db,
    INotificationScheduler scheduler,
    QuietHoursPolicy quietHours,
    TimeProvider clock,
    ILogger<NotificationService> logger)
{
    public async Task<CreateResult> CreateAsync(CreateNotificationRequest request, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var errors = CreateNotificationValidator.Validate(request, now, out var valid);
        if (valid is null) return new CreateResult(null, errors);

        var notification = new Notification
        {
            Id = Guid.NewGuid(),
            Recipient = request.Recipient!.Trim(),
            Channel = request.Channel!.Value,
            Content = request.Content!,
            TimeZoneId = request.TimeZone!.Trim(),
            Priority = request.Priority ?? NotificationPriority.Low,
            Status = NotificationStatus.Scheduled,
            RequestedSendAtUtc = valid.RequestedSendAtUtc,
            // Do not simulate deliveries during the recipient's local night.
            SendAtUtc = quietHours.NextAllowed(valid.RequestedSendAtUtc, valid.TimeZone),
            CreatedAtUtc = now
        };

        // 1) Persist first: from now on the notification survives any crash / load spike.
        db.Notifications.Add(notification);
        await db.SaveChangesAsync(ct);

        // 2) Schedule dispatch. If we crash between 1) and 2), OrphanReconcilerJob schedules it later.
        notification.HangfireJobId = scheduler.Schedule(notification.Id, notification.SendAtUtc, notification.Priority);
        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Notification {Id} ({Channel}, {Priority}) for {Recipient} scheduled at {SendAt:o} (requested {Requested:o}, tz {Tz})",
            notification.Id, notification.Channel, notification.Priority, notification.Recipient,
            notification.SendAtUtc, notification.RequestedSendAtUtc, notification.TimeZoneId);

        return new CreateResult(notification, errors);
    }

    public Task<Notification?> GetAsync(Guid id, CancellationToken ct) =>
        db.Notifications.AsNoTracking().Include(n => n.Delivery).FirstOrDefaultAsync(n => n.Id == id, ct);

    public async Task<List<Notification>> ListAsync(
        NotificationStatus? status, NotificationChannel? channel, string? recipient, int limit, CancellationToken ct)
    {
        var query = db.Notifications.AsNoTracking().Include(n => n.Delivery).AsQueryable();
        if (status is not null) query = query.Where(n => n.Status == status);
        if (channel is not null) query = query.Where(n => n.Channel == channel);
        if (!string.IsNullOrWhiteSpace(recipient)) query = query.Where(n => n.Recipient == recipient);
        return await query.OrderByDescending(n => n.CreatedAtUtc).Take(Math.Clamp(limit, 1, 1000)).ToListAsync(ct);
    }

    /// <summary>Forces immediate dispatch of a still-scheduled notification (ignores quiet hours).</summary>
    public async Task<CommandOutcome> SendNowAsync(Guid id, CancellationToken ct)
    {
        var current = await db.Notifications.AsNoTracking().FirstOrDefaultAsync(n => n.Id == id, ct);
        if (current is null) return CommandOutcome.NotFound;

        var now = clock.GetUtcNow();
        // Conditional transition: only a Scheduled notification can be forced.
        var updated = await db.Notifications
            .Where(n => n.Id == id && n.Status == NotificationStatus.Scheduled)
            .ExecuteUpdateAsync(s => s
                .SetProperty(n => n.SendAtUtc, now)
                .SetProperty(n => n.IgnoreQuietHours, true), ct);
        if (updated == 0) return CommandOutcome.Conflict;

        // Enqueue the new job before deleting the old one: never leave the notification without a job.
        // If both run, the dispatcher/consumer idempotency guarantees a single delivery.
        var newJobId = scheduler.EnqueueNow(id, current.Priority);
        if (current.HangfireJobId is not null) scheduler.Delete(current.HangfireJobId);

        await db.Notifications
            .Where(n => n.Id == id && n.Status == NotificationStatus.Scheduled)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.HangfireJobId, newJobId), ct);

        logger.LogInformation("Notification {Id} forced to be sent now (job {JobId})", id, newJobId);
        return CommandOutcome.Ok;
    }

    /// <summary>Cancels a notification that has not been dispatched yet.</summary>
    public async Task<CommandOutcome> CancelAsync(Guid id, CancellationToken ct)
    {
        var current = await db.Notifications.AsNoTracking().FirstOrDefaultAsync(n => n.Id == id, ct);
        if (current is null) return CommandOutcome.NotFound;

        var now = clock.GetUtcNow();
        var updated = await db.Notifications
            .Where(n => n.Id == id && n.Status == NotificationStatus.Scheduled)
            .ExecuteUpdateAsync(s => s
                .SetProperty(n => n.Status, NotificationStatus.Cancelled)
                .SetProperty(n => n.CancelledAtUtc, now), ct);
        if (updated == 0) return CommandOutcome.Conflict;

        // Even if this delete failed, the dispatcher and consumers skip non-Scheduled/Queued notifications.
        if (current.HangfireJobId is not null) scheduler.Delete(current.HangfireJobId);

        logger.LogInformation("Notification {Id} cancelled", id);
        return CommandOutcome.Ok;
    }

    public async Task<StatsResponse> GetStatsAsync(CancellationToken ct)
    {
        var byStatus = await db.Notifications.GroupBy(n => n.Status)
            .Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var byChannel = await db.Deliveries.GroupBy(d => d.Channel)
            .Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var byWorker = await db.Deliveries.GroupBy(d => d.WorkerInstance)
            .Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var deliveries = await db.Deliveries.CountAsync(ct);
        var distinctDelivered = await db.Deliveries.Select(d => d.NotificationId).Distinct().CountAsync(ct);

        return new StatsResponse(
            byStatus.Sum(x => x.Count),
            byStatus.ToDictionary(x => x.Key.ToString(), x => x.Count),
            byChannel.ToDictionary(x => x.Key.ToString(), x => x.Count),
            byWorker.ToDictionary(x => x.Key, x => x.Count),
            deliveries,
            deliveries - distinctDelivered);
    }
}
