using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;

namespace Sanet.MakaMek.Presentation.Models.Assets;

/// <summary>
/// Chooses the still visual of an idle unit. Pure presentation logic, so the platform control only
/// applies the result.
/// </summary>
/// <remarks>
/// A prone 'Mech is face down in the rules, so a package may ship a standalone <c>unit-prone.png</c>
/// rendered from the accepted rear view. That image is authoritative when present; a package without
/// it keeps the static <c>unit.png</c> and the downed marker. Only 'Mechs can be prone.
/// </remarks>
public static class UnitStaticVisualResolver
{
    /// <summary>
    /// True when the prone image should replace the static image: the unit is a prone, living 'Mech
    /// and the package actually ships <c>unit-prone.png</c>.
    /// </summary>
    public static bool ShouldUseProneImage(IUnit unit, bool hasProneImage) =>
        hasProneImage && unit is Mech { IsProne: true, IsDestroyed: false };
}
