using Notifications.Core.Domain;

namespace Notifications.ChannelWorker;

public class WorkerOptions
{
    public const string SectionName = "Worker";

    public NotificationChannel Channel { get; set; } = NotificationChannel.Email;

    public int MaxAttempts { get; set; } = 3;

    public int[] RetryIntervalsSeconds { get; set; } = [];

    public ushort PrefetchCount { get; set; } = 2;

    public int ConcurrentMessageLimit { get; set; } = 2;

    public string? InstanceName { get; set; }
}

public class SimulationOptions
{
    public const string SectionName = "Simulation";

    public int MinLatencyMs { get; set; } = 100;
    public int MaxLatencyMs { get; set; } = 600;

    public double FailureRate { get; set; } = 0.1;

    public string AlwaysFailMarker { get; set; } = "fail";

    public string FlakyMarker { get; set; } = "flaky";
}
