using Microsoft.AspNetCore.Mvc;
using Notifications.Api.Models;
using Notifications.Api.Services;
using Notifications.Core.Domain;

namespace Notifications.Api.Controllers;

[ApiController]
[Route("api/notifications")]
[Produces("application/json")]
public class NotificationsController(NotificationService service) : ControllerBase
{
    /// <summary>Creates a notification and schedules its (simulated) delivery.</summary>
    [HttpPost]
    [ProducesResponseType<NotificationResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create([FromBody] CreateNotificationRequest request, CancellationToken ct)
    {
        var result = await service.CreateAsync(request, ct);
        if (result.Notification is null)
            return ValidationProblem(new ValidationProblemDetails(result.Errors));

        return CreatedAtAction(nameof(Get), new { id = result.Notification.Id },
            NotificationResponse.From(result.Notification));
    }

    [HttpGet]
    public async Task<IEnumerable<NotificationResponse>> List(
        [FromQuery] NotificationStatus? status,
        [FromQuery] NotificationChannel? channel,
        [FromQuery] string? recipient,
        [FromQuery] int limit = 100,
        CancellationToken ct = default)
    {
        var items = await service.ListAsync(status, channel, recipient, limit, ct);
        return items.Select(NotificationResponse.From);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<NotificationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        var n = await service.GetAsync(id, ct);
        return n is null ? NotFound() : Ok(NotificationResponse.From(n));
    }

    /// <summary>Forces immediate sending of a scheduled notification (bypasses quiet hours).</summary>
    [HttpPost("{id:guid}/send-now")]
    [ProducesResponseType<NotificationResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<IActionResult> SendNow(Guid id, CancellationToken ct) =>
        Execute(id, service.SendNowAsync, "Only a notification in status 'Scheduled' can be sent now.", ct);

    /// <summary>Cancels a scheduled notification.</summary>
    [HttpPost("{id:guid}/cancel")]
    [ProducesResponseType<NotificationResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Cancel(Guid id, CancellationToken ct) =>
        Execute(id, service.CancelAsync, "Only a notification in status 'Scheduled' can be cancelled.", ct);

    private async Task<IActionResult> Execute(
        Guid id, Func<Guid, CancellationToken, Task<CommandOutcome>> command, string conflictMessage, CancellationToken ct)
    {
        var outcome = await command(id, ct);
        if (outcome == CommandOutcome.NotFound) return NotFound();

        var current = await service.GetAsync(id, ct);
        if (outcome == CommandOutcome.Conflict)
            return Problem(statusCode: StatusCodes.Status409Conflict, title: conflictMessage,
                detail: $"Current status: {current?.Status}");

        return Accepted(NotificationResponse.From(current!));
    }
}
