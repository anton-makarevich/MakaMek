namespace Sanet.MakaMek.Presentation.Models.Settings;

/// <summary>
/// User-controlled movement playback preferences: whether unit movement is animated at all and how
/// long one move takes. The values are persisted by the settings service and applied by the battle
/// map, so a change takes effect on the next move without a restart.
/// </summary>
public readonly record struct UnitAnimationSettings(bool IsEnabled, int DurationSeconds)
{
    public const int MinDurationSeconds = 1;
    public const int MaxDurationSeconds = 5;
    public const int DefaultDurationSeconds = 3;

    /// <summary>Animations are off until the user opts in; three seconds is the default length.</summary>
    public static UnitAnimationSettings Default { get; } = new(false, DefaultDurationSeconds);

    /// <summary>Playback length as a clock value, derived from the slider value.</summary>
    public TimeSpan Duration => TimeSpan.FromSeconds(DurationSeconds);

    /// <summary>Clamps persisted values into the range the settings slider offers.</summary>
    public UnitAnimationSettings Normalize() =>
        this with
        {
            DurationSeconds = Math.Clamp(DurationSeconds, MinDurationSeconds, MaxDurationSeconds)
        };
}
