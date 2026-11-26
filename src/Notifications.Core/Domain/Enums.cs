namespace Notifications.Core.Domain;

/// <summary>Delivery channel. Each channel is handled by a separate worker instance.</summary>
public enum NotificationChannel
{
    Email,
    Push
}

public enum NotificationPriority
{
    Low,
    High
}

/// <summary>
/// Lifecycle of a notification:
/// <code>
/// Scheduled -> Queued -> Sent
///     |           \----> Failed     (after the maximum number of delivery attempts)
///     \--> Cancelled                (only while still Scheduled)
/// </code>
/// </summary>
public enum NotificationStatus
{
    /// <summary>Persisted and waiting (as a Hangfire job) for its send time.</summary>
    Scheduled,
    /// <summary>Handed over to the channel queue (RabbitMQ).</summary>
    Queued,
    /// <summary>Delivered exactly once (a <see cref="DeliveryRecord"/> exists).</summary>
    Sent,
    /// <summary>All delivery attempts failed.</summary>
    Failed,
    /// <summary>Cancelled by the user before dispatch.</summary>
    Cancelled
}
