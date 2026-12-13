using ScreenKey.Windows.Schedule;

namespace ScreenKey.Windows.Core.Policy;

public sealed class LockPolicy
{
    public bool SetupComplete { get; set; }
    /// <summary>Calendar day setup finished; lock does not engage before that day's 22:00.</summary>
    public DateOnly? SetupCompletedOn { get; set; }
    public string TimeZoneId { get; set; } = TimeZoneInfo.Local.Id;

    /// <summary>Planning-only schedule fields (do not drive the 22:00 lock).</summary>
    public int GoalBedtimeMinutes { get; set; } = ScheduleTime.FromClock(22, 0).ScheduleMinutes;
    public int GoalWakeMinutes { get; set; } = ScheduleTime.FromClock(7, 0).ScheduleMinutes;
    public int CurrentBedtimeMinutes { get; set; } = ScheduleTime.FromClock(22, 0).ScheduleMinutes;
    public int CurrentWakeMinutes { get; set; } = ScheduleTime.FromClock(10, 0).ScheduleMinutes;

    public DurationMode DurationMode { get; set; } = DurationMode.Automatic;
    public int? ManualWeeks { get; set; }
    public int? ManualDays { get; set; }
    public DateOnly TransitionStart { get; set; } = DateOnly.FromDateTime(DateTime.Today);

    public string? KeyholderDiscordId { get; set; } = "481833544885207042";
    public string? KeyholderDisplayName { get; set; } = "Philos";

    /// <summary>Shared ScreenKey.Account API. Placeholder until Fly/Render deploy.</summary>
    public string AccountApiUrl { get; set; } = "https://screenkey-account.fly.dev";
    public string? AccountId { get; set; }
    public string? AccountToken { get; set; }
    public string? AccountLinkCode { get; set; }
    public string? UnlockCodeHash { get; set; }
    public string? UnlockCodeSalt { get; set; }

    /// <summary>Lock session date for which the user already entered a valid code (survives reboot).</summary>
    public DateOnly? UnlockedForLockDate { get; set; }

    /// <summary>UTC expiry of a one-shot uninstall/service-stop authorization after code verify.</summary>
    public DateTimeOffset? UninstallAuthorizedUntilUtc { get; set; }

    public string RelayBaseUrl { get; set; } = "http://127.0.0.1:5088";
    public string? RelayApiKey { get; set; }

    public HardeningFlags Hardening { get; set; } = new();
}

public sealed class HardeningFlags
{
    public bool BitLockerRecommendedAck { get; set; }
    public bool BitLockerRecoveryEscrowed { get; set; }
    public bool UefiPasswordEscrowed { get; set; }
    public bool UsbBootDisabledAck { get; set; }
    public bool BcdHardeningApplied { get; set; }
    public bool ServiceProtectedAck { get; set; }
    public bool UninstallProtectionAck { get; set; }
}
