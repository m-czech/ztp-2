namespace Notifications.Core.Scheduling;

public class QuietHoursOptions
{
    public const string SectionName = "QuietHours";

    public bool Enabled { get; set; } = true;

    public TimeOnly Start { get; set; } = new(22, 0);

    public TimeOnly End { get; set; } = new(8, 0);
}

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

    public DateTimeOffset NextAllowed(DateTimeOffset instant, TimeZoneInfo tz)
    {
        var local = TimeZones.ToLocal(instant, tz).DateTime;
        var time = TimeOnly.FromDateTime(local);
        if (!IsQuiet(time)) return instant.ToUniversalTime();

        var date = DateOnly.FromDateTime(local);
        if (Options.Start > Options.End && time >= Options.Start)
            date = date.AddDays(1);

        var result = TimeZones.FromLocal(date.ToDateTime(Options.End), tz);
        return result < instant ? instant.ToUniversalTime() : result;
    }
}
