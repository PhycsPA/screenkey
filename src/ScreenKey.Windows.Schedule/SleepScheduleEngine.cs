namespace ScreenKey.Windows.Schedule;

public static class SleepScheduleEngine
{
    public static int SuggestAutomaticWeeks(ScheduleTime currentBed, ScheduleTime goalBed, ScheduleTime currentWake, ScheduleTime goalWake)
    {
        var bedGap = goalBed.ScheduleMinutes - currentBed.ScheduleMinutes;
        var wakeGap = goalWake.ScheduleMinutes - currentWake.ScheduleMinutes;
        var maxGap = Math.Max(Math.Abs(bedGap), Math.Abs(wakeGap));
        return ClampWeeks(CeilDiv(maxGap, ScheduleBounds.AutoMinutesPerWeek), ScheduleBounds.AutoMinWeeks, ScheduleBounds.AutoMaxWeeks);
    }

    public static TransitionPlan Compute(SleepScheduleInput input)
    {
        ValidatePair("Goal", input.GoalBedtime, input.GoalWake, ScheduleBounds.GoalBedMin, ScheduleBounds.GoalBedMax, ScheduleBounds.GoalWakeMin, ScheduleBounds.GoalWakeMax);
        ValidatePair("Current", input.CurrentBedtime, input.CurrentWake, ScheduleBounds.CurrentBedMin, ScheduleBounds.CurrentBedMax, ScheduleBounds.CurrentWakeMin, ScheduleBounds.CurrentWakeMax);

        var bedGap = input.GoalBedtime.ScheduleMinutes - input.CurrentBedtime.ScheduleMinutes;
        var wakeGap = input.GoalWake.ScheduleMinutes - input.CurrentWake.ScheduleMinutes;
        var maxGap = Math.Max(Math.Abs(bedGap), Math.Abs(wakeGap));
        var suggestedAutoWeeks = ClampWeeks(CeilDiv(maxGap, ScheduleBounds.AutoMinutesPerWeek), ScheduleBounds.AutoMinWeeks, ScheduleBounds.AutoMaxWeeks);

        int totalDays;
        int weeks;
        if (input.DurationMode == DurationMode.Manual)
        {
            if (input.ManualDays is int days)
            {
                if (days < ScheduleBounds.ManualMinDays || days > ScheduleBounds.ManualMaxDays)
                    throw new ArgumentOutOfRangeException(nameof(input.ManualDays), $"Manual days must be {ScheduleBounds.ManualMinDays}–{ScheduleBounds.ManualMaxDays}.");
                totalDays = days;
                weeks = Math.Max(1, (int)Math.Ceiling(days / 7.0));
            }
            else if (input.ManualWeeks is int mw)
            {
                if (mw < ScheduleBounds.ManualMinWeeks || mw > ScheduleBounds.ManualMaxWeeks)
                    throw new ArgumentOutOfRangeException(nameof(input.ManualWeeks), $"Manual weeks must be {ScheduleBounds.ManualMinWeeks}–{ScheduleBounds.ManualMaxWeeks}.");
                weeks = mw;
                totalDays = weeks * 7;
            }
            else
            {
                throw new ArgumentException("Manual duration mode requires ManualWeeks or ManualDays.");
            }
        }
        else
        {
            weeks = suggestedAutoWeeks;
            totalDays = weeks * 7;
        }

        var preview = new List<DailyLockPoint>(totalDays + 1);
        for (var d = 0; d <= totalDays; d++)
        {
            var (bed, wake) = LockTimesForDay(input.CurrentBedtime, input.GoalBedtime, input.CurrentWake, input.GoalWake, d, totalDays);
            preview.Add(new DailyLockPoint
            {
                Date = input.TransitionStart.AddDays(d),
                DayIndex = d,
                LockBedtime = bed,
                LockWake = wake
            });
        }

        return new TransitionPlan
        {
            DurationMode = input.DurationMode,
            Weeks = weeks,
            TotalDays = totalDays,
            BedGapMinutes = bedGap,
            WakeGapMinutes = wakeGap,
            MaxGapMinutes = maxGap,
            SuggestedAutoWeeks = suggestedAutoWeeks,
            CurrentBedtime = input.CurrentBedtime,
            CurrentWake = input.CurrentWake,
            GoalBedtime = input.GoalBedtime,
            GoalWake = input.GoalWake,
            TransitionStart = input.TransitionStart,
            Preview = preview
        };
    }

