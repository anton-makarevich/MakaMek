namespace Sanet.MakaMek.Services;

/// <summary>
/// Provides unit sprite animation frames for the board. The sprite set itself is platform specific
/// (see <see cref="IUnitSpriteService{TSpriteSet}"/>), so presentation code only holds this
/// non-generic contract and hands it to the platform layer.
/// </summary>
public interface IUnitSpriteService
{
    /// <summary>
    /// Drops every decoded sprite set so atlases are re-read from the providers on next use.
    /// </summary>
    void ClearCache();
}

public interface IUnitSpriteService<TSpriteSet> : IUnitSpriteService
{
    /// <summary>
    /// Gets the decoded sprite set for a model, or <c>null</c> when the package has no (valid)
    /// animation or destroyed-part mask data. Results, including "no visuals", are cached per model.
    /// </summary>
    Task<TSpriteSet?> GetSpriteSet(string model);

    /// <summary>
    /// Gets the sprite set with the damage overlay for one exact visible damage state. The overlay
    /// includes both destroyed limbs and progressive damage of surviving locations; one variant is
    /// cached per <paramref name="damageKey"/> and model. The returned set keeps the pristine art and
    /// adds the blackening overlays. A package without a usable mask atlas, an empty
    /// <paramref name="damageKey"/>, or empty effect collections returns the pristine set.
    /// </summary>
    /// <param name="model">Unit model identifier.</param>
    /// <param name="damageKey">Exact value-type damage key from the presentation resolver.</param>
    /// <param name="blackenedPartIds">Mask palette ids to darken to black.</param>
    /// <param name="damageByPartId">Mask palette ids of surviving damaged locations with intensity in 0..1.</param>
    TSpriteSet? GetMaskedSpriteSet(
        string model,
        UnitDamageMaskKey damageKey,
        IReadOnlyCollection<int> blackenedPartIds,
        IReadOnlyDictionary<int, double> damageByPartId);

    /// <summary>
    /// Releases a masked sprite set previously returned by <see cref="GetMaskedSpriteSet"/>. Owners
    /// hold a lease until they replace the set or are disposed; cached overlays are disposed only
    /// once no owner references them.
    /// </summary>
    /// <param name="spriteSet">Set returned by <see cref="GetMaskedSpriteSet"/>; pristine or null values are ignored.</param>
    void ReleaseMaskedSpriteSet(TSpriteSet? spriteSet);
}
