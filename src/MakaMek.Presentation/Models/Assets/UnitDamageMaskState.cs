namespace Sanet.MakaMek.Presentation.Models.Assets;

/// <summary>
/// The damage effects of one unit resolved against a package's mask palette: mask ids to darken to
/// black and mask ids to tint with a damage overlay and their clamped intensity.
/// </summary>
public sealed class UnitDamageMaskState
{
    /// <summary>Nothing to render: the unit is pristine or the palette has no mapped locations.</summary>
    public static UnitDamageMaskState None { get; } = new([], new Dictionary<int, double>());

    public UnitDamageMaskState(
        IReadOnlyList<int> blackenedPartIds,
        IReadOnlyDictionary<int, double> damageByPartId)
    {
        BlackenedPartIds = blackenedPartIds;
        DamageByPartId = damageByPartId;
    }

    /// <summary>Mask ids of destroyed arms and legs, ascending.</summary>
    public IReadOnlyList<int> BlackenedPartIds { get; }

    /// <summary>Mask ids of surviving damaged locations and destroyed heads/torsos, with intensity in 0..1.</summary>
    public IReadOnlyDictionary<int, double> DamageByPartId { get; }

    public bool HasBlackenedParts => BlackenedPartIds.Count > 0;

    public bool HasDamage => DamageByPartId.Count > 0;

    public bool HasEffects => HasBlackenedParts || HasDamage;
}
