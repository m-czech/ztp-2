namespace Notifications.Contracts;

/// <summary>
/// Common shape of a "deliver this notification" command. Each channel has its own concrete
/// message type, so MassTransit routes it to its own exchange and queue, consumed only by that
/// channel's worker instance(s).
/// The <see cref="NotificationId"/> is the idempotency key used by the consumers.
/// </summary>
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

/// <summary>Queue names shared by the publisher (API) and the channel workers.</summary>
public static class ChannelQueues
{
    public const string Email = "notifications-email";
    public const string Push = "notifications-push";

    /// <summary>Queues are declared with x-max-priority = 10; these are the message priorities used.</summary>
    public const byte MaxPriority = 10;
    public const byte HighPriority = 9;
    public const byte LowPriority = 1;
}
