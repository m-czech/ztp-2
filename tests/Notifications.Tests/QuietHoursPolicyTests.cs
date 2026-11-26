using Notifications.Core.Scheduling;

namespace Notifications.Tests;

public class QuietHoursPolicyTests
{
    private static readonly TimeZoneInfo Warsaw = TimeZones.Resolve("Europe/Warsaw");
    private static readonly TimeZoneInfo Tokyo = TimeZones.Resolve("Asia/Tokyo");
    private static readonly TimeZoneInfo NewYork = TimeZones.Resolve("America/New_York");

    private static QuietHoursPolicy Policy(string start = "22:00", string end = "08:00", bool enabled = true) =>
        new(new QuietHoursOptions { Start = TimeOnly.Parse(start), End = TimeOnly.Parse(end), Enabled = enabled });

    [Fact]
    public void Late_evening_in_Warsaw_is_moved_to_8am_next_day()
    {
        // 2026-11-26 23:30 CET (+01:00)
        var instant = DateTimeOffset.Parse("2026-11-26T22:30:00Z");

        var result = Policy().NextAllowed(instant, Warsaw);

        Assert.Equal(DateTimeOffset.Parse("2026-11-27T07:00:00Z"), result); // 08:00 CET
    }

    [Fact]
    public void Early_morning_is_moved_to_8am_same_day()
    {
        // 2026-11-27 05:15 CET
        var instant = DateTimeOffset.Parse("2026-11-27T04:15:00Z");

        var result = Policy().NextAllowed(instant, Warsaw);

        Assert.Equal(DateTimeOffset.Parse("2026-11-27T07:00:00Z"), result);
    }

    [Theory]
    [InlineData("2026-11-27T11:00:00Z")] // 12:00 CET
    [InlineData("2026-11-27T07:00:00Z")] // exactly 08:00 CET - end of window is allowed
    [InlineData("2026-11-27T20:59:59Z")] // 21:59:59 CET
    public void Daytime_is_not_changed(string utc)
    {
        var instant = DateTimeOffset.Parse(utc);

        Assert.Equal(instant, Policy().NextAllowed(instant, Warsaw));
    }

    [Fact]
    public void Same_instant_depends_on_recipient_time_zone()
    {
        // 13:00Z = 22:00 in Tokyo (night) but 08:00 in New York (day).
        var instant = DateTimeOffset.Parse("2026-11-26T13:00:00Z");
        var policy = Policy();

        Assert.True(policy.IsQuiet(instant, Tokyo));
        Assert.Equal(DateTimeOffset.Parse("2026-11-26T23:00:00Z"), policy.NextAllowed(instant, Tokyo)); // 08:00 JST

        Assert.False(policy.IsQuiet(instant, NewYork));
        Assert.Equal(instant, policy.NextAllowed(instant, NewYork));
    }

    [Fact]
    public void Window_not_crossing_midnight_is_supported()
    {
        var policy = Policy("13:00", "15:00");
        var instant = DateTimeOffset.Parse("2026-11-27T13:00:00Z"); // 14:00 CET

        Assert.Equal(DateTimeOffset.Parse("2026-11-27T14:00:00Z"), policy.NextAllowed(instant, Warsaw)); // 15:00 CET
        Assert.False(policy.IsQuiet(new TimeOnly(12, 59)));
        Assert.False(policy.IsQuiet(new TimeOnly(15, 0)));
    }

    [Fact]
    public void End_of_window_inside_DST_gap_moves_to_first_valid_time()
    {
        // Warsaw, 2026-03-29: clocks jump 02:00 CET -> 03:00 CEST, so 02:30 local does not exist.
        var policy = Policy("01:00", "02:30");
        var instant = DateTimeOffset.Parse("2026-03-29T00:30:00Z"); // 01:30 CET (quiet)

        var result = policy.NextAllowed(instant, Warsaw);

        Assert.Equal(DateTimeOffset.Parse("2026-03-29T01:00:00Z"), result); // 03:00 CEST
    }

    [Fact]
    public void Quiet_hours_across_DST_change_use_the_new_offset()
    {
        // Night 2026-03-28 -> 03-29 (DST starts): 23:00 CET -> next allowed 08:00 CEST (+02:00).
        var instant = DateTimeOffset.Parse("2026-03-28T22:00:00Z");

        var result = Policy().NextAllowed(instant, Warsaw);

        Assert.Equal(DateTimeOffset.Parse("2026-03-29T06:00:00Z"), result);
    }

    [Fact]
    public void Disabled_policy_never_changes_time()
    {
        var instant = DateTimeOffset.Parse("2026-11-26T23:30:00Z");

        Assert.Equal(instant, Policy(enabled: false).NextAllowed(instant, Warsaw));
    }
}
