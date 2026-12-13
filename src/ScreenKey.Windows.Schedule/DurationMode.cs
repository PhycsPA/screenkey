namespace ScreenKey.Windows.Schedule;

public enum DurationMode
{
    /// <summary>N derived from gap: weeks = clamp(ceil(maxGap/75), 2, 8).</summary>
    Automatic = 0,

    /// <summary>User sets weeks (1–12) or days (7–84); same ease-out curve uses that N.</summary>
    Manual = 1
}
