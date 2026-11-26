namespace Notifications.Core.Domain;

public class Notification
{
    public Guid Id { get; set; }

    public string Recipient { get; set; } = default!;
    public NotificationChannel Channel { get; set; }
    public string Content { get; set; } = default!;

    /// <summary>Recipient's time zone (IANA id, e.g. "Europe/Warsaw").</summary>
    public string TimeZoneId { get; set; } = default!;

    public NotificationPriority Priority { get; set; }
    public NotificationStatus Status { get; set; }

    /// <summary>The moment requested by the user (UTC).</summary>
    public DateTimeOffset RequestedSendAtUtc { get; set; }

    /// <summary>Effective send moment (UTC) after shifting it out of the recipient's night hours.</summary>
    public DateTimeOffset SendAtUtc { get; set; }

    /// <summary>Set by "send now": the dispatcher does not apply quiet hours.</summary>
    public bool IgnoreQuietHours { get; set; }

    /// <summary>Id of the Hangfire job that will dispatch this notification.</summary>
    public string? HangfireJobId { get; set; }

    /// <summary>Number of delivery attempts made by the channel worker.</summary>
    public int Attempts { get; set; }
    public string? LastError { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset? QueuedAtUtc { get; set; }
    public DateTimeOffset? SentAtUtc { get; set; }
    public DateTimeOffset? CancelledAtUtc { get; set; }
    public DateTimeOffset? FailedAtUtc { get; set; }

    public DeliveryRecord? Delivery { get; set; }
}
