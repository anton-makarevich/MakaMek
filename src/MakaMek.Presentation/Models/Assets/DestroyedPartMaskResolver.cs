using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Services;

namespace Sanet.MakaMek.Presentation.Models.Assets;

/// <summary>
/// Maps the unit's live part state onto a package's mask palette. Pure presentation logic: it reads
/// the core part state and returns the blackened ids, progressive darkening intensities and cache key
/// the platform layer uses to compose overlays.
/// </summary>
public static class DestroyedPartMaskResolver
{
    private const int LocationSlotCount = UnitDamageMaskKey.LocationSlotCount;

    private static readonly PartLocation[] MappedLocations = Enum.GetValues<PartLocation>();

    /// <summary>
    /// True when any part of the unit is damaged, destroyed or not pristine, so callers can skip
    /// loading mask assets for a pristine unit.
    /// </summary>
    public static bool HasDamage(IUnit unit)
    {
        var parts = unit.Parts;
        if (parts is null || parts.Count == 0)
        {
            return false;
        }

        foreach (var part in parts.Values)
        {
            if (part.IsDestroyed || !part.IsPristine)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Resolves the visual damage effects for one view directly from the live unit state.
    /// Surviving locations are darkened by lost visible-side armor and structure; destroyed limbs
    /// become fully black; destroyed heads and torsos stay visible at maximum darkening.
    /// </summary>
    /// <param name="unit">Unit whose part state is authoritative.</param>
    /// <param name="palette">Mask palette from <c>unit-parts.json</c> (part name → id).</param>
    /// <param name="view">Render view; rear uses torso rear armor, front uses front armor.</param>
    public static UnitDamageMaskState ResolveDamage(
        IUnit unit,
        IReadOnlyDictionary<string, int> palette,
        UnitDamageView view)
    {
        var parts = unit.Parts;
        if (parts is null || parts.Count == 0 || palette.Count == 0)
        {
            return UnitDamageMaskState.None;
        }

        var blackened = new List<int>();
        var damage = new Dictionary<int, double>();
        Span<double> damageByLocation = stackalloc double[LocationSlotCount];
        var blackenedLocations = 0;

        foreach (var location in MappedLocations)
        {
            if (parts.TryGetValue(location, out var part) &&
                palette.TryGetPartId(location, out var id))
            {
                AddPartEffects(location, part, id, view, blackened, damage, damageByLocation,
                    ref blackenedLocations);
            }
        }

        if (blackened.Count == 0 && damage.Count == 0)
        {
            return UnitDamageMaskState.None;
        }

        blackened.Sort();
        return new UnitDamageMaskState(
            new UnitDamageMaskKey(blackenedLocations, damageByLocation),
            blackened,
            damage);
    }

    private static void AddPartEffects(
        PartLocation location,
        UnitPart part,
        int id,
        UnitDamageView view,
        List<int> blackened,
        Dictionary<int, double> damage,
        Span<double> damageByLocation,
        ref int blackenedLocations)
    {
        if (part.IsDestroyed)
        {
            if (part.Location.IsArm() || part.Location.IsLeg())
            {
                blackened.Add(id);
                blackenedLocations |= 1 << (int)location;
            }
            else
            {
                damage[id] = 1.0;
                damageByLocation[(int)location] = 1.0;
            }

            return;
        }

        var intensity = ResolveIntensity(part, view);
        if (intensity > 0)
        {
            damage[id] = intensity;
            damageByLocation[(int)location] = intensity;
        }
    }

    private static double ResolveIntensity(UnitPart part, UnitDamageView view)
    {
        var currentArmor = part.CurrentArmor;
        var maxArmor = part.MaxArmor;
        if (view == UnitDamageView.Rear && part.Location.IsTorso() && part is Torso torso)
        {
            currentArmor = torso.CurrentRearArmor;
            maxArmor = torso.MaxRearArmor;
        }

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
