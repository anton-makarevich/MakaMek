namespace Sanet.MakaMek.Presentation.Models.Presentation;

/// <summary>
/// How a presentation animation relates to the command stream.
/// </summary>
public enum PresentationAnimationKind
{
    /// <summary>
    /// Plays alongside the phase and does not delay anything: damage smoke, idle effects, and other
    /// ambient motion may run while the game advances.
    /// </summary>
    Ambient,

    /// <summary>
    /// Must finish before the turn, phase, active player or game result can advance on screen.
    /// Movement and weapon fire belong here.
    /// </summary>
    Blocking
}
