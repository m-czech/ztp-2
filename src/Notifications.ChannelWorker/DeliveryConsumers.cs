using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Notifications.Contracts;
using Notifications.Core.Domain;
using Notifications.Core.Persistence;
using Notifications.Core.Scheduling;

namespace Notifications.ChannelWorker;

public class EmailDeliveryConsumer(
    NotificationsDbContext db, DeliverySimulator simulator, IOptions<WorkerOptions> options,
    TimeProvider clock, ILogger<EmailDeliveryConsumer> logger)
    : DeliveryConsumer<EmailDeliveryRequested>(db, simulator, options, clock, logger)
{
    protected override NotificationChannel Channel => NotificationChannel.Email;
}

public class PushDeliveryConsumer(
    NotificationsDbContext db, DeliverySimulator simulator, IOptions<WorkerOptions> options,
    TimeProvider clock, ILogger<PushDeliveryConsumer> logger)
    : DeliveryConsumer<PushDeliveryRequested>(db, simulator, options, clock, logger)
{
    protected override NotificationChannel Channel => NotificationChannel.Push;
}

/// <summary>
/// Idempotent delivery consumer: exactly-once delivery on top of the at-least-once transport.
/// <list type="number">
/// <item>Duplicates (status Sent/Cancelled/Failed) are acknowledged and ignored.</item>
/// <item>Every attempt is counted in the database (it survives worker crashes), at most MaxAttempts.</item>
/// <item>The simulated delivery is an INSERT of a <see cref="DeliveryRecord"/> (UNIQUE NotificationId)
///       committed atomically with the status change to Sent, so a second delivery is impossible.</item>
/// </list>
/// </summary>
public abstract class DeliveryConsumer<T>(
    NotificationsDbContext db,
    DeliverySimulator simulator,
    IOptions<WorkerOptions> options,
    TimeProvider clock,
    ILogger logger) : IConsumer<T>
    where T : class, IDeliveryRequested
{
    private static readonly NotificationStatus[] Deliverable = [NotificationStatus.Scheduled, NotificationStatus.Queued];

    protected abstract NotificationChannel Channel { get; }

    public async Task Consume(ConsumeContext<T> context)
    {
        var message = context.Message;
        var id = message.NotificationId;
        var ct = context.CancellationToken;
        var maxAttempts = options.Value.MaxAttempts;

        var notification = await db.Notifications.AsNoTracking().FirstOrDefaultAsync(n => n.Id == id, ct);
        if (notification is null)
        {
            logger.LogWarning("[{Channel}] Notification {Id} not found - message dropped", Channel, id);
            return;
        }

        if (!Deliverable.Contains(notification.Status))
        {
            logger.LogInformation("[{Channel}] Notification {Id} is already {Status} - duplicate/obsolete message ignored",
                Channel, id, notification.Status);
            return;
        }

        // Count the attempt atomically, before trying (a crash during delivery still counts).
        var counted = await db.Notifications
            .Where(n => n.Id == id && (n.Status == NotificationStatus.Scheduled || n.Status == NotificationStatus.Queued))
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.Attempts, n => n.Attempts + 1), ct);
        if (counted == 0) return;

        var attempt = await db.Notifications.Where(n => n.Id == id).Select(n => n.Attempts).FirstAsync(ct);
        if (attempt > maxAttempts)
        {
            // E.g. redelivered after a crash that happened right after the last failed attempt.
            await MarkFailedAsync(id, $"Exceeded {maxAttempts} delivery attempts.", ct);
            return;
        }

        try
        {
            await simulator.SimulateAsync(message, attempt, ct);
        }
        catch (SimulatedDeliveryException ex)
        {
            if (attempt >= maxAttempts)
            {
                await MarkFailedAsync(id, ex.Message, ct);
                logger.LogError("[{Channel}] Notification {Id} FAILED after {Attempt}/{Max} attempts: {Error}",
                    Channel, id, attempt, maxAttempts, ex.Message);
                return; // ack: give up, the notification is marked Failed
            }

            await db.Notifications
                .Where(n => n.Id == id)
                .ExecuteUpdateAsync(s => s.SetProperty(n => n.LastError, ex.Message), ct);
            logger.LogWarning("[{Channel}] Notification {Id} attempt {Attempt}/{Max} failed: {Error} - will retry",
                Channel, id, attempt, maxAttempts, ex.Message);
            throw; // MassTransit retry policy redelivers the message after a back-off
        }

        await DeliverAsync(message, notification, attempt, ct);
    }

    private async Task DeliverAsync(T message, Notification notification, int attempt, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        TimeZones.TryResolve(notification.TimeZoneId, out var tz);

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        db.Deliveries.Add(new DeliveryRecord
        {
            Id = Guid.NewGuid(),
            NotificationId = notification.Id,
            Channel = Channel,
            Recipient = notification.Recipient,
            Content = notification.Content,
            Priority = notification.Priority,
            DeliveredAtUtc = now,
            DeliveredAtLocal = TimeZones.ToLocal(now, tz).ToString("yyyy-MM-dd HH:mm:ss zzz"),
            Attempt = attempt,
            WorkerInstance = WorkerIdentity.Name(options.Value)
        });

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            await tx.RollbackAsync(ct);
            logger.LogInformation("[{Channel}] Notification {Id} was already delivered - duplicate ignored",
                Channel, notification.Id);
            return;
        }

        var updated = await db.Notifications
            .Where(n => n.Id == notification.Id && (n.Status == NotificationStatus.Scheduled || n.Status == NotificationStatus.Queued))
            .ExecuteUpdateAsync(s => s
                .SetProperty(n => n.Status, NotificationStatus.Sent)
                .SetProperty(n => n.SentAtUtc, now)
                .SetProperty(n => n.LastError, (string?)null), ct);

        if (updated == 0)
        {
            await tx.RollbackAsync(ct);
            logger.LogInformation("[{Channel}] Notification {Id} changed status concurrently (cancelled?) - not delivered",
                Channel, notification.Id);
            return;
        }

        await tx.CommitAsync(ct);

        logger.LogInformation(
            "[{Channel}] DELIVERED notification {Id} ({Priority}) to {Recipient} at {Local} (attempt {Attempt}): \"{Content}\"",
            Channel, notification.Id, notification.Priority, notification.Recipient,
            TimeZones.ToLocal(now, tz).ToString("yyyy-MM-dd HH:mm:ss zzz"), attempt, notification.Content);
    }

    private Task<int> MarkFailedAsync(Guid id, string error, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return db.Notifications
            .Where(n => n.Id == id && (n.Status == NotificationStatus.Scheduled || n.Status == NotificationStatus.Queued))
            .ExecuteUpdateAsync(s => s
                .SetProperty(n => n.Status, NotificationStatus.Failed)
                .SetProperty(n => n.FailedAtUtc, now)
                .SetProperty(n => n.LastError, error), ct);
    }
}

public static class WorkerIdentity
{
    public static string Name(WorkerOptions options) =>
        string.IsNullOrWhiteSpace(options.InstanceName)
            ? $"{options.Channel.ToString().ToLowerInvariant()}-worker@{Environment.MachineName}#{Environment.ProcessId}"
            : options.InstanceName;
}
