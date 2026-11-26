namespace Notifications.Core.Domain;

/// <summary>
/// Simulated recipient "inbox" entry. Writing this row IS the (simulated) delivery.
/// <see cref="NotificationId"/> has a UNIQUE index, so a second delivery of the same
/// notification is impossible at the database level (exactly-once guarantee).
/// </summary>
public class DeliveryRecord
{
    public Guid Id { get; set; }
    public Guid NotificationId { get; set; }
    public NotificationChannel Channel { get; set; }
    public string Recipient { get; set; } = default!;
    public string Content { get; set; } = default!;
    public NotificationPriority Priority { get; set; }
    public DateTimeOffset DeliveredAtUtc { get; set; }

    /// <summary>Delivery time in the recipient's local time zone (for readability).</summary>
    public string DeliveredAtLocal { get; set; } = default!;

    /// <summary>Which delivery attempt succeeded (1..MaxAttempts).</summary>
    public int Attempt { get; set; }

    /// <summary>Worker instance (host/pid) that performed the delivery.</summary>
    public string WorkerInstance { get; set; } = default!;
}
