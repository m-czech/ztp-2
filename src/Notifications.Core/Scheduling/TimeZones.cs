using System.Globalization;

namespace Notifications.Core.Scheduling;

/// <summary>Time-zone helpers (IANA ids such as "Europe/Warsaw" work on Windows and Linux in .NET 8).</summary>
public static class TimeZones
{
    public static bool TryResolve(string? id, out TimeZoneInfo timeZone)
    {
        timeZone = TimeZoneInfo.Utc;
        if (string.IsNullOrWhiteSpace(id)) return false;
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(id.Trim(), out var tz)) return false;
        timeZone = tz;
        return true;
    }

    public static TimeZoneInfo Resolve(string id) =>
        TryResolve(id, out var tz) ? tz : throw new ArgumentException($"Unknown time zone '{id}'.", nameof(id));

    /// <summary>
    /// Converts a local wall-clock time in <paramref name="tz"/> to an absolute instant (UTC).
    /// A non-existent local time (DST "spring forward" gap) is moved forward to the first valid minute;
    /// an ambiguous local time (DST "fall back") resolves to the earlier instant.
    /// </summary>
    public static DateTimeOffset FromLocal(DateTime localWallClock, TimeZoneInfo tz)
    {
        var local = DateTime.SpecifyKind(localWallClock, DateTimeKind.Unspecified);

        var guard = 0;
        while (tz.IsInvalidTime(local) && guard++ < 24 * 60)
            local = local.AddMinutes(1);

        var offset = tz.IsAmbiguousTime(local)
            ? tz.GetAmbiguousTimeOffsets(local).Max()
            : tz.GetUtcOffset(local);

        return new DateTimeOffset(local, offset).ToUniversalTime();
    }

    public static DateTimeOffset ToLocal(DateTimeOffset instant, TimeZoneInfo tz) =>
        TimeZoneInfo.ConvertTime(instant, tz);

    /// <summary>
    /// Parses a requested send time. A value WITHOUT an offset (e.g. "2026-12-01T09:30:00") is interpreted
    /// as the recipient's local time in <paramref name="tz"/>; a value WITH an offset or "Z" is taken as-is.
    /// </summary>
    public static bool TryParseScheduledAt(string? input, TimeZoneInfo tz, out DateTimeOffset utc)
    {
        utc = default;
        if (string.IsNullOrWhiteSpace(input)) return false;

        if (!DateTime.TryParse(input, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed))
            return false;

        if (parsed.Kind == DateTimeKind.Unspecified)
        {
            utc = FromLocal(parsed, tz);
            return true;
        }

        if (!DateTimeOffset.TryParse(input, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var withOffset))
            return false;
        utc = withOffset.ToUniversalTime();
        return true;
    }
}
