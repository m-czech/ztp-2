namespace Notifications.Core.Domain;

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

public enum NotificationStatus
{
    Scheduled,
    Queued,
    Sent,
    Failed,
    Cancelled
}
