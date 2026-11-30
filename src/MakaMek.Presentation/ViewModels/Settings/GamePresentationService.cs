using System.Text;
using System.Text.Json;
using AsyncAwaitBestPractices;
using Microsoft.Extensions.Logging;
using Sanet.MakaMek.Presentation.Models.Logger;
using Sanet.MakaMek.Presentation.Models.Settings;
using Sanet.MakaMek.Services;

namespace Sanet.MakaMek.Presentation.ViewModels.Settings;

/// <summary>
/// Owns the presentation preferences the player can change outside a game. It is a singleton:
/// the settings screen writes through it and a battle map reads the current values, so a change
/// applies to the next move without restarting the app. Unit animation is the only group today;
/// further presentation settings belong here rather than in a new per-feature service.
/// </summary>
public sealed class GamePresentationService
{
    private const string CacheKey = "GamePresentationSettings";

    private readonly IFileCachingService _cachingService;
    private readonly ILogger<GamePresentationService> _logger;
    private Task? _loadTask;

    public GamePresentationService(
        IFileCachingService cachingService,
        ILogger<GamePresentationService> logger)
    {
        _cachingService = cachingService;
        _logger = logger;
    }

    public UnitAnimationSettings UnitAnimation { get; private set; } = UnitAnimationSettings.Default;

    /// <summary>
    /// Reads the persisted preferences once. A missing or unreadable entry keeps the defaults.
    /// </summary>
    public Task EnsureLoadedAsync() => _loadTask ??= LoadAsync();

    public void SetUnitAnimationEnabled(bool isEnabled)
    {
        if (UnitAnimation.IsEnabled == isEnabled) return;

        UnitAnimation = UnitAnimation with { IsEnabled = isEnabled };
        Save();
    }

    public void SetUnitAnimationDurationSeconds(double seconds)
    {
        var duration = Math.Clamp(
            (int)Math.Round(seconds),
            UnitAnimationSettings.MinDurationSeconds,
            UnitAnimationSettings.MaxDurationSeconds);
        if (UnitAnimation.DurationSeconds == duration) return;

        UnitAnimation = UnitAnimation with { DurationSeconds = duration };
        Save();
    }

    private async Task LoadAsync()
    {
        try
        {
            var content = await _cachingService.TryGetCachedFile(CacheKey);
            if (content is not { Length: > 0 }) return;

            var settings = JsonSerializer.Deserialize<UnitAnimationSettings>(content);
            UnitAnimation = settings.Normalize();
        }
        catch (Exception ex)
        {
            _logger.LogFailedToLoadGamePresentationSettings(ex);
        }
    }

    private void Save() =>
        SaveAsync().SafeFireAndForget(ex => _logger.LogFailedToSaveGamePresentationSettings(ex));

    private async Task SaveAsync()
    {
        var content = JsonSerializer.Serialize(UnitAnimation);
        await _cachingService.SaveToCache(CacheKey, Encoding.UTF8.GetBytes(content));
    }
}
