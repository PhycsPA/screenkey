namespace ScreenKey.Windows.Schedule;

public static class ScheduleBounds
{
    public static readonly ScheduleTime GoalBedMin = ScheduleTime.FromClock(19, 0);
    public static readonly ScheduleTime GoalBedMax = ScheduleTime.FromClock(0, 0, nextDay: true); // midnight = 24:00
    public static readonly ScheduleTime GoalWakeMin = ScheduleTime.FromClock(2, 0);
    public static readonly ScheduleTime GoalWakeMax = ScheduleTime.FromClock(10, 0);

    public static readonly ScheduleTime CurrentBedMin = ScheduleTime.FromClock(19, 0);
    public static readonly ScheduleTime CurrentBedMax = ScheduleTime.FromClock(1, 0, nextDay: true); // 1:00 AM
    public static readonly ScheduleTime CurrentWakeMin = ScheduleTime.FromClock(10, 0);
    public static readonly ScheduleTime CurrentWakeMax = ScheduleTime.FromClock(14, 0);

    public const int MinSleepMinutes = 5 * 60;
    public const int MaxSleepMinutes = 12 * 60;

    public const int AutoMinutesPerWeek = 75;
    public const int AutoMinWeeks = 2;
    public const int AutoMaxWeeks = 8;

    public const int ManualMinWeeks = 1;
    public const int ManualMaxWeeks = 12;
    public const int ManualMinDays = 7;
    public const int ManualMaxDays = 84;
}
