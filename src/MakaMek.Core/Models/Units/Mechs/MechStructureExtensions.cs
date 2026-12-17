using Sanet.MakaMek.Core.Models.Units.Components.Internal;

namespace Sanet.MakaMek.Core.Models.Units.Mechs;

/// <summary>
/// The 'Mech structural rules: which destroyed parts destroy the mech, which arms it blows off,
/// where damage transfers to, and whether it is immobile. Exposed as behavior on <see cref="Mech"/>.
/// </summary>
internal static class MechStructureExtensions
{
    extension(Mech mech)
    {
        public bool IsPilotLost => mech.Pilot?.IsDead == true;

        public bool IsHeadDestroyed =>
            mech.Parts.TryGetValue(PartLocation.Head, out var head) && head.IsDestroyed;

        /// <summary>
        /// A mech can fire only while its sensors are available (they are unavailable after two
        /// critical hits).
        /// </summary>
        public bool AreSensorsAvailable =>
            mech.GetAllComponents<Sensors>().FirstOrDefault()?.IsAvailable == true;

        public bool IsCenterTorsoDestroyed =>
            mech.Parts.TryGetValue(PartLocation.CenterTorso, out var centerTorso) && centerTorso.IsDestroyed;

        /// <summary>
        /// Side torso destruction blows off the corresponding arm.
        /// </summary>
        public void BlowOffArmOnTorsoDestruction(PartLocation torsoLocation, PartLocation armLocation)
        {
            if (mech.Parts.TryGetValue(torsoLocation, out var torso)
                && torso.CurrentStructure <= 0
                && mech.Parts.TryGetValue(armLocation, out var arm)
                && !arm.IsBlownOff)
            {
                arm.BlowOff();
            }
        }

        /// <summary>
        /// Determines if the mech is immobile based on the rules:
        /// </summary>
        public bool IsMechImmobile
        {
            get
            {
                // A mech is immobile if it's shutdown
                if (mech.IsShutdown)
                    return true;

                // A mech with an unconscious or dead pilot is immobile
                if (mech.Pilot == null || mech.Pilot.IsConscious == false || mech.IsPilotLost)
                    return true;

                // A mech with both legs and both arms destroyed/blown off is immobile
                var destroyedLegs = mech.Parts.Values.OfType<Leg>().Count(leg => leg.IsDestroyed);
                if (destroyedLegs < 2) return false;
                var destroyedArms = mech.Parts.Values.OfType<Arm>().Count(arm => arm.IsDestroyed);
                if (destroyedArms >= 2)
                    return true;

                return false;
            }
        }
    }
}
