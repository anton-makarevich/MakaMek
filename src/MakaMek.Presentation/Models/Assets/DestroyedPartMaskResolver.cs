using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;

namespace Sanet.MakaMek.Presentation.Models.Assets;

/// <summary>
/// Maps the unit's live part state onto a package's mask palette. Pure presentation logic: it reads
/// the core part state and returns data the platform layer can use to erase or darken pixels.
/// </summary>
/// <remarks>
/// Only arms and legs are erasable. Torsos are optional tint/smoke ids (erasing a torso would remove the
/// body), and a head loss destroys the unit, which keeps the whole-unit cross and the intact art.
/// Side-torso destruction already makes the arm report <see cref="UnitPart.IsDestroyed"/> through
/// <see cref="UnitPart.DamageTransferPart"/>, so it needs no special case here.
/// </remarks>
public static class DestroyedPartMaskResolver
{
    private static readonly PartLocation[] ErasableParts =
    [
        PartLocation.LeftArm,
        PartLocation.RightArm,
        PartLocation.LeftLeg,
        PartLocation.RightLeg
    ];

    private static readonly PartLocation[] MappedLocations = Enum.GetValues<PartLocation>();

    /// <summary>
    /// Resolves the hidden part ids and cache signature for a unit against a mask palette.
    /// </summary>
    /// <param name="unit">Unit whose part state is authoritative.</param>
    /// <param name="palette">Mask palette from <c>unit-parts.json</c> (part name → id).</param>
    public static DestroyedPartMaskState Resolve(
        IUnit unit,
        IReadOnlyDictionary<string, int> palette)
    {
        if (palette.Count == 0)
        {
            return DestroyedPartMaskState.None;
        }

        var signature = 0;
        var hidden = new List<int>(ErasableParts.Length);
        for (var index = 0; index < ErasableParts.Length; index++)
        {
            var location = ErasableParts[index];
            if (!palette.TryGetPartId(location, out var id))
            {
                continue;
            }

            if (IsDestroyed(unit, location))
            {
                hidden.Add(id);
                signature |= 1 << index;
            }
        }

        return hidden.Count == 0
            ? DestroyedPartMaskState.None
            : new DestroyedPartMaskState(signature, hidden);
    }

    /// <summary>
    /// The damage signature alone, allocation-free for the per-frame poll. It matches the signature
    /// <see cref="Resolve"/> returns, so a control can edge-detect a destruction before building ids.
    /// </summary>
    public static int GetSignature(IUnit unit, IReadOnlyDictionary<string, int> palette)
    {
        if (palette.Count == 0)
        {
            return 0;
        }

        var signature = 0;
        for (var index = 0; index < ErasableParts.Length; index++)
        {
            var location = ErasableParts[index];
            if (palette.TryGetPartId(location, out _) && IsDestroyed(unit, location))
            {
                signature |= 1 << index;
            }
        }

        return signature;
    }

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
    /// Surviving locations are darkened by lost visible-side armor and structure; destroyed limbs are
    /// hidden; destroyed heads and torsos stay visible at maximum darkening.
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

        var hidden = new List<int>();
        var damage = new Dictionary<int, double>();

        foreach (var location in MappedLocations)
        {
            if (!parts.TryGetValue(location, out var part) ||
                !palette.TryGetPartId(location, out var id))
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

    private static void AddPartEffects(
        UnitPart part,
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

    private static bool IsDestroyed(IUnit unit, PartLocation location) =>
        unit.Parts.TryGetValue(location, out var part) && part.IsDestroyed;
}
