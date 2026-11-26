using Notifications.Core.Domain;
using Notifications.Core.Scheduling;

namespace Notifications.Api.Models;

/// <param name="Recipient">E-mail address or device/user id of the recipient.</param>
/// <param name="Channel">Email or Push.</param>
/// <param name="Content">Message body.</param>
/// <param name="TimeZone">Recipient's IANA time zone, e.g. "Europe/Warsaw".</param>
/// <param name="Priority">Low (default) or High.</param>
/// <param name="ScheduledAt">
/// Optional send time. Without an offset ("2026-12-01T09:30:00") it is the recipient's LOCAL time;
/// with an offset/"Z" it is an absolute instant. Omitted = as soon as possible.
/// </param>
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
