using System.Text;
using System.Text.Json;
using AsyncAwaitBestPractices;
using Microsoft.Extensions.Logging;
using Sanet.MakaMek.Presentation.Models.Logger;
using Sanet.MakaMek.Presentation.Models.Settings;
using Sanet.MakaMek.Services;

namespace Sanet.MakaMek.Presentation.ViewModels.Settings;

/// <summary>
/// Loads and persists the unit-animation preferences. The service is a singleton: the settings screen
/// writes through it and a battle map reads the current values, so a change applies to the next
/// movement without restarting the app.
/// </summary>
public sealed class UnitAnimationSettingsService
{
    private const string CacheKey = "UnitAnimationSettings";

    private readonly IFileCachingService _cachingService;
    private readonly ILogger<UnitAnimationSettingsService> _logger;
    private Task? _loadTask;

    public UnitAnimationSettingsService(
        IFileCachingService cachingService,
        ILogger<UnitAnimationSettingsService> logger)
    {
        _cachingService = cachingService;
        _logger = logger;
    }

    public UnitAnimationSettings Current { get; private set; } = UnitAnimationSettings.Default;

    public bool IsEnabled => Current.IsEnabled;

    public int DurationSeconds => Current.DurationSeconds;

    public TimeSpan Duration => TimeSpan.FromSeconds(Current.DurationSeconds);

    /// <summary>
    /// Reads the persisted preferences once. A missing or unreadable entry keeps the defaults.
    /// </summary>
    public Task EnsureLoadedAsync() => _loadTask ??= Load();

    public void SetEnabled(bool isEnabled)
    {
        if (Current.IsEnabled == isEnabled) return;

        Current = Current with { IsEnabled = isEnabled };
        Save();
    }

    public void SetDurationSeconds(double seconds)
    {
        var duration = Math.Clamp(
            (int)Math.Round(seconds),
            UnitAnimationSettings.MinDurationSeconds,
            UnitAnimationSettings.MaxDurationSeconds);
        if (Current.DurationSeconds == duration) return;

        Current = Current with { DurationSeconds = duration };
        Save();
    }

    private async Task Load()
    {
        try
        {
            var content = await _cachingService.TryGetCachedFile(CacheKey);
            if (content is not { Length: > 0 }) return;

            var settings = JsonSerializer.Deserialize<UnitAnimationSettings>(content);
            Current = settings.Normalize();
        }
        catch (Exception ex)
        {
            _logger.LogFailedToLoadUnitAnimationSettings(ex);
        }
    }

    private void Save() =>
        SaveAsync().SafeFireAndForget(ex => _logger.LogFailedToSaveUnitAnimationSettings(ex));

    private async Task SaveAsync()
    {
        var content = JsonSerializer.Serialize(Current);
        await _cachingService.SaveToCache(CacheKey, Encoding.UTF8.GetBytes(content));
    }
}
