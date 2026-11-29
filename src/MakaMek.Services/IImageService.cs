namespace Sanet.MakaMek.Services;

/// <summary>
/// Service for loading and caching images
/// </summary>
public interface IImageService
{
    /// <summary>
    /// Gets an image for the specified asset type and name
    /// </summary>
    /// <param name="assetType">Type of asset (e.g., "terrain", "unit")</param>
    /// <param name="assetName">Name of the asset (e.g., "clear", "woods")</param>
    /// <returns>Image object (platform specific)</returns>
    Task<object?> GetImage(string assetType, string assetName);

    /// <summary>
    /// Gets the optional UI preview for a unit model. Services that do not expose previews return
    /// <c>null</c>, and callers fall back to <see cref="GetImage"/>.
    /// </summary>
    /// <param name="assetName">Unit model identifier</param>
    /// <returns>Preview image and metadata, or <c>null</c> when the unit has no preview</returns>
    Task<UnitPreview?> GetUnitPreview(string assetName) => Task.FromResult<UnitPreview?>(null);
}

public interface IImageService<T> : IImageService
{
    new Task<T?> GetImage(string assetType, string assetName);

    /// <summary>
    /// Gets the typed UI preview for a unit model, or <c>null</c> when the unit has no preview.
    /// </summary>
    /// <param name="assetName">Unit model identifier</param>
    new Task<UnitPreview<T>?> GetUnitPreview(string assetName) =>
        Task.FromResult<UnitPreview<T>?>(null);
}