    public static (ScheduleTime LockBed, ScheduleTime LockWake) GetDailyLock(TransitionPlan plan, DateOnly date)
    {
        var d = date.DayNumber - plan.TransitionStart.DayNumber;
        if (d < 0) d = 0;
        if (d > plan.TotalDays) d = plan.TotalDays;
        return LockTimesForDay(plan.CurrentBedtime, plan.GoalBedtime, plan.CurrentWake, plan.GoalWake, d, plan.TotalDays);
    }

    public static double EaseOutQuadratic(double t)
    {
        t = Math.Clamp(t, 0, 1);
        var u = 1 - t;
        return 1 - u * u;
    }

    public static ScheduleTime LerpTime(ScheduleTime from, ScheduleTime to, double t)
    {
        t = Math.Clamp(t, 0, 1);
        var value = from.ScheduleMinutes + (to.ScheduleMinutes - from.ScheduleMinutes) * t;
        return ScheduleTime.RoundToNearestFive(new ScheduleTime((int)Math.Round(value)));
    }

    private static (ScheduleTime Bed, ScheduleTime Wake) LockTimesForDay(
        ScheduleTime currentBed, ScheduleTime goalBed,
        ScheduleTime currentWake, ScheduleTime goalWake,
        int dayIndex, int totalDays)
    {
        if (totalDays <= 0)
            return (ScheduleTime.RoundToNearestFive(goalBed), ScheduleTime.RoundToNearestFive(goalWake));

        var t = dayIndex / (double)totalDays;
        var e = EaseOutQuadratic(t);
        return (LerpTime(currentBed, goalBed, e), LerpTime(currentWake, goalWake, e));
    }

    private static void ValidatePair(
        string label,
        ScheduleTime bed, ScheduleTime wake,
        ScheduleTime bedMin, ScheduleTime bedMax,
        ScheduleTime wakeMin, ScheduleTime wakeMax)
    {
        if (bed.ScheduleMinutes < bedMin.ScheduleMinutes || bed.ScheduleMinutes > bedMax.ScheduleMinutes)
            throw new ArgumentOutOfRangeException(nameof(bed), $"{label} bedtime out of range ({bedMin.ToDisplayString()}–{FormatBound(bedMax)}).");
        if (wake.ScheduleMinutes < wakeMin.ScheduleMinutes || wake.ScheduleMinutes > wakeMax.ScheduleMinutes)
            throw new ArgumentOutOfRangeException(nameof(wake), $"{label} wake out of range ({wakeMin.ToDisplayString()}–{wakeMax.ToDisplayString()}).");

        var sleep = wake.ScheduleMinutes - bed.ScheduleMinutes;
        if (sleep < 0) sleep += ScheduleTime.MinutesPerDay;
        // When bed is next-day flagged (e.g. 25:00) and wake is same calendar morning, wake minutes are wall-clock.
        if (bed.IsNextDay && !wake.IsNextDay)
            sleep = wake.ScheduleMinutes + ScheduleTime.MinutesPerDay - bed.ScheduleMinutes;

        if (sleep < ScheduleBounds.MinSleepMinutes || sleep > ScheduleBounds.MaxSleepMinutes)
            throw new ArgumentOutOfRangeException(nameof(wake), $"{label} sleep window must be 5–12 hours (got {sleep / 60.0:0.##} h).");
    }

    private static string FormatBound(ScheduleTime t) =>
        t.ScheduleMinutes == ScheduleTime.MinutesPerDay ? "00:00 (midnight)" : t.ToDisplayString();

    private static int CeilDiv(int a, int b) => (a + b - 1) / b;

    private static int ClampWeeks(int weeks, int min, int max) => Math.Clamp(weeks, min, max);
}
