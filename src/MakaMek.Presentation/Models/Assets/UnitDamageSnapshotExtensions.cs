using Sanet.MakaMek.Core.Models.Units;

namespace Sanet.MakaMek.Presentation.Models.Assets;

/// <summary>
/// Resolves a captured damage snapshot against a package's mask palette. Surviving locations are
/// darkened by lost visible-side armor and structure; destroyed limbs are hidden; destroyed heads
/// and torsos stay visible at maximum darkening.
/// </summary>
public static class UnitDamageSnapshotExtensions
{
    extension(UnitDamageSnapshot snapshot)
    {
        /// <summary>
        /// Resolves the mask effects for one view of a unit.
        /// </summary>
        /// <param name="palette">Shared package palette mapping part names to mask ids.</param>
        /// <param name="view">Render view; rear uses torso rear armor, front uses front armor.</param>
        public UnitDamageMaskState Resolve(
            IReadOnlyDictionary<string, int> palette,
            UnitDamageView view)
        {
            if (snapshot.Parts.Count == 0 || palette.Count == 0)
            {
                return UnitDamageMaskState.None;
            }

            var hidden = new List<int>();
            var damage = new Dictionary<int, double>();

            foreach (var part in snapshot.Parts)
            {
                if (!palette.TryGetPartId(part.Location, out var id))
                {
                    continue;
                }

                AddPartEffects(part, id, view, hidden, damage);
            }

            if (hidden.Count == 0 && damage.Count == 0)
            {
                return UnitDamageMaskState.None;
            }

            hidden.Sort();
            return new UnitDamageMaskState(hidden, damage);
        }
    }

    private static void AddPartEffects(
        UnitPartDamage part,
        int id,
        UnitDamageView view,
        List<int> hidden,
        Dictionary<int, double> damage)
    {
        if (part.IsDestroyed)
        {
            if (part.Location.IsArm() || part.Location.IsLeg())
            {
                hidden.Add(id);
            }
            else
            {
                damage[id] = 1.0;
            }

            return;
        }

        var intensity = ResolveIntensity(part, view);
        if (intensity > 0)
        {
            damage[id] = intensity;
        }
    }

    private static double ResolveIntensity(UnitPartDamage part, UnitDamageView view)
    {
        var useRearArmor = view == UnitDamageView.Rear && part.Location.IsTorso();
        var currentArmor = useRearArmor ? part.CurrentRearArmor : part.CurrentArmor;
        var maxArmor = useRearArmor ? part.MaxRearArmor : part.MaxArmor;
        var maxTotal = maxArmor + part.MaxStructure;
        if (maxTotal <= 0)
        {
            return 0;
        }

        var lostArmor = Math.Max(0, maxArmor - currentArmor);
        var lostStructure = Math.Max(0, part.MaxStructure - part.CurrentStructure);
        return Math.Clamp((lostArmor + lostStructure) / (double)maxTotal, 0d, 1d);
    }
}
