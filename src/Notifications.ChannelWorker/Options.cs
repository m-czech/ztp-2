using Notifications.Core.Domain;

namespace Notifications.ChannelWorker;

public class WorkerOptions
{
    public const string SectionName = "Worker";

    /// <summary>The single channel served by this process (Email or Push).</summary>
    public NotificationChannel Channel { get; set; } = NotificationChannel.Email;

    /// <summary>Maximum number of delivery attempts per notification.</summary>
    public int MaxAttempts { get; set; } = 3;

    /// <summary>Back-off between attempts (seconds).</summary>
    public int[] RetryIntervalsSeconds { get; set; } = []; // empty = default [2, 5, 10] (set in Program.cs; the config binder appends to arrays)

    /// <summary>
    /// Kept small on purpose: RabbitMQ can only reorder by priority the messages still waiting in the
    /// queue, not those already prefetched by a consumer.
    /// </summary>
    public ushort PrefetchCount { get; set; } = 2;

    public int ConcurrentMessageLimit { get; set; } = 2;

    /// <summary>Name of this instance stored with each delivery (defaults to host name and PID).</summary>
    public string? InstanceName { get; set; }
}

public class SimulationOptions
{
    public const string SectionName = "Simulation";

    public int MinLatencyMs { get; set; } = 100;
    public int MaxLatencyMs { get; set; } = 600;

    /// <summary>Probability (0..1) of a random, transient delivery failure.</summary>
    public double FailureRate { get; set; } = 0.1;

    /// <summary>Recipients containing this text always fail (demo of 3 attempts and then Failed).</summary>
    public string AlwaysFailMarker { get; set; } = "fail";

    /// <summary>Recipients containing this text fail on every attempt except the last one (demo of retry and then success).</summary>
    public string FlakyMarker { get; set; } = "flaky";
}
