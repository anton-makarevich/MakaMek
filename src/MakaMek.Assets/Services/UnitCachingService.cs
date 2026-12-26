using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Sanet.MakaMek.Assets.Models.Logger;
using Sanet.MakaMek.Assets.Models.Units;
using Sanet.MakaMek.Assets.ResourceProviders;
using Sanet.MakaMek.Assets.Services.PackageReaders;
using Sanet.MakaMek.Core.Data.Units;

namespace Sanet.MakaMek.Assets.Services;

/// <summary>
/// Service for caching unit data and images loaded from various sources including MMUX packages
/// </summary>
public class UnitCachingService : PackageCacheCore<UnitCachingService.UnitCacheState>, IUnitCachingService
{
    private readonly ILogger<UnitCachingService> _logger;
    private readonly MmuxUnitPackageReader _packageReader;

    /// <summary>
    /// Snapshot of all cached unit data.
    /// </summary>
    public sealed class UnitCacheState : PackageCacheState
    {
        /// <summary>
        /// Serializes the commit of each parsed unit package (data + image) so a duplicate-model
        /// load replaces one complete package instead of an interleaved mixture from concurrent
        /// callers committing into this same state.
        /// </summary>
        public object SyncRoot { get; } = new();

        public ConcurrentDictionary<string, UnitData> UnitDataCache { get; } = new();
        public ConcurrentDictionary<string, byte[]> ImageCache { get; } = new();
        public ConcurrentDictionary<string, byte[]> ProneImageCache { get; } = new();
        public ConcurrentDictionary<string, UnitAnimationData> AnimationCache { get; } = new();
        public ConcurrentDictionary<string, UnitPartMaskData> PartMaskCache { get; } = new();
        public ConcurrentDictionary<string, UnitPartMaskData> PreviewPartMaskCache { get; } = new();
        public ConcurrentDictionary<string, UnitPartMaskData> PronePartMaskCache { get; } = new();
        public ConcurrentDictionary<string, UnitPreviewData> PreviewCache { get; } = new();
    }

    /// <summary>
    /// Initializes a new instance of UnitCachingService
    /// </summary>
    /// <param name="streamProviders">Collection of stream providers to load units from</param>
    /// <param name="loggerFactory">Logger factory for logging</param>
    /// <param name="packageReader">Format-specific reader for MMUX unit packages</param>
    /// <param name="lazyProviders">Optional async factory for lazily resolving providers on first access</param>
    public UnitCachingService(
        IEnumerable<IResourceStreamProvider> streamProviders,
        ILoggerFactory loggerFactory,
        MmuxUnitPackageReader packageReader,
        Func<Task<IReadOnlyList<IResourceStreamProvider>>>? lazyProviders = null)
        : base(streamProviders)
    {
        _logger = loggerFactory.CreateLogger<UnitCachingService>();
        _packageReader = packageReader;
        if (lazyProviders is not null)
            SetLazyProviders(lazyProviders);
    }

    /// <inheritdoc />
    protected override string ResourceKind => "unit";

    /// <inheritdoc />
    protected override ILogger Logger => _logger;

    /// <summary>
    /// Gets unit data by model name
    /// </summary>
    /// <param name="model">The unit model identifier</param>
    /// <returns>Unit data if found, null otherwise</returns>
    public async Task<UnitData?> GetUnitData(string model)
    {
        var state = await EnsureInitialized();
        return state.UnitDataCache.TryGetValue(model, out var unitData) ? unitData : null;
    }

    /// <summary>
    /// Gets unit image by model name
    /// </summary>
    /// <param name="model">The unit model identifier</param>
    /// <returns>Image bytes if found, null otherwise</returns>
    public async Task<byte[]?> GetUnitImage(string model)
    {
        var state = await EnsureInitialized();
        return state.ImageCache.GetValueOrDefault(model);
    }

    /// <summary>
    /// Gets the optional standalone prone image for a unit model
    /// </summary>
    /// <param name="model">The unit model identifier</param>
    /// <returns>PNG bytes if present, null otherwise</returns>
    public async Task<byte[]?> GetUnitProneImage(string model)
    {
        var state = await EnsureInitialized();
        return state.ProneImageCache.GetValueOrDefault(model);
    }

    /// <summary>
    /// Gets the optional sprite atlas for a unit model
    /// </summary>
    /// <param name="model">The unit model identifier</param>
    /// <returns>Atlas bytes and metadata if present, null otherwise</returns>
    public async Task<UnitAnimationData?> GetUnitAnimation(string model)
    {
        var state = await EnsureInitialized();
        return state.AnimationCache.GetValueOrDefault(model);
    }

    /// <summary>
    /// Gets the optional destroyed-part mask atlas for a unit model
    /// </summary>
    /// <param name="model">The unit model identifier</param>
    /// <returns>Mask atlas bytes and metadata if present, null otherwise</returns>
    public async Task<UnitPartMaskData?> GetUnitPartMasks(string model)
    {
        var state = await EnsureInitialized();
        return state.PartMaskCache.GetValueOrDefault(model);
    }

    /// <summary>
    /// Gets the optional destroyed-part mask for the preview still of a unit model.
    /// </summary>
    /// <param name="model">The unit model identifier</param>
    /// <returns>Mask atlas bytes and metadata if present, null otherwise</returns>
    public async Task<UnitPartMaskData?> GetUnitPreviewPartMasks(string model)
    {
        var state = await EnsureInitialized();
        return state.PreviewPartMaskCache.GetValueOrDefault(model);
    }

