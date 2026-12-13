using ScreenKey.Windows.Core.Policy;
using ScreenKey.Windows.Schedule;

namespace ScreenKey.Windows.Core.Locking;

/// <summary>
/// After one-time setup, locks usage every day from 22:00 local until a valid unlock code.
/// Does not shut down the PC. Unlock lasts until the next 22:00.
/// </summary>
public sealed class LockStateMachine
{
    public const int LockHour = 22;
    public const int LockMinute = 0;

    private readonly PolicyStore _store;
    private LockState _state = LockState.Unlocked;
    /// <summary>Date (calendar day of the 22:00 that was bypassed) for which unlock is valid until next lock.</summary>
    private DateOnly? _unlockedForLockDate;

    public LockStateMachine(PolicyStore store) => _store = store;

    public LockState State => _state;

    public static int LockMinutesFromMidnight => LockHour * 60 + LockMinute;

    public static ScheduleTime FixedLockTime => ScheduleTime.FromClock(LockHour, LockMinute);

    /// <summary>Optional planning plan only — does not drive enforcement.</summary>
    public TransitionPlan? TryGetPlanningPlan(LockPolicy? policy = null)
    {
        policy ??= _store.Load();
        try
        {
            return SleepScheduleEngine.Compute(new SleepScheduleInput
            {
                GoalBedtime = new ScheduleTime(policy.GoalBedtimeMinutes),
                GoalWake = new ScheduleTime(policy.GoalWakeMinutes),
                CurrentBedtime = new ScheduleTime(policy.CurrentBedtimeMinutes),
                CurrentWake = new ScheduleTime(policy.CurrentWakeMinutes),
                TransitionStart = policy.TransitionStart,
                DurationMode = policy.DurationMode,
                ManualWeeks = policy.ManualWeeks,
                ManualDays = policy.ManualDays
            });
        }
        catch
        {
            return null;
        }
    }

    public DateOnly CurrentLockDate(DateTime localNow)
    {
        var lockMin = LockMinutesFromMidnight;
        var nowMin = localNow.Hour * 60 + localNow.Minute;
        var today = DateOnly.FromDateTime(localNow);
        // Before 22:00, the active lock session is yesterday's 22:00 → overnight.
        if (nowMin < lockMin)
            return today.AddDays(-1);
        return today;
    }

    public bool IsInLockWindow(DateTime localNow, LockPolicy policy)
    {
        if (policy.SetupCompletedOn is { } setupDay)
        {
            var firstLock = setupDay.ToDateTime(new TimeOnly(LockHour, LockMinute));
            if (localNow < firstLock)
                return false; // before the first 22:00 after setup
        }

        var lockDate = CurrentLockDate(localNow);
        if (_unlockedForLockDate == lockDate)
            return false;

        var lockStart = lockDate.ToDateTime(new TimeOnly(LockHour, LockMinute));
        return localNow >= lockStart;
    }

    public LockState Evaluate(DateTime localNow, LockPolicy? policy = null)
    {
        policy ??= _store.Load();
        if (!policy.SetupComplete || string.IsNullOrEmpty(policy.UnlockCodeHash))
        {
            _state = LockState.Unlocked;
            return _state;
        }

        if (IsInLockWindow(localNow, policy))
        {
            _state = LockState.Locked;
            return _state;
        }

        _state = LockState.Unlocked;
        return _state;
    }

    public void MarkUnlockedWithCode(DateTime localNow)
    {
        _unlockedForLockDate = CurrentLockDate(localNow);
        _state = LockState.Unlocked;
    }

    /// <summary>Persisted unlock marker so reboot mid-night after code still stays unlocked until next 22:00.</summary>
    public void LoadPersistedUnlock(LockPolicy policy)
    {
        if (policy.UnlockedForLockDate is { } d)
            _unlockedForLockDate = d;
    }

    public DateOnly? UnlockedForLockDate => _unlockedForLockDate;
}
