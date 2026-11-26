namespace Notifications.Contracts;

public interface IDeliveryRequested
{
    Guid NotificationId { get; }
    string Recipient { get; }
    string Content { get; }
    string TimeZoneId { get; }
    bool HighPriority { get; }
    DateTimeOffset DispatchedAtUtc { get; }
}

public record EmailDeliveryRequested(
    Guid NotificationId,
    string Recipient,
    string Content,
    string TimeZoneId,
    bool HighPriority,
    DateTimeOffset DispatchedAtUtc) : IDeliveryRequested;

public record PushDeliveryRequested(
    Guid NotificationId,
    string Recipient,
    string Content,
    string TimeZoneId,
    bool HighPriority,
    DateTimeOffset DispatchedAtUtc) : IDeliveryRequested;

public static class ChannelQueues
{
    public const string Email = "notifications-email";
    public const string Push = "notifications-push";

    public const byte MaxPriority = 10;
    public const byte HighPriority = 9;
    public const byte LowPriority = 1;
}