    /// <summary>
    /// Gets the optional destroyed-part mask for the prone still of a unit model.
    /// </summary>
    /// <param name="model">The unit model identifier</param>
    /// <returns>Mask atlas bytes and metadata if present, null otherwise</returns>
    public async Task<UnitPartMaskData?> GetUnitPronePartMasks(string model)
    {
        var state = await EnsureInitialized();
        return state.PronePartMaskCache.GetValueOrDefault(model);
    }

    /// <summary>
    /// Gets the optional UI preview (image + metadata) for a unit model
    /// </summary>
    /// <param name="model">The unit model identifier</param>
    /// <returns>Preview bytes and metadata if present, null otherwise</returns>
    public async Task<UnitPreviewData?> GetUnitPreview(string model)
    {
        var state = await EnsureInitialized();
        return state.PreviewCache.GetValueOrDefault(model);
    }

    /// <summary>
    /// Gets all available unit models
    /// </summary>
    /// <returns>Collection of unit model identifiers</returns>
    public async Task<IEnumerable<string>> GetAvailableModels()
    {
        var state = await EnsureInitialized();
        return state.UnitDataCache.Keys;
    }

    /// <summary>
    /// Gets all cached unit data
    /// </summary>
    /// <returns>Collection of all unit data</returns>
    public async Task<IEnumerable<UnitData>> GetAllUnits()
    {
        var state = await EnsureInitialized();
        return state.UnitDataCache.Values;
    }

    /// <inheritdoc />
    protected override async Task LoadResource(
        IResourceStreamProvider provider,
        string resourceId,
        Stream stream,
        UnitCacheState state,
        CancellationToken cancellationToken = default)
    {
        var package = await _packageReader.Read(stream, cancellationToken);
        AddPackageToCache(package, state, provider.Id);
    }

    /// <summary>
    /// Commits a parsed unit package (model data + image) to the cache as one entry, using the
    /// provided provider-list precedence: a duplicate model from a provider lower in the list
    /// replaces the complete earlier package. Both the data and the image are committed together
    /// so a duplicate is never an interleaved mixture of different packages.
    /// </summary>
    private void AddPackageToCache(UnitPackage package, UnitCacheState state, string? providerId)
    {
        // Serialize both writes — data and image — so a duplicate model is replaced by one
        // complete package instead of an interleaved mixture when multiple callers commit
        // into the same state concurrently.
        lock (state.SyncRoot)
        {
            var model = package.Data.Model;
            TryCache(state.UnitDataCache, model, package.Data);
            TryCache(state.ImageCache, model, package.Image);

            // The prone token is optional in every version; a package without it must not keep showing
            // an older package's prone art for the same model.
            if (package.ProneImage is null)
            {
                state.ProneImageCache.TryRemove(model, out _);
            }
            else
            {
                TryCache(state.ProneImageCache, model, package.ProneImage);
            }

            // A v1 package overwriting a v2 one must also drop the stale atlas, so the unit never shows
            // animation data that belongs to a package that is no longer authoritative.
            if (package.Animation is null)
            {
                state.AnimationCache.TryRemove(model, out _);
            }
            else
            {
                TryCache(state.AnimationCache, model, package.Animation);
            }

            // The mask pair is independent from the sprite pair: a package without masks must drop the
            // previous package's masks for the same model, and a package without sprites must not drop
            // masks that still belong to the authoritative package.
            if (package.PartMasks is null)
            {
                state.PartMaskCache.TryRemove(model, out _);
            }
            else
            {
                TryCache(state.PartMaskCache, model, package.PartMasks);
            }

            UpdateOptionalCache(state.PreviewPartMaskCache, model, package.PreviewPartMasks);
            UpdateOptionalCache(state.PronePartMaskCache, model, package.PronePartMasks);

            // The preview pair is optional in every manifest version; a package without it must not
            // keep showing an older package's preview for the same model.
            if (package.Preview is null)
            {
                state.PreviewCache.TryRemove(model, out _);
            }
            else
            {
                TryCache(state.PreviewCache, model, package.Preview);
            }

            if (!string.IsNullOrEmpty(providerId))
                state.ResourceOwnership[model] = providerId;
        }

        if (package.SpriteError is not null)
        {
            _logger.LogUnitHasUnusableSpriteData(package.Data.Model, package.SpriteError);
        }

        if (package.PartMaskError is not null)
        {
            _logger.LogUnitHasUnusablePartMaskData(package.Data.Model, package.PartMaskError);
        }

        if (package.PreviewPartMaskError is not null)
        {
            _logger.LogUnitHasUnusablePartMaskData(package.Data.Model, package.PreviewPartMaskError);
        }

        if (package.PronePartMaskError is not null)
        {
            _logger.LogUnitHasUnusablePartMaskData(package.Data.Model, package.PronePartMaskError);
        }

        if (package.PreviewError is not null)
        {
            _logger.LogUnitHasUnusablePreviewData(package.Data.Model, package.PreviewError);
        }
    }

    private void UpdateOptionalCache(
        ConcurrentDictionary<string, UnitPartMaskData> cache,
        string model,
        UnitPartMaskData? value)
    {
        if (value is null)
        {
            cache.TryRemove(model, out _);
        }
        else
        {
            TryCache(cache, model, value);
        }
    }
}