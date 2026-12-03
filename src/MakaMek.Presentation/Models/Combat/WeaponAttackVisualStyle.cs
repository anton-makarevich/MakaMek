namespace Sanet.MakaMek.Presentation.Models.Combat;

/// <summary>
/// The presentation tokens for one weapon family: the colour resource the UI resolves, the effect
/// weight and the bounded time the effect may hold the phase animation gate.
/// </summary>
/// <param name="Kind">Visual family the style belongs to.</param>
/// <param name="ColorResourceKey">
/// Brush resource key in the Avalonia resource dictionary. Keeping a key instead of a colour keeps
/// the presentation layer free of platform types while the UI still reads its palette from resources.
/// </param>
/// <param name="Thickness">Effect weight in unscaled map pixels.</param>
/// <param name="Duration">Playback length with normal motion enabled.</param>
/// <param name="ReducedDuration">Shorter playback length when reduced motion is requested.</param>
public sealed record WeaponAttackVisualStyle(
    WeaponAttackVisualKind Kind,
    string ColorResourceKey,
    double Thickness,
    TimeSpan Duration,
    TimeSpan ReducedDuration);
