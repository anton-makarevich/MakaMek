using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Microsoft.Extensions.Logging;
using Sanet.MakaMek.Assets.Models.Units;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Services;
using Sanet.MakaMek.Services.Models.UnitPreviews;

namespace Sanet.MakaMek.Avalonia.Services;

/// <summary>
/// Image service that retrieves images from the UnitCachingService instead of Avalonia's asset system
/// This supports loading images from MMUX packages
/// </summary>
public class CachedImageService : IImageService<Bitmap>
{
    private readonly IUnitCachingService _unitCachingService;
    private readonly ILogger<CachedImageService> _logger;

    public CachedImageService(IUnitCachingService unitCachingService, ILogger<CachedImageService> logger)
    {
        _unitCachingService = unitCachingService;
        _logger = logger;
    }

    /// <summary>
    /// Gets an image for the specified asset type and name
    /// </summary>
    /// <param name="assetType">Type of asset (e.g., "units/mechs")</param>
    /// <param name="assetName">Name of the asset (unit model)</param>
    /// <returns>Bitmap if found, null otherwise</returns>
    public async Task<Bitmap?> GetImage(string assetType, string assetName)
    {
        // For unit images, we use the asset name as the model identifier
        if (assetType.Equals("units/mechs", StringComparison.OrdinalIgnoreCase))
        {
            return  await LoadUnitImage(assetName);
        }

        // For non-unit assets, return null (could be extended to support other asset types)
        return null;
    }

    /// <summary>
    /// Gets the optional card/tile preview for a unit. A missing, unreadable or corrupt preview returns
    /// <c>null</c> so the caller keeps using the static <c>unit.png</c>.
    /// </summary>
    /// <param name="assetName">The unit model identifier</param>
    /// <returns>Preview bitmap and metadata, or null when no preview is available</returns>
    public async Task<UnitPreview<Bitmap>?> GetUnitPreview(string assetName)
    {
        try
        {
            var preview = await _unitCachingService.GetUnitPreview(assetName);
            if (preview == null) return null;

            using var stream = new MemoryStream(preview.Image);
            var bitmap = new Bitmap(stream);
            return new UnitPreview<Bitmap>(bitmap, ToMetadata(preview.Sheet, bitmap));
        }
        catch (Exception ex)
        {
            // A broken preview must never take the unit down: log it and let the caller use unit.png.
            _logger.LogError(ex, "Error loading preview for unit '{Model}'", assetName);
            return null;
        }
    }

    /// <summary>
    /// Maps the package metadata onto canvas pixels, falling back to the whole image when the JSON was
    /// missing or unusable.
    /// </summary>
    private static UnitPreviewMetadata ToMetadata(UnitPreviewSheet? sheet, Bitmap image)
    {
        if (sheet is { IsValid: true } valid)
        {
            var canvas = valid.Canvas!;
            var rect = valid.UnitRect!;
            return new UnitPreviewMetadata(
                canvas.Width,
                canvas.Height,
                rect.X,
                rect.Y,
                rect.Width,
                rect.Height,
                valid.Pivot?.X ?? canvas.Width / 2.0,
                valid.Pivot?.Y ?? rect.Y + rect.Height);
        }

        return UnitPreviewMetadata.FullCanvas(image.PixelSize.Width, image.PixelSize.Height);
    }

    /// <summary>
    /// Gets the optional standalone prone image for a unit. A missing or corrupt image returns
    /// <c>null</c>, so the caller keeps the static <c>unit.png</c> and the downed marker.
    /// </summary>
    /// <param name="assetName">The unit model identifier</param>
    /// <returns>Prone bitmap, or null when the package has no usable prone image</returns>
    public async Task<Bitmap?> GetUnitProneImage(string assetName)
    {
        try
        {
            var imageBytes = await _unitCachingService.GetUnitProneImage(assetName);
            if (imageBytes == null) return null;

            using var stream = new MemoryStream(imageBytes);
            return new Bitmap(stream);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error loading prone image for unit '{Model}'", assetName);
            return null;
        }
    }

    /// <summary>
    /// Loads a unit image from the caching service and converts it to a Bitmap
    /// </summary>
    /// <param name="model">The unit model identifier</param>
    /// <returns>Bitmap if found, null otherwise</returns>
    private async Task<Bitmap?> LoadUnitImage(string model)
    {
        try
        {
            var imageBytes = await _unitCachingService.GetUnitImage(model);
            if (imageBytes == null) return null;

            using var stream = new MemoryStream(imageBytes);
            return new Bitmap(stream);
        }
        catch (Exception ex)
        {
            // Log error but return null to gracefully handle missing images
            _logger.LogError(ex, "Error loading image for unit '{Model}'", model);
            return null;
        }
    }

    /// <summary>
    /// Non-generic interface implementation
    /// </summary>
    /// <param name="assetType">Type of asset</param>
    /// <param name="assetName">Name of the asset</param>
    /// <returns>Image object (Bitmap) if found, null otherwise</returns>
    async Task<object?> IImageService.GetImage(string assetType, string assetName)
    {
        return await GetImage(assetType, assetName);
    }
}
