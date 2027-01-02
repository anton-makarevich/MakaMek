using Sanet.MakaMek.Services;

namespace Sanet.MakaMek.Presentation.Models.Assets;

/// <summary>
/// Resolved visual damage for one mask view: destroyed limbs to blacken, surviving locations with
/// their darkening intensities, and an exact value-type key for caching composed overlays.
/// </summary>
public sealed class UnitDamageMaskState
{
    /// <summary>Nothing to render: the unit is pristine or the palette has no mapped locations.</summary>
    public static UnitDamageMaskState None { get; } = new(default, [], new Dictionary<int, double>());

    public UnitDamageMaskState(
        UnitDamageMaskKey key,
        IReadOnlyList<int> blackenedPartIds,
        IReadOnlyDictionary<int, double> damageByPartId)
    {
        Key = key;
        BlackenedPartIds = blackenedPartIds;
        DamageByPartId = damageByPartId;
    }

    /// <summary>Exact visible damage state for overlay caching.</summary>
    public UnitDamageMaskKey Key { get; }

    /// <summary>Mask ids of destroyed arms and legs, ascending.</summary>
    public IReadOnlyList<int> BlackenedPartIds { get; }

    /// <summary>Mask ids of surviving damaged locations and destroyed heads/torsos, with intensity in 0..1.</summary>
    public IReadOnlyDictionary<int, double> DamageByPartId { get; }

    public bool HasBlackenedParts => BlackenedPartIds.Count > 0;

    public bool HasDamage => DamageByPartId.Count > 0;

    public bool HasEffects => HasBlackenedParts || HasDamage;
}
