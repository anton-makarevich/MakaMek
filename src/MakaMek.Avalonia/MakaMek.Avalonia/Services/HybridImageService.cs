using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Microsoft.Extensions.Logging;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Services;
using Sanet.MakaMek.Services.Avalonia;
using Sanet.MakaMek.Services.Models.UnitPreviews;

namespace Sanet.MakaMek.Avalonia.Services;

/// <summary>
/// Hybrid image service that routes requests to appropriate underlying services based on asset type
/// - Terrain images: routed to TerrainCachingService (MMTX packages)
/// - Unit images: routed to CachedImageService (MMUX packages)
/// - Other assets: routed to AvaloniaAssetImageService (Avalonia assets)
/// </summary>
public class HybridImageService : IImageService<Bitmap>
{
    private readonly AvaloniaAssetImageService _avaloniaAssetImageService;
    private readonly CachedImageService _cachedImageService;
    private readonly ITerrainAssetService? _terrainAssetService;
    private readonly ILogger<HybridImageService> _logger;
    private string _terrainThemeId;

    public HybridImageService(
        AvaloniaAssetImageService avaloniaAssetImageService,
        CachedImageService cachedImageService,
        ILogger<HybridImageService> logger,
        ITerrainAssetService? terrainAssetService = null,
        string? terrainThemeId = "classic")
    {
        _avaloniaAssetImageService = avaloniaAssetImageService;
        _cachedImageService = cachedImageService;
        _logger = logger;
        _terrainAssetService = terrainAssetService;
        _terrainThemeId = terrainThemeId ?? "classic";
    }

    /// <summary>
    /// Sets the terrain theme to use for terrain image lookups
    /// </summary>
    /// <param name="themeId">The theme ID (e.g., "classic")</param>
    public void SetTerrainTheme(string themeId)
    {
        _terrainThemeId = themeId;
    }

    /// <summary>
    /// Gets an image for the specified asset type and name, routing to the appropriate service
    /// </summary>
    /// <param name="assetType">Type of asset (e.g., "terrain", "units/mechs")</param>
    /// <param name="assetName">Name of the asset</param>
    /// <returns>Bitmap if found, null otherwise</returns>
    public async Task<Bitmap?> GetImage(string assetType, string assetName)
    {
        // Route unit images to cached service (MMUX packages)
        if (assetType.Equals("units/mechs", StringComparison.OrdinalIgnoreCase))
        {
            return await _cachedImageService.GetImage(assetType, assetName);
        }

        // Route terrain images to terrain asset service (MMTX packages)
        if (assetType.StartsWith("terrains/", StringComparison.OrdinalIgnoreCase))
        {
            return await GetTerrainImage(assetType, assetName);
        }

        // Route all other asset types to Avalonia asset service
        return await _avaloniaAssetImageService.GetImage(assetType, assetName);
    }

    /// <summary>
    /// Gets the optional card/tile preview for a unit from the MMUX-backed cache.
    /// </summary>
    /// <param name="assetName">The unit model identifier</param>
    /// <returns>Preview bitmap and metadata, or null when no preview is available</returns>
    public Task<UnitPreview<Bitmap>?> GetUnitPreview(string assetName)
    {
        return _cachedImageService.GetUnitPreview(assetName);
    }

    /// <summary>
    /// Gets the optional destroyed-part mask for the front preview of a unit from the MMUX-backed cache.
    /// </summary>
    /// <param name="assetName">The unit model identifier</param>
    /// <returns>Mask bitmap and shared palette, or null when no usable mask is available</returns>
    public Task<UnitPartMask<Bitmap>?> GetUnitPreviewPartMasks(string assetName)
    {
        return _cachedImageService.GetUnitPreviewPartMasks(assetName);
    }

    /// <summary>
    /// Gets the optional standalone prone image for a unit from the MMUX-backed cache.
    /// </summary>
    /// <param name="assetName">The unit model identifier</param>
    /// <returns>Prone bitmap, or null when no prone image is available</returns>
    public Task<Bitmap?> GetUnitProneImage(string assetName)
    {
        return _cachedImageService.GetUnitProneImage(assetName);
    }

    private async Task<Bitmap?> GetTerrainImage(string assetType, string assetName)
    {
        if (_terrainAssetService == null)
        {
            // Fallback to Avalonia assets if terrain service not available
            return await _avaloniaAssetImageService.GetImage(assetType, assetName);
        }

        // Parse asset type: terrains/base, terrains/overlays, terrains/edges
        var subType = assetType["terrains/".Length..];
        
        try
        {
            byte[]? imageBytes = null;
            
            switch (subType.ToLowerInvariant())
            {
                case "base":
                    imageBytes = await _terrainAssetService.GetBaseBiomeImage(_terrainThemeId);
                    break;
                case "overlays":
                    imageBytes = await _terrainAssetService.GetTerrainOverlayImage(_terrainThemeId, assetName);
                    break;
                // edges require direction - handled separately via GetEdgeImage
            }
            
            if (imageBytes == null)
            {
                // Fallback to Avalonia assets
                return await _avaloniaAssetImageService.GetImage(assetType, assetName);
            }
            
            using var stream = new MemoryStream(imageBytes);
            return new Bitmap(stream);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error loading terrain image '{AssetName}'", assetName);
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
