using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;

namespace Sanet.MakaMek.Presentation.Models.Assets;

/// <summary>
/// Static-visual policy for a unit, expressed on the unit it describes.
/// </summary>
public static class UnitStaticVisualExtensions
{
    extension(IUnit unit)
    {
        /// <summary>
        /// True when the unit must keep a still visual instead of playing Walk/Run sprite frames: a
        /// living prone 'Mech and any destroyed unit.
        /// </summary>
        public bool ShouldKeepAuthoritativeStill() =>
            unit.IsDestroyed || unit is Mech { IsProne: true };
    }
}
