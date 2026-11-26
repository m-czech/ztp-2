using Hangfire;
using Notifications.Core.Domain;

namespace Notifications.Api.Scheduling;

public class HangfireNotificationScheduler(IBackgroundJobClient jobs) : INotificationScheduler
{
    public const string HighQueue = "high";
    public const string DefaultQueue = "default";
    public const string LowQueue = "low";
    public static readonly string[] AllQueues = [HighQueue, DefaultQueue, LowQueue];

    public static string QueueFor(NotificationPriority priority) =>
        priority == NotificationPriority.High ? HighQueue : LowQueue;

    public string Schedule(Guid notificationId, DateTimeOffset atUtc, NotificationPriority priority) =>
        jobs.Schedule<NotificationDispatchJob>(
            QueueFor(priority),
            job => job.DispatchAsync(notificationId, CancellationToken.None),
            atUtc);

    public string EnqueueNow(Guid notificationId, NotificationPriority priority) =>
        jobs.Enqueue<NotificationDispatchJob>(
            QueueFor(priority),
            job => job.DispatchAsync(notificationId, CancellationToken.None));

    public void Delete(string jobId) => jobs.Delete(jobId);
}
