using Sanet.MakaMek.Services.Models.UnitPreviews;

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
}

public interface IImageService<T> : IImageService
{
    new Task<T?> GetImage(string assetType, string assetName);

    /// <summary>
    /// Gets the optional UI preview for a unit model, or <c>null</c> when the unit has no preview.
    /// </summary>
    /// <param name="assetName">Unit model identifier</param>
    Task<UnitPreview<T>?> GetUnitPreview(string assetName) =>
        Task.FromResult<UnitPreview<T>?>(null);

    /// <summary>
    /// Gets the optional destroyed-part mask for the front preview of a unit, or <c>null</c> when
    /// the package has no mask or its geometry cannot be aligned with the preview image.
    /// </summary>
    /// <param name="assetName">Unit model identifier</param>
    Task<UnitPartMask<T>?> GetUnitPreviewPartMasks(string assetName) =>
        Task.FromResult<UnitPartMask<T>?>(null);

    /// <summary>
    /// Gets the optional standalone prone image for a unit model, or <c>null</c> when the package has no
    /// <c>unit-prone.png</c>. It is a still token drawn like <c>unit.png</c>, not an atlas row.
    /// </summary>
    /// <param name="assetName">Unit model identifier</param>
    Task<T?> GetUnitProneImage(string assetName) =>
        Task.FromResult<T?>(default);
}
