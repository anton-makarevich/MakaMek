namespace Sanet.MakaMek.Presentation.Models.Assets;

/// <summary>
/// The damage effects of one unit resolved against a package's mask palette: mask ids to erase and
/// mask ids to darken with their clamped intensity.
/// </summary>
public sealed class UnitDamageMaskState
{
    /// <summary>Nothing to render: the unit is pristine or the palette has no mapped locations.</summary>
    public static UnitDamageMaskState None { get; } = new([], new Dictionary<int, double>());

    public UnitDamageMaskState(
        IReadOnlyList<int> hiddenPartIds,
        IReadOnlyDictionary<int, double> damageByPartId)
    {
        HiddenPartIds = hiddenPartIds;
        DamageByPartId = damageByPartId;
    }

    /// <summary>Mask ids of destroyed arms and legs, ascending.</summary>
    public IReadOnlyList<int> HiddenPartIds { get; }

    /// <summary>Mask ids of surviving damaged locations and destroyed heads/torsos, with intensity in 0..1.</summary>
    public IReadOnlyDictionary<int, double> DamageByPartId { get; }

    public bool HasHiddenParts => HiddenPartIds.Count > 0;

    public bool HasDamage => DamageByPartId.Count > 0;

    public bool HasEffects => HasHiddenParts || HasDamage;
}
