namespace ScreenKey.Windows.Schedule;

public sealed class DailyLockPoint
{
    public required DateOnly Date { get; init; }
    public required int DayIndex { get; init; }
    public required ScheduleTime LockBedtime { get; init; }
    public required ScheduleTime LockWake { get; init; }
}

public sealed class TransitionPlan
{
    public required DurationMode DurationMode { get; init; }
    public required int Weeks { get; init; }
    public required int TotalDays { get; init; }
    public required int BedGapMinutes { get; init; }
    public required int WakeGapMinutes { get; init; }
    public required int MaxGapMinutes { get; init; }
    public required int SuggestedAutoWeeks { get; init; }
    public required ScheduleTime CurrentBedtime { get; init; }
    public required ScheduleTime CurrentWake { get; init; }
    public required ScheduleTime GoalBedtime { get; init; }
    public required ScheduleTime GoalWake { get; init; }
    public required DateOnly TransitionStart { get; init; }
    public required IReadOnlyList<DailyLockPoint> Preview { get; init; }

    public string SummaryText =>
        DurationMode == DurationMode.Automatic
            ? $"About {Weeks} weeks (automatic) · bigger changes early, smaller later"
            : $"About {Weeks} weeks (manual) · bigger changes early, smaller later";
}
