using Microsoft.Extensions.Logging;
using Sanet.MakaMek.Assets.Configuration;
using Sanet.MakaMek.Services;

namespace Sanet.MakaMek.Assets.ResourceProviders;

/// <summary>
/// Maps <see cref="ProviderType"/> to the concrete <see cref="IResourceStreamProvider"/>
/// implementation and resolves the per-asset-type file extension and manifest path.
/// Every provider shares the injected <see cref="HttpClient"/>, so the host decides which request
/// headers (notably <c>User-Agent</c>, forbidden for browser script) reach the remote sources.
/// </summary>
public sealed class ResourceStreamProviderFactory : IResourceStreamProviderFactory
{
    private const string UnitsExtension = "mmux";
    private const string HexesExtension = "mmtx";
    private const string UnitsManifest = "units/manifest.json";
    private const string HexesManifest = "hexes/manifest.json";
    private const string UnitsGitHubSubPath = "units/mechs";
    private const string HexesGitHubSubPath = "hexes/biomes";

    private readonly IFileCachingService _cachingService;
    private readonly ILoggerFactory _loggerFactory;
    private readonly HttpClient _httpClient;

    public ResourceStreamProviderFactory(
        IFileCachingService cachingService,
        ILoggerFactory loggerFactory,
        HttpClient httpClient)
    {
        _cachingService = cachingService ?? throw new ArgumentNullException(nameof(cachingService));
        _loggerFactory = loggerFactory ?? throw new ArgumentNullException(nameof(loggerFactory));
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
    }

    public IResourceStreamProvider Create(AssetProviderConfigData config)
    {
        ArgumentNullException.ThrowIfNull(config);

        return config.ProviderType switch
        {
            ProviderType.Bucket => new BucketResourceStreamProvider(
                GetManifestPath(config.AssetType),
                GetFileExtension(config.AssetType),
                config.UrlOrPath,
                _cachingService,
                _loggerFactory.CreateLogger<BucketResourceStreamProvider>(),
                httpClient: _httpClient,
                id: config.Id),
            ProviderType.GitHub => new GitHubResourceStreamProvider(
                GetFileExtension(config.AssetType),
                config.UrlOrPath,
                GetAssetTypeSubPath(config.AssetType),
                _cachingService,
                _loggerFactory.CreateLogger<GitHubResourceStreamProvider>(),
                httpClient: _httpClient,
                id: config.Id),
            ProviderType.Filesystem => new LocalFolderResourceStreamProvider(
                Path.Combine(config.UrlOrPath, GetAssetTypeSubPath(config.AssetType)),
                GetFileExtension(config.AssetType),
                config.Id),
            _ => throw new ArgumentOutOfRangeException(nameof(config), config.ProviderType,
                $"Unsupported provider type '{config.ProviderType}'.")
        };
    }

    public IReadOnlyList<IResourceStreamProvider> CreateAll(IEnumerable<AssetProviderConfigData> configs)
    {
        ArgumentNullException.ThrowIfNull(configs);

        return configs.Select(Create).ToList();
    }

    private static string GetFileExtension(AssetType assetType)
    {
        return assetType switch
        {
            AssetType.Units => UnitsExtension,
            AssetType.Hexes => HexesExtension,
            _ => throw new ArgumentOutOfRangeException(nameof(assetType), assetType,
                $"Unsupported asset type '{assetType}'.")
        };
    }

    private static string GetManifestPath(AssetType assetType)
    {
        return assetType switch
        {
            AssetType.Units => UnitsManifest,
            AssetType.Hexes => HexesManifest,
            _ => throw new ArgumentOutOfRangeException(nameof(assetType), assetType,
                $"Unsupported asset type '{assetType}'.")
        };
    }

    private static string GetAssetTypeSubPath(AssetType assetType)
    {
        return assetType switch
        {
            AssetType.Units => UnitsGitHubSubPath,
            AssetType.Hexes => HexesGitHubSubPath,
            _ => throw new ArgumentOutOfRangeException(nameof(assetType), assetType,
                $"Unsupported asset type '{assetType}'.")
        };
    }
}
