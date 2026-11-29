using Sanet.MakaMek.Core.Models.Units;

namespace Sanet.MakaMek.Presentation.Models.Assets;

/// <summary>
/// The destroyed-part state of one unit resolved against a package's mask palette: a stable
/// <see cref="Signature"/> for caching the masked atlas, plus the part ids the renderer must erase.
/// </summary>
/// <param name="Signature">Bit per erasable part, stable for a palette and a damage state.</param>
/// <param name="HiddenPartIds">Mask ids of the destroyed limbs, ascending.</param>
public sealed record DestroyedPartMaskState(int Signature, IReadOnlyList<int> HiddenPartIds)
{
    /// <summary>Nothing to erase: the unit is undamaged or the package has no usable masks.</summary>
    public static DestroyedPartMaskState None { get; } = new(0, []);

    /// <summary>True when at least one limb must be hidden.</summary>
    public bool HasHiddenParts => HiddenPartIds.Count > 0;
}

/// <summary>
/// Maps the unit's destroyed limbs onto a package's mask palette. Pure presentation logic: it reads
/// the core part state and returns data the platform layer can use to erase pixels.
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
            if (!TryGetId(palette, location, out var id))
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
            if (TryGetId(palette, location, out _) && IsDestroyed(unit, location))
            {
                signature |= 1 << index;
            }
        }

        return signature;
    }

    private static bool IsDestroyed(IUnit unit, PartLocation location) =>
        unit.Parts.TryGetValue(location, out var part) && part.IsDestroyed;

    private static bool TryGetId(
        IReadOnlyDictionary<string, int> palette,
        PartLocation location,
        out int id)
    {
        foreach (var (name, value) in palette)
        {
            if (name.Equals(location.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                id = value;
                return true;
            }
        }

        id = 0;
        return false;
    }
}
