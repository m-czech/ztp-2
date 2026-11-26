namespace Notifications.Core.Scheduling;

public class QuietHoursOptions
{
    public const string SectionName = "QuietHours";

    public bool Enabled { get; set; } = true;

    /// <summary>Local time at which the night (no deliveries) starts, e.g. 22:00.</summary>
    public TimeOnly Start { get; set; } = new(22, 0);

    /// <summary>Local time at which deliveries are allowed again, e.g. 08:00.</summary>
    public TimeOnly End { get; set; } = new(8, 0);
}

/// <summary>
/// Keeps simulated deliveries out of the recipient's local night hours.
/// The window may cross midnight (22:00-08:00) or not (e.g. 13:00-15:00).
/// </summary>
public class QuietHoursPolicy(QuietHoursOptions options)
{
    public QuietHoursOptions Options { get; } = options;

    public bool IsQuiet(TimeOnly localTime)
    {
        if (!Options.Enabled || Options.Start == Options.End) return false;

        return Options.Start < Options.End
            ? localTime >= Options.Start && localTime < Options.End
            : localTime >= Options.Start || localTime < Options.End;
    }

    public bool IsQuiet(DateTimeOffset instant, TimeZoneInfo tz) =>
        IsQuiet(TimeOnly.FromDateTime(TimeZones.ToLocal(instant, tz).DateTime));

    /// <summary>
    /// Returns <paramref name="instant"/> when it falls outside quiet hours, otherwise the first moment
    /// (in UTC) when the recipient's local quiet hours end.
    /// </summary>
    public DateTimeOffset NextAllowed(DateTimeOffset instant, TimeZoneInfo tz)
    {
        var local = TimeZones.ToLocal(instant, tz).DateTime;
        var time = TimeOnly.FromDateTime(local);
        if (!IsQuiet(time)) return instant.ToUniversalTime();

        var date = DateOnly.FromDateTime(local);
        // Window crossing midnight and we are in its evening part -> quiet hours end tomorrow.
        if (Options.Start > Options.End && time >= Options.Start)
            date = date.AddDays(1);

        var result = TimeZones.FromLocal(date.ToDateTime(Options.End), tz);
        return result < instant ? instant.ToUniversalTime() : result;
    }
}
