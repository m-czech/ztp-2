namespace Notifications.Core.Domain;

public class DeliveryRecord
{
    public Guid Id { get; set; }
    public Guid NotificationId { get; set; }
    public NotificationChannel Channel { get; set; }
    public string Recipient { get; set; } = default!;
    public string Content { get; set; } = default!;
    public NotificationPriority Priority { get; set; }
    public DateTimeOffset DeliveredAtUtc { get; set; }

    public string DeliveredAtLocal { get; set; } = default!;

    public int Attempt { get; set; }

    public string WorkerInstance { get; set; } = default!;
}
