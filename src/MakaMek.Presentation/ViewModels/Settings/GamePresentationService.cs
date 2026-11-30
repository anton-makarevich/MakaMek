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
    private bool _isLoaded;
    private bool? _pendingIsEnabled;
    private int? _pendingDurationSeconds;

    public GamePresentationService(
        IFileCachingService cachingService,
        ILogger<GamePresentationService> logger)
    {
        _cachingService = cachingService;
        _logger = logger;
    }

    public UnitAnimationSettings UnitAnimation { get; private set; } = UnitAnimationSettings.Default;

    /// <summary>
    /// Reads the persisted preferences once. A missing entry keeps the defaults; a failed read keeps
    /// any pending edit and is retried on the next call.
    /// </summary>
    public Task EnsureLoadedAsync()
    {
        if (_isLoaded) return Task.CompletedTask;
        if (_loadTask is { IsCompleted: true }) _loadTask = null;
        return _loadTask ??= LoadAsync();
    }

    public void SetUnitAnimationEnabled(bool isEnabled)
    {
        if (UnitAnimation.IsEnabled == isEnabled) return;

        UnitAnimation = UnitAnimation with { IsEnabled = isEnabled };
        if (_isLoaded)
        {
            Save();
            return;
        }

        // An edit made while the stored values are still being read is kept pending: saving now
        // would write the in-memory defaults over the stored values. The load merges the edit and
        // saves the result once it has the persisted settings.
        _pendingIsEnabled = isEnabled;
        EnsureLoadedAsync();
    }

    public void SetUnitAnimationDurationSeconds(double seconds)
    {
        var duration = Math.Clamp(
            (int)Math.Round(seconds),
            UnitAnimationSettings.MinDurationSeconds,
            UnitAnimationSettings.MaxDurationSeconds);
        if (UnitAnimation.DurationSeconds == duration) return;

        UnitAnimation = UnitAnimation with { DurationSeconds = duration };
        if (_isLoaded)
        {
            Save();
            return;
        }

        // See SetUnitAnimationEnabled: the edit waits for the load instead of saving defaults.
        _pendingDurationSeconds = duration;
        EnsureLoadedAsync();
    }

    private async Task LoadAsync()
    {
        var loaded = UnitAnimationSettings.Default;
        try
        {
            var content = await _cachingService.TryGetCachedFile(CacheKey);
            if (content is { Length: > 0 })
            {
                loaded = JsonSerializer.Deserialize<UnitAnimationSettings>(content).Normalize();
            }
        }
        catch (Exception ex)
        {
            // The stored values could not be read, so writing now would overwrite fields we never
            // saw. Keep the pending edit for a later retry instead.
            _logger.LogFailedToLoadGamePresentationSettings(ex);
            return;
        }

        // Edits made after the read started win over the loaded values and are persisted together
        // with them, so the stored and in-memory settings stay consistent.
        var hasPendingEdits = _pendingIsEnabled.HasValue || _pendingDurationSeconds.HasValue;
        UnitAnimation = loaded with
        {
            IsEnabled = _pendingIsEnabled ?? loaded.IsEnabled,
            DurationSeconds = _pendingDurationSeconds ?? loaded.DurationSeconds
        };
        _pendingIsEnabled = null;
        _pendingDurationSeconds = null;
        _isLoaded = true;

        if (hasPendingEdits)
        {
            Save();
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
