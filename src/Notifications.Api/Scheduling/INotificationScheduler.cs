using Notifications.Core.Domain;

namespace Notifications.Api.Scheduling;

/// <summary>Schedules the dispatch of a notification (implemented with Hangfire).</summary>
public interface INotificationScheduler
{
    /// <summary>Schedules dispatch at <paramref name="atUtc"/>. Returns the job id.</summary>
    string Schedule(Guid notificationId, DateTimeOffset atUtc, NotificationPriority priority);

    /// <summary>Enqueues dispatch for immediate execution. Returns the job id.</summary>
    string EnqueueNow(Guid notificationId, NotificationPriority priority);

    /// <summary>Removes a scheduled job (no-op if it does not exist anymore).</summary>
    void Delete(string jobId);
}
