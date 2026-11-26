using Notifications.Core.Scheduling;

namespace Notifications.Tests;

public class TimeZonesTests
{
    private static readonly TimeZoneInfo Warsaw = TimeZones.Resolve("Europe/Warsaw");

    [Theory]
    [InlineData("Europe/Warsaw")]
    [InlineData("America/New_York")]
    [InlineData("Asia/Tokyo")]
    [InlineData("UTC")]
    public void Resolves_IANA_ids(string id) => Assert.True(TimeZones.TryResolve(id, out _));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Mars/Olympus_Mons")]
    public void Rejects_unknown_ids(string? id) => Assert.False(TimeZones.TryResolve(id, out _));

    [Theory]
    [InlineData("2026-12-01T09:30:00", "2026-12-01T08:30:00Z")]       // local Warsaw time (CET)
    [InlineData("2026-07-01T09:30:00", "2026-07-01T07:30:00Z")]       // local Warsaw time (CEST)
    [InlineData("2026-12-01T09:30:00Z", "2026-12-01T09:30:00Z")]      // explicit UTC
    [InlineData("2026-12-01T09:30:00+05:00", "2026-12-01T04:30:00Z")] // explicit offset
    public void Parses_scheduled_time(string input, string expectedUtc)
    {
        Assert.True(TimeZones.TryParseScheduledAt(input, Warsaw, out var utc));
        Assert.Equal(DateTimeOffset.Parse(expectedUtc), utc);
        Assert.Equal(TimeSpan.Zero, utc.Offset);
    }

    [Theory]
    [InlineData("tomorrow morning")]
    [InlineData("2026-13-45T99:00:00")]
    public void Rejects_invalid_scheduled_time(string input) =>
        Assert.False(TimeZones.TryParseScheduledAt(input, Warsaw, out _));
}
