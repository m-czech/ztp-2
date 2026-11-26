namespace Notifications.Core.Domain;

public class Notification
{
    public Guid Id { get; set; }

    public string Recipient { get; set; } = default!;
    public NotificationChannel Channel { get; set; }
    public string Content { get; set; } = default!;

    public string TimeZoneId { get; set; } = default!;

    public NotificationPriority Priority { get; set; }
    public NotificationStatus Status { get; set; }

    public DateTimeOffset RequestedSendAtUtc { get; set; }

    public DateTimeOffset SendAtUtc { get; set; }

    public bool IgnoreQuietHours { get; set; }

    public string? HangfireJobId { get; set; }

    public int Attempts { get; set; }
    public string? LastError { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset? QueuedAtUtc { get; set; }
    public DateTimeOffset? SentAtUtc { get; set; }
    public DateTimeOffset? CancelledAtUtc { get; set; }
    public DateTimeOffset? FailedAtUtc { get; set; }

    public DeliveryRecord? Delivery { get; set; }
}
