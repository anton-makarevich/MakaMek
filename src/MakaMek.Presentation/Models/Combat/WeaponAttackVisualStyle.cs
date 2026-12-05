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
/// <param name="Duration">
/// Playback length with normal motion enabled; for a missile salvo it is the longest flight and for
/// a ballistic weapon the maximum playback, while the shot distance decides the actual flight; for
/// a flamer it is the emission window, while the last flame outlives it.
/// </param>
/// <param name="ReducedDuration">Shorter playback length when reduced motion is requested.</param>
/// <param name="BallisticSpeed">
/// Pixels per millisecond a ballistic round travels; zero for other families.
/// </param>
/// <param name="BallisticMinFlight">
/// Shortest flight of a ballistic round in milliseconds, so a point-blank shot still reads as a
/// travelling round; zero for other families.
/// </param>
/// <param name="IsBurst">Whether a ballistic weapon draws a sustained stream of rounds instead of one.</param>
/// <param name="MissileSpeed">
/// Pixels per millisecond a missile travels; zero for other families. A constant speed makes a
/// longer shot take longer instead of every salvo playing a fixed length.
/// </param>
/// <param name="MissileMinFlight">
/// Shortest missile flight in milliseconds, so a point-blank salvo still reads as travelling.
/// </param>
/// <param name="PpcSpeed">
/// Pixels per millisecond the PPC bolt travels; zero for other families. Like a missile, the bolt
/// flies in a straight line at a constant speed, so a longer shot takes longer.
/// </param>
/// <param name="PpcMinFlight">
/// Shortest PPC flight in milliseconds, so a point-blank bolt still reads as travelling.
/// </param>
public sealed record WeaponAttackVisualStyle(
    WeaponAttackVisualKind Kind,
    string ColorResourceKey,
    double Thickness,
    TimeSpan Duration,
    TimeSpan ReducedDuration,
    double BallisticSpeed = 0,
    double BallisticMinFlight = 0,
    bool IsBurst = false,
    double MissileSpeed = 0,
    double MissileMinFlight = 0,
    double PpcSpeed = 0,
    double PpcMinFlight = 0);
