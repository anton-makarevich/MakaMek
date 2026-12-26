using Sanet.MakaMek.Assets.Models.Units;
using Sanet.MakaMek.Assets.ResourceProviders;
using Sanet.MakaMek.Core.Data.Units;

namespace Sanet.MakaMek.Assets.Services;

public interface IUnitCachingService : IProgressReporting
{
    /// <summary>
    /// Gets unit data by model name
    /// </summary>
    /// <param name="model">The unit model identifier</param>
    /// <returns>Unit data if found, null otherwise</returns>
    Task<UnitData?> GetUnitData(string model);

    /// <summary>
    /// Gets unit image by model name
    /// </summary>
    /// <param name="model">The unit model identifier</param>
    /// <returns>Image bytes if found, null otherwise</returns>
    Task<byte[]?> GetUnitImage(string model);

    /// <summary>
    /// Gets the optional standalone prone image for a unit model. It is a still token, not a
    /// sprite-atlas row, and is used while a 'Mech is prone.
    /// </summary>
    /// <param name="model">The unit model identifier</param>
    /// <returns>PNG bytes if the package ships <c>unit-prone.png</c>, null otherwise</returns>
    Task<byte[]?> GetUnitProneImage(string model);

    /// <summary>
    /// Gets the optional sprite atlas for a unit model. Only MMUX v2 packages with a valid
    /// <c>unit-sprites.png</c>/<c>unit-sprites.json</c> pair have one.
    /// </summary>
    /// <param name="model">The unit model identifier</param>
    /// <returns>Atlas bytes and metadata if present, null otherwise</returns>
    Task<UnitAnimationData?> GetUnitAnimation(string model);

    /// <summary>
    /// Gets the optional destroyed-part mask atlas for a unit model. Only MMUX v2 packages with a valid
    /// <c>unit-parts.png</c>/<c>unit-parts.json</c> pair have one; it is independent from the sprite pair.
    /// </summary>
    /// <param name="model">The unit model identifier</param>
    /// <returns>Mask atlas bytes and metadata if present, null otherwise</returns>
    Task<UnitPartMaskData?> GetUnitPartMasks(string model);

    /// <summary>
    /// Gets the optional destroyed-part mask for the front preview still. Only MMUX v2 packages with a
    /// valid <c>unit-preview-parts.png</c>/<c>unit-preview-parts.json</c> pair have one; it is independent
    /// from the preview and top-down mask pairs.
    /// </summary>
    /// <param name="model">The unit model identifier</param>
    /// <returns>Mask atlas bytes and metadata if present, null otherwise</returns>
    Task<UnitPartMaskData?> GetUnitPreviewPartMasks(string model);

    /// <summary>
    /// Gets the optional destroyed-part mask for the prone still. Only MMUX v2 packages with a valid
    /// <c>unit-prone-parts.png</c>/<c>unit-prone-parts.json</c> pair have one; it is independent from the
    /// prone and top-down mask pairs.
    /// </summary>
    /// <param name="model">The unit model identifier</param>
    /// <returns>Mask atlas bytes and metadata if present, null otherwise</returns>
    Task<UnitPartMaskData?> GetUnitPronePartMasks(string model);

    /// <summary>
    /// Gets the optional UI preview for a unit model. Packages without <c>unit-preview.png</c> return
    /// <c>null</c>; a preview whose <c>unit-preview.json</c> is missing, unusable or does not match the
    /// PNG's size is returned with a <c>null</c> sheet so the caller can use the full canvas.
    /// </summary>
    /// <param name="model">The unit model identifier</param>
    /// <returns>Preview bytes and metadata if present, null otherwise</returns>
    Task<UnitPreviewData?> GetUnitPreview(string model);

    /// <summary>
    /// Gets all available unit models
    /// </summary>
    /// <returns>Collection of unit model identifiers</returns>
    Task<IEnumerable<string>> GetAvailableModels();

    /// <summary>
    /// Gets all cached unit data
    /// </summary>
    /// <returns>Collection of all unit data</returns>
    Task<IEnumerable<UnitData>> GetAllUnits();

    /// <summary>
    /// Gets the number of cached units that were loaded from the provider with the given id.
    /// A model overwritten by a provider lower in the list is attributed to the overwriting provider.
    /// </summary>
    /// <param name="providerId">The provider id to count units for</param>
    Task<int> GetCachedCount(string providerId);

    /// <summary>
    /// Clears all cached data (useful for testing or reloading)
    /// </summary>
    Task ClearCache();

    /// <summary>
    /// Replaces the set of providers the cache loads from and forces a lazy re-initialization.
    /// Existing in-memory caches are cleared so the next access loads from the new provider set.
    /// </summary>
    /// <param name="providers">The new ordered provider list</param>
    Task SetProviders(IEnumerable<IResourceStreamProvider> providers);

    /// <summary>
    /// Clears all cached data and re-runs initialization from the current provider set.
    /// This is used by the Settings reload flow to refresh assets after providers change.
    /// </summary>
    Task ReloadProviders();
}
