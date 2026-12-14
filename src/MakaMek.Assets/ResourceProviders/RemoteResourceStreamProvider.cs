using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Sanet.MakaMek.Assets.Models.Logger;
using Sanet.MakaMek.Services;

namespace Sanet.MakaMek.Assets.ResourceProviders;

/// <summary>
/// Base class for network-backed resource stream providers.
/// Fetches a remote JSON listing of resources over HTTP, downloads file content, and shares
/// caching, hash-based cache versioning and stale/offline fallback semantics through
/// <see cref="IFileCachingService"/>.
/// Request headers belong to the injected <see cref="HttpClient"/>, and therefore to the
/// composition root: a <c>User-Agent</c> set from browser script is not CORS-safelisted, so it
/// turns every asset fetch into a preflight the bucket rejects. Only a client the provider created
/// itself is decorated (see <see cref="OwnedClientUserAgent"/>).
/// </summary>
public abstract class RemoteResourceStreamProvider : IResourceStreamProvider, IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;
    private readonly Lazy<Task<List<(string Url, string Sha)>>> _availableResourceIds;
    private readonly IFileCachingService _cachingService;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="RemoteResourceStreamProvider"/>
    /// </summary>
    /// <param name="cachingService">Caching service to cache downloaded files and listings</param>
    /// <param name="logger">Logger for the derived provider type</param>
    /// <param name="httpClient">HTTP client to use for requests. If null, a private client is created and remains owned by this provider.</param>
    /// <param name="id">Stable provider identifier. Defaults to the concrete type name.</param>
    protected RemoteResourceStreamProvider(
        IFileCachingService cachingService,
        ILogger logger,
        HttpClient? httpClient = null,
        string? id = null)
    {
        Id = string.IsNullOrWhiteSpace(id) ? GetType().Name : id;
        _cachingService = cachingService;
        _logger = logger;
        if (httpClient != null)
        {
            _httpClient = httpClient;
            _ownsHttpClient = false;
        }
        else
        {
            _httpClient = new HttpClient();
            _ownsHttpClient = true;
        }

        _availableResourceIds = new Lazy<Task<List<(string Url, string Sha)>>>(LoadAvailableResourceIds);
    }

    /// <inheritdoc />
    public string Id { get; }

    /// <summary>
    /// User-Agent sent with requests when this provider created its own <see cref="HttpClient"/>.
    /// Ignored for an injected client, whose headers belong to the caller.
    /// </summary>
    protected virtual string? OwnedClientUserAgent => null;

    /// <summary>
    /// Description of the remote listing, used in log messages (e.g. "GitHub contents")
    /// </summary>
    protected abstract string ListingDescription { get; }

    /// <summary>
    /// Short name of the cached listing, used in log messages (e.g. "API manifest")
    /// </summary>
    protected abstract string CachedListingDescription { get; }

    /// <summary>
    /// Loads available resource IDs from the remote listing
    /// </summary>
    /// <returns>List of (resource id, version hash) tuples for matching files</returns>
    protected abstract Task<List<(string Url, string Sha)>> LoadAvailableResourceIds();

    /// <summary>
    /// Gets all available resource identifiers from the remote source
    /// </summary>
    /// <returns>Collection of download URLs that serve as resource identifiers</returns>
    public async Task<IEnumerable<string>> GetAvailableResourceIds()
    {
        var resources = await _availableResourceIds.Value;
        return resources.Select(r => r.Url);
    }

    /// <summary>
    /// Gets a stream for the specified resource identifier (download URL)
    /// </summary>
    /// <param name="resourceId">The download URL of the resource</param>
    /// <returns>Stream containing the file data, or null if not found</returns>
    public async Task<Stream?> GetResourceStream(string resourceId)
    {
        if (string.IsNullOrEmpty(resourceId))
        {
            return null;
        }

        // Look up the current hash for this resource
        var resources = await _availableResourceIds.Value;
        var resourceInfo = resources.FirstOrDefault(r => r.Url == resourceId);
        var currentSha = resourceInfo.Sha;

        var needsFreshDownload = false;
        if (!string.IsNullOrEmpty(currentSha))
        {
            var cachedVersion = await _cachingService.GetCacheVersion(resourceId);
            if (cachedVersion != currentSha)
            {
                _logger.LogCacheVersionMismatch(resourceId, cachedVersion ?? "<none>", currentSha);
                needsFreshDownload = true;
            }
        }

        // Return fresh cached content immediately (skip if stale and needs refresh)
        if (!needsFreshDownload)
        {
            var cachedBytes = await _cachingService.TryGetCachedFile(resourceId);
            if (cachedBytes != null)
            {
                return new MemoryStream(cachedBytes);
            }
        }

        try
        {
            using var request = CreateGetRequest(resourceId);
            using var response = await _httpClient.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogFailedToDownloadFile(resourceId, response.StatusCode);

                var fallbackBytes = await _cachingService.TryGetCachedFile(resourceId);
                if (fallbackBytes == null) return null;
                _logger.LogServingStaleCachedContent(resourceId);
                return new MemoryStream(fallbackBytes);

            }

            await using var contentStream = await response.Content.ReadAsStreamAsync();

            // Read the content into memory so we can cache it
            using var memoryStream = new MemoryStream();
            await contentStream.CopyToAsync(memoryStream);
            var contentBytes = memoryStream.ToArray();

            // Cache the content with version metadata if available
            try
            {
                await _cachingService.SaveToCache(
                    resourceId,
                    contentBytes,
                    string.IsNullOrEmpty(currentSha) ? null : currentSha);
            }
            catch (Exception ex)
            {
                _logger.LogErrorCachingFile(resourceId, ex);
            }
            return new MemoryStream(contentBytes);
        }
        catch (Exception ex)
        {
            _logger.LogErrorDownloadingFile(resourceId, ex);

            var fallbackBytes = await _cachingService.TryGetCachedFile(resourceId);
            if (fallbackBytes == null) return null;
            _logger.LogServingStaleCachedContent(resourceId);
            return new MemoryStream(fallbackBytes);
        }
    }

    /// <summary>
    /// Creates the bare GET request for <paramref name="url"/>. A provider-owned client gets the
    /// provider's own User-Agent (GitHub's anonymous Contents API rejects requests without one);
    /// an injected client is left untouched.
    /// </summary>
    private HttpRequestMessage CreateGetRequest(string url)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (_ownsHttpClient && OwnedClientUserAgent is { } userAgent)
        {
            request.Headers.TryAddWithoutValidation("User-Agent", userAgent);
        }

        return request;
    }

    /// <summary>
    /// Fetches a JSON listing from <paramref name="listingUrl"/>, caches the raw response for
    /// offline use and extracts resource ids using <paramref name="selector"/>.
    /// Falls back to the cached listing when the fetch or deserialization fails.
    /// </summary>
    /// <param name="listingUrl">URL of the JSON listing</param>
    /// <param name="selector">Extracts (resource id, version hash) pairs from the deserialized listing</param>
    protected async Task<List<(string Url, string Sha)>> FetchListingAsync<TListing>(
        string listingUrl,
        Func<TListing?, List<(string Url, string Sha)>> selector)
    {
        try
        {
            using var request = CreateGetRequest(listingUrl);
            using var response = await _httpClient.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogFailedToFetchListing(ListingDescription, listingUrl, response.StatusCode);
                return await TryLoadCachedListing(listingUrl, selector);
            }

            var jsonContent = await response.Content.ReadAsStringAsync();

            var listing = JsonSerializer.Deserialize<TListing>(jsonContent);

            if (listing == null)
            {
                _logger.LogFailedToDeserializeListing(ListingDescription);
                return await TryLoadCachedListing(listingUrl, selector);
            }

            // Cache the listing response for offline use
            try
            {
                await _cachingService.SaveToCache(listingUrl, Encoding.UTF8.GetBytes(jsonContent));
            }
            catch (Exception ex)
            {
                _logger.LogErrorCachingListing(CachedListingDescription, listingUrl, ex);
            }

            var resourceIds = selector(listing);

            _logger.LogFoundResources(resourceIds.Count, ListingDescription, listingUrl);
            return resourceIds;
        }
        catch (Exception ex)
        {
            _logger.LogErrorLoadingListing(ListingDescription, ex);
            return await TryLoadCachedListing(listingUrl, selector);
        }
    }

    private async Task<List<(string Url, string Sha)>> TryLoadCachedListing<TListing>(
        string listingUrl,
        Func<TListing?, List<(string Url, string Sha)>> selector)
    {
        try
        {
            var cachedJson = await _cachingService.TryGetCachedFile(listingUrl);
            if (cachedJson == null)
            {
                return [];
            }

            var listing = JsonSerializer.Deserialize<TListing>(Encoding.UTF8.GetString(cachedJson));
            if (listing == null)
            {
                return [];
            }

            _logger.LogUsingCachedListing(CachedListingDescription);
            return selector(listing);
        }
        catch (Exception ex)
        {
            _logger.LogErrorLoadingCachedListing(CachedListingDescription, ex);
            return [];
        }
    }

    /// <summary>
    /// Releases the HTTP client when this provider created it. An injected client belongs to the
    /// caller and is never disposed here; the injected caching service and logger are shared
    /// collaborators and are left alone.
    /// </summary>
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Disposes the resources owned by this provider. Overrides must call the base implementation.
    /// </summary>
    protected virtual void Dispose(bool disposing)
    {
        if (!disposing || !_ownsHttpClient) return;
        _httpClient.Dispose();
    }
}
