using Microsoft.Extensions.Options;
using Notifications.Contracts;

namespace Notifications.ChannelWorker;

public class SimulatedDeliveryException(string message) : Exception(message);

/// <summary>
/// Simulates talking to an external provider (SMTP server / push gateway): random latency and failures.
/// No real e-mail or push is sent.
/// </summary>
public class DeliverySimulator(IOptions<SimulationOptions> simulation, IOptions<WorkerOptions> worker)
{
    public async Task SimulateAsync(IDeliveryRequested message, int attempt, CancellationToken ct)
    {
        var o = simulation.Value;
        var min = Math.Max(0, o.MinLatencyMs);
        var max = Math.Max(min, o.MaxLatencyMs);
        await Task.Delay(Random.Shared.Next(min, max + 1), ct);

        if (!string.IsNullOrEmpty(o.AlwaysFailMarker) &&
            message.Recipient.Contains(o.AlwaysFailMarker, StringComparison.OrdinalIgnoreCase))
            throw new SimulatedDeliveryException($"Recipient '{message.Recipient}' is unreachable (simulated permanent failure).");

        if (!string.IsNullOrEmpty(o.FlakyMarker) &&
            message.Recipient.Contains(o.FlakyMarker, StringComparison.OrdinalIgnoreCase) &&
            attempt < worker.Value.MaxAttempts)
            throw new SimulatedDeliveryException($"Provider timeout (simulated flaky recipient, attempt {attempt}).");

        if (Random.Shared.NextDouble() < o.FailureRate)
            throw new SimulatedDeliveryException("Provider returned 503 Service Unavailable (simulated transient failure).");
    }
}
