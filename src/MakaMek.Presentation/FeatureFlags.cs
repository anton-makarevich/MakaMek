namespace Sanet.MakaMek.Presentation;

/// <summary>
/// Temporary switches for features that are implemented but must stay off until their content ships.
/// </summary>
public static class FeatureFlags
{
    /// <summary>
    /// Enables movement playback, unit sprite animation and destroyed-part masks. It currently depends
    /// on MMUX v2 packages, which are not shipped yet, so with this off the board keeps moving units
    /// instantly and never publishes playback commands.
    /// </summary>
    /// <remarks>
    /// Off by default; set <c>MAKAMEK_UNIT_ANIMATION=1</c> in the environment to test a local v2 package
    /// (see <c>docs/architecture/asset-pipeline.md</c> §4.4).
    /// </remarks>
    public static bool IsUnitAnimationEnabled { get; set; } = ReadFromEnvironment();

    private static bool ReadFromEnvironment()
    {
        var value = Environment.GetEnvironmentVariable("MAKAMEK_UNIT_ANIMATION");
        return value is "1" || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
    }
}
