using Notifications.Core.Domain;

namespace Notifications.Api.Scheduling;

public interface INotificationScheduler
{
    string Schedule(Guid notificationId, DateTimeOffset atUtc, NotificationPriority priority);

    string EnqueueNow(Guid notificationId, NotificationPriority priority);

    void Delete(string jobId);
}
