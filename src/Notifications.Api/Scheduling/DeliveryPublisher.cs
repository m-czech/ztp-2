using MassTransit;
using Notifications.Contracts;
using Notifications.Core.Domain;

namespace Notifications.Api.Scheduling;

public class DeliveryPublisher(IBus bus)
{
    public Task PublishAsync(Notification n, DateTimeOffset nowUtc, CancellationToken ct)
    {
        var high = n.Priority == NotificationPriority.High;
        var priority = high ? ChannelQueues.HighPriority : ChannelQueues.LowPriority;

        void Configure(PublishContext ctx)
        {
            ctx.MessageId = n.Id;
            ctx.Durable = true;
            ctx.SetPriority(priority);
        }

        return n.Channel switch
        {
            NotificationChannel.Email => bus.Publish<EmailDeliveryRequested>(
                new EmailDeliveryRequested(n.Id, n.Recipient, n.Content, n.TimeZoneId, high, nowUtc), ctx => Configure(ctx), ct),
            NotificationChannel.Push => bus.Publish<PushDeliveryRequested>(
                new PushDeliveryRequested(n.Id, n.Recipient, n.Content, n.TimeZoneId, high, nowUtc), ctx => Configure(ctx), ct),
            _ => throw new ArgumentOutOfRangeException(nameof(n), n.Channel, "Unknown channel")
        };
    }
}
