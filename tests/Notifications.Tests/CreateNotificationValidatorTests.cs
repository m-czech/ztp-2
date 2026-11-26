using Notifications.Api.Models;
using Notifications.Api.Services;
using Notifications.Core.Domain;

namespace Notifications.Tests;

public class CreateNotificationValidatorTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-11-26T12:00:00Z");

    private static CreateNotificationRequest Valid(string? scheduledAt = null, string? tz = "Europe/Warsaw") => new(
        Recipient: "jan.kowalski@example.com",
        Channel: NotificationChannel.Email,
        Content: "Hello",
        TimeZone: tz,
        Priority: NotificationPriority.High,
        ScheduledAt: scheduledAt);

    [Fact]
    public void Valid_request_without_time_is_sent_as_soon_as_possible()
    {
        var errors = CreateNotificationValidator.Validate(Valid(), Now, out var result);

        Assert.Empty(errors);
        Assert.NotNull(result);
        Assert.Equal(Now, result.RequestedSendAtUtc);
    }

    [Fact]
    public void Local_time_is_converted_using_recipient_time_zone()
    {
        var errors = CreateNotificationValidator.Validate(Valid("2026-11-27T10:00:00"), Now, out var result);

        Assert.Empty(errors);
        Assert.Equal(DateTimeOffset.Parse("2026-11-27T09:00:00Z"), result!.RequestedSendAtUtc);
    }

    [Fact]
    public void Past_time_is_rejected()
    {
        var errors = CreateNotificationValidator.Validate(Valid("2026-11-26T11:00:00Z"), Now, out var result);

        Assert.Null(result);
        Assert.Contains(nameof(CreateNotificationRequest.ScheduledAt), errors.Keys);
    }

    [Fact]
    public void Slightly_past_time_within_tolerance_is_sent_now()
    {
        var errors = CreateNotificationValidator.Validate(Valid("2026-11-26T11:59:30Z"), Now, out var result);

        Assert.Empty(errors);
        Assert.Equal(Now, result!.RequestedSendAtUtc);
    }

    [Fact]
    public void Unknown_time_zone_is_rejected()
    {
        var errors = CreateNotificationValidator.Validate(Valid(tz: "Nowhere/City"), Now, out var result);

        Assert.Null(result);
        Assert.Contains(nameof(CreateNotificationRequest.TimeZone), errors.Keys);
    }

    [Fact]
    public void Missing_fields_are_reported()
    {
        var request = new CreateNotificationRequest(null, null, " ", "Europe/Warsaw", null, null);

        var errors = CreateNotificationValidator.Validate(request, Now, out var result);

        Assert.Null(result);
        Assert.Contains(nameof(CreateNotificationRequest.Recipient), errors.Keys);
        Assert.Contains(nameof(CreateNotificationRequest.Channel), errors.Keys);
        Assert.Contains(nameof(CreateNotificationRequest.Content), errors.Keys);
    }
}
