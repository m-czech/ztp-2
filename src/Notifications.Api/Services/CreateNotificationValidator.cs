using Notifications.Api.Models;
using Notifications.Core.Scheduling;

namespace Notifications.Api.Services;

public record ValidatedCreateRequest(TimeZoneInfo TimeZone, DateTimeOffset RequestedSendAtUtc);

public static class CreateNotificationValidator
{
    /// <summary>A requested time this far in the past is still accepted (clock skew, slow clients).</summary>
    public static readonly TimeSpan PastTolerance = TimeSpan.FromMinutes(1);

    public const int MaxContentLength = 4000;
    public const int MaxRecipientLength = 320;

    public static Dictionary<string, string[]> Validate(
        CreateNotificationRequest request, DateTimeOffset nowUtc, out ValidatedCreateRequest? result)
    {
        var errors = new Dictionary<string, string[]>();
        result = null;

        if (string.IsNullOrWhiteSpace(request.Recipient))
            errors[nameof(request.Recipient)] = ["Recipient is required."];
        else if (request.Recipient.Length > MaxRecipientLength)
            errors[nameof(request.Recipient)] = [$"Recipient must be at most {MaxRecipientLength} characters."];

        if (request.Channel is null)
            errors[nameof(request.Channel)] = ["Channel is required (Email or Push)."];

        if (string.IsNullOrWhiteSpace(request.Content))
            errors[nameof(request.Content)] = ["Content is required."];
        else if (request.Content.Length > MaxContentLength)
            errors[nameof(request.Content)] = [$"Content must be at most {MaxContentLength} characters."];

        if (!TimeZones.TryResolve(request.TimeZone, out var tz))
        {
            errors[nameof(request.TimeZone)] = [$"Unknown or missing time zone '{request.TimeZone}'. Use an IANA id, e.g. 'Europe/Warsaw'."];
            return errors;
        }

        var requested = nowUtc;
        if (!string.IsNullOrWhiteSpace(request.ScheduledAt))
        {
            if (!TimeZones.TryParseScheduledAt(request.ScheduledAt, tz, out requested))
                errors[nameof(request.ScheduledAt)] = ["Invalid date/time. Use ISO 8601, e.g. '2026-12-01T09:30:00'."];
            else if (requested < nowUtc - PastTolerance)
                errors[nameof(request.ScheduledAt)] = ["Scheduled time must be in the future."];
            else if (requested < nowUtc)
                requested = nowUtc;
        }

        if (errors.Count == 0)
            result = new ValidatedCreateRequest(tz, requested);

        return errors;
    }
}
