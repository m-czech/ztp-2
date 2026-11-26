using Notifications.Core.Domain;
using Notifications.Core.Scheduling;

namespace Notifications.Api.Models;

public record CreateNotificationRequest(
    string? Recipient,
    NotificationChannel? Channel,
    string? Content,
    string? TimeZone,
    NotificationPriority? Priority,
    string? ScheduledAt);

public record DeliveryResponse(
    Guid Id,
    Guid NotificationId,
    NotificationChannel Channel,
    string Recipient,
    string Content,
    NotificationPriority Priority,
    DateTimeOffset DeliveredAtUtc,
    string DeliveredAtLocal,
    int Attempt,
    string WorkerInstance)
{
    public static DeliveryResponse From(DeliveryRecord d) => new(
        d.Id, d.NotificationId, d.Channel, d.Recipient, d.Content, d.Priority,
        d.DeliveredAtUtc, d.DeliveredAtLocal, d.Attempt, d.WorkerInstance);
}

public record NotificationResponse(
    Guid Id,
    string Recipient,
    NotificationChannel Channel,
    string Content,
    string TimeZone,
    NotificationPriority Priority,
    NotificationStatus Status,
    DateTimeOffset RequestedSendAtUtc,
    string RequestedSendAtLocal,
    DateTimeOffset SendAtUtc,
    string SendAtLocal,
    bool QuietHoursAdjusted,
    bool IgnoreQuietHours,
    int Attempts,
    string? LastError,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? QueuedAtUtc,
    DateTimeOffset? SentAtUtc,
    DateTimeOffset? CancelledAtUtc,
    DateTimeOffset? FailedAtUtc,
    DeliveryResponse? Delivery)
{
    private const string LocalFormat = "yyyy-MM-dd HH:mm:ss zzz";

    public static NotificationResponse From(Notification n)
    {
        TimeZones.TryResolve(n.TimeZoneId, out var tz);
        return new(
            n.Id, n.Recipient, n.Channel, n.Content, n.TimeZoneId, n.Priority, n.Status,
            n.RequestedSendAtUtc, TimeZones.ToLocal(n.RequestedSendAtUtc, tz).ToString(LocalFormat),
            n.SendAtUtc, TimeZones.ToLocal(n.SendAtUtc, tz).ToString(LocalFormat),
            QuietHoursAdjusted: !n.IgnoreQuietHours && n.SendAtUtc > n.RequestedSendAtUtc,
            n.IgnoreQuietHours, n.Attempts, n.LastError,
            n.CreatedAtUtc, n.QueuedAtUtc, n.SentAtUtc, n.CancelledAtUtc, n.FailedAtUtc,
            n.Delivery is null ? null : DeliveryResponse.From(n.Delivery));
    }
}

public record StatsResponse(
    int Notifications,
    Dictionary<string, int> ByStatus,
    Dictionary<string, int> DeliveriesByChannel,
    Dictionary<string, int> DeliveriesByWorker,
    int Deliveries,
    int DuplicateDeliveries);
