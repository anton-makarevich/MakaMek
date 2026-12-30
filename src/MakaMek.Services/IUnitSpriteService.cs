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
    /// Gets the sprite set with the damage overlay for destroyed limbs. One overlay atlas is cached
    /// per damage <paramref name="signature"/>; the returned set keeps the pristine art and adds the
    /// blackening overlays. A set without a mask atlas is returned unchanged and a <c>0</c>
    /// signature returns the pristine set.
    /// </summary>
    /// <param name="model">Unit model identifier.</param>
    /// <param name="signature">Stable damage signature from the presentation resolver.</param>
    /// <param name="blackenedPartIds">Mask palette ids to darken to black.</param>
    TSpriteSet? GetMaskedSpriteSet(
        string model,
        int signature,
        IReadOnlyCollection<int> blackenedPartIds);
}
