using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Notifications.Api.Models;
using Notifications.Api.Services;
using Notifications.Core.Domain;
using Notifications.Core.Persistence;

namespace Notifications.Api.Controllers;

/// <summary>Simulated recipients' inboxes: one record per delivered notification.</summary>
[ApiController]
[Route("api/deliveries")]
[Produces("application/json")]
public class DeliveriesController(NotificationsDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IEnumerable<DeliveryResponse>> List(
        [FromQuery] string? recipient,
        [FromQuery] NotificationChannel? channel,
        [FromQuery] int limit = 100,
        CancellationToken ct = default)
    {
        var query = db.Deliveries.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(recipient)) query = query.Where(d => d.Recipient == recipient);
        if (channel is not null) query = query.Where(d => d.Channel == channel);
        var items = await query.OrderByDescending(d => d.DeliveredAtUtc).Take(Math.Clamp(limit, 1, 1000)).ToListAsync(ct);
        return items.Select(DeliveryResponse.From);
    }
}

[ApiController]
[Route("api/stats")]
[Produces("application/json")]
public class StatsController(NotificationService service) : ControllerBase
{
    /// <summary>Counts by status and per worker instance; DuplicateDeliveries must always be 0.</summary>
    [HttpGet]
    public Task<StatsResponse> Get(CancellationToken ct) => service.GetStatsAsync(ct);
}
