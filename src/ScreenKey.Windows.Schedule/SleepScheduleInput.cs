namespace ScreenKey.Windows.Schedule;

public sealed class SleepScheduleInput
{
    public required ScheduleTime GoalBedtime { get; init; }
    public required ScheduleTime GoalWake { get; init; }
    public required ScheduleTime CurrentBedtime { get; init; }
    public required ScheduleTime CurrentWake { get; init; }
    public required DateOnly TransitionStart { get; init; }
    public DurationMode DurationMode { get; init; } = DurationMode.Automatic;

    /// <summary>Used when <see cref="DurationMode"/> is Manual. Prefer weeks; days override if set.</summary>
    public int? ManualWeeks { get; init; }

    /// <summary>Optional explicit day count for Manual mode (7–84). Wins over ManualWeeks when set.</summary>
    public int? ManualDays { get; init; }
}
