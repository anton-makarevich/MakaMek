using Sanet.MakaMek.Core.Models.Units;

namespace Sanet.MakaMek.Presentation.Models.Assets;

/// <summary>
/// The destroyed-part state of one unit resolved against a package's mask palette: a stable
/// <see cref="Signature"/> for caching the masked atlas, plus the part ids the renderer must erase.
/// </summary>
public sealed class DestroyedPartMaskState : IEquatable<DestroyedPartMaskState>
{
    public DestroyedPartMaskState(int signature, IReadOnlyList<int> hiddenPartIds)
    {
        Signature = signature;
        HiddenPartIds = hiddenPartIds;
    }

    /// <summary>Bit per erasable part, stable for a palette and a damage state.</summary>
    public int Signature { get; }

    /// <summary>Mask ids of the destroyed limbs, ascending.</summary>
    public IReadOnlyList<int> HiddenPartIds { get; }

    /// <summary>Nothing to erase: the unit is undamaged or the package has no usable masks.</summary>
    public static DestroyedPartMaskState None { get; } = new(0, []);

    /// <summary>True when at least one limb must be hidden.</summary>
    public bool HasHiddenParts => HiddenPartIds.Count > 0;

    public bool Equals(DestroyedPartMaskState? other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is null || Signature != other.Signature ||
            HiddenPartIds.Count != other.HiddenPartIds.Count)
        {
            return false;
        }

        for (var index = 0; index < HiddenPartIds.Count; index++)
        {
            if (HiddenPartIds[index] != other.HiddenPartIds[index]) return false;
        }

        return true;
    }

    public override bool Equals(object? obj) => Equals(obj as DestroyedPartMaskState);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Signature);
        foreach (var id in HiddenPartIds)
        {
            hash.Add(id);
        }

        return hash.ToHashCode();
    }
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

    private static bool IsDestroyed(IUnit unit, PartLocation location) =>
        unit.Parts.TryGetValue(location, out var part) && part.IsDestroyed;
}
