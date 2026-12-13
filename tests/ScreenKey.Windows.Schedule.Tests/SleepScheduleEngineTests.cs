using ScreenKey.Windows.Schedule;

namespace ScreenKey.Windows.Schedule.Tests;

public class SleepScheduleEngineTests
{
    [Fact]
    public void Automatic_duration_matches_plan_example()
    {
        // Current 1:00 AM / 11:00 AM → Goal 11:00 PM / 7:00 AM → maxGap 240 → 4 weeks
        var input = new SleepScheduleInput
        {
            CurrentBedtime = ScheduleTime.FromClock(1, 0, nextDay: true),
            CurrentWake = ScheduleTime.FromClock(11, 0),
            GoalBedtime = ScheduleTime.FromClock(23, 0),
            GoalWake = ScheduleTime.FromClock(7, 0),
            TransitionStart = new DateOnly(2026, 1, 1),
            DurationMode = DurationMode.Automatic
        };

        var plan = SleepScheduleEngine.Compute(input);
        Assert.Equal(4, plan.Weeks);
        Assert.Equal(28, plan.TotalDays);
        Assert.Equal(DurationMode.Automatic, plan.DurationMode);
        Assert.Equal(240, plan.MaxGapMinutes);

        var (bed0, wake0) = SleepScheduleEngine.GetDailyLock(plan, new DateOnly(2026, 1, 1));
        Assert.Equal(input.CurrentBedtime.ScheduleMinutes, bed0.ScheduleMinutes);
        Assert.Equal(input.CurrentWake.ScheduleMinutes, wake0.ScheduleMinutes);

        var (bedEnd, wakeEnd) = SleepScheduleEngine.GetDailyLock(plan, new DateOnly(2026, 1, 29));
        Assert.Equal(input.GoalBedtime.ScheduleMinutes, bedEnd.ScheduleMinutes);
        Assert.Equal(input.GoalWake.ScheduleMinutes, wakeEnd.ScheduleMinutes);
    }

    [Fact]
    public void Manual_weeks_overrides_automatic_suggestion()
    {
        var input = new SleepScheduleInput
        {
            CurrentBedtime = ScheduleTime.FromClock(1, 0, nextDay: true),
            CurrentWake = ScheduleTime.FromClock(11, 0),
            GoalBedtime = ScheduleTime.FromClock(23, 0),
            GoalWake = ScheduleTime.FromClock(7, 0),
            TransitionStart = new DateOnly(2026, 1, 1),
            DurationMode = DurationMode.Manual,
            ManualWeeks = 6
        };

        var plan = SleepScheduleEngine.Compute(input);
        Assert.Equal(6, plan.Weeks);
        Assert.Equal(42, plan.TotalDays);
        Assert.Equal(4, plan.SuggestedAutoWeeks);
        Assert.Equal(DurationMode.Manual, plan.DurationMode);
    }

    [Fact]
    public void Manual_days_feeds_same_ease_out_curve()
    {
        var input = new SleepScheduleInput
        {
            CurrentBedtime = ScheduleTime.FromClock(0, 0, nextDay: true),
            CurrentWake = ScheduleTime.FromClock(10, 0),
            GoalBedtime = ScheduleTime.FromClock(22, 0),
            GoalWake = ScheduleTime.FromClock(8, 0),
            TransitionStart = new DateOnly(2026, 2, 1),
            DurationMode = DurationMode.Manual,
            ManualDays = 14
        };

        var plan = SleepScheduleEngine.Compute(input);
        Assert.Equal(14, plan.TotalDays);

        // Midpoint t=0.5 → easeOut = 0.75 → closer to goal than linear
        var mid = plan.Preview[7];
        var linearBed = input.CurrentBedtime.ScheduleMinutes +
                        (input.GoalBedtime.ScheduleMinutes - input.CurrentBedtime.ScheduleMinutes) * 0.5;
        Assert.True(Math.Abs(mid.LockBedtime.ScheduleMinutes - input.GoalBedtime.ScheduleMinutes)
                    < Math.Abs(linearBed - input.GoalBedtime.ScheduleMinutes) + 5);
    }

    [Fact]
    public void EaseOut_is_front_loaded()
    {
        Assert.Equal(0, SleepScheduleEngine.EaseOutQuadratic(0), 5);
        Assert.Equal(1, SleepScheduleEngine.EaseOutQuadratic(1), 5);
        Assert.True(SleepScheduleEngine.EaseOutQuadratic(0.25) > 0.25);
        Assert.True(SleepScheduleEngine.EaseOutQuadratic(0.25) < SleepScheduleEngine.EaseOutQuadratic(0.5));
    }

    [Fact]
    public void Rejects_goal_bedtime_before_7pm()
    {
        var input = new SleepScheduleInput
        {
            CurrentBedtime = ScheduleTime.FromClock(23, 0),
            CurrentWake = ScheduleTime.FromClock(10, 0),
            GoalBedtime = ScheduleTime.FromClock(18, 0),
            GoalWake = ScheduleTime.FromClock(7, 0),
            TransitionStart = new DateOnly(2026, 1, 1)
        };
        Assert.ThrowsAny<ArgumentException>(() => SleepScheduleEngine.Compute(input));
    }
}
