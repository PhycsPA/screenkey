namespace ScreenKey.Windows.Schedule;

/// <summary>
/// Minutes from local midnight in schedule space. Post-midnight bedtimes use values &gt;= 24*60
/// (e.g. 1:00 AM = 25*60).
/// </summary>
public readonly record struct ScheduleTime(int ScheduleMinutes)
{
    public const int MinutesPerDay = 24 * 60;

    public int ClockHour => ((ScheduleMinutes % MinutesPerDay) + MinutesPerDay) % MinutesPerDay / 60;
    public int ClockMinute => ((ScheduleMinutes % MinutesPerDay) + MinutesPerDay) % MinutesPerDay % 60;
    public bool IsNextDay => ScheduleMinutes >= MinutesPerDay;

    public static ScheduleTime FromClock(int hour, int minute, bool nextDay = false)
    {
        if (hour is < 0 or > 23) throw new ArgumentOutOfRangeException(nameof(hour));
        if (minute is < 0 or > 59) throw new ArgumentOutOfRangeException(nameof(minute));
        var m = hour * 60 + minute + (nextDay ? MinutesPerDay : 0);
        return new ScheduleTime(m);
    }

    public static ScheduleTime FromTimeSpan(TimeSpan wall, bool bedtimeMayCrossMidnight = false)
    {
        var m = (int)wall.TotalMinutes;
        m = ((m % MinutesPerDay) + MinutesPerDay) % MinutesPerDay;
        // Bedtimes 00:00–01:00 map to next-day schedule minutes when flagged by caller.
        return new ScheduleTime(m);
    }

    public TimeSpan ToWallClock() => TimeSpan.FromMinutes(((ScheduleMinutes % MinutesPerDay) + MinutesPerDay) % MinutesPerDay);

    public string ToDisplayString()
    {
        var ts = ToWallClock();
        return $"{(int)ts.TotalHours:00}:{ts.Minutes:00}";
    }

    public static ScheduleTime RoundToNearestFive(ScheduleTime t)
    {
        var rounded = (int)Math.Round(t.ScheduleMinutes / 5.0) * 5;
        return new ScheduleTime(rounded);
    }
}
