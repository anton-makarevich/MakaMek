using System.Collections.ObjectModel;
using System.Globalization;
using AsyncAwaitBestPractices;
using AsyncAwaitBestPractices.MVVM;
using Microsoft.Extensions.Logging;
using Sanet.Localization;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.Models.Logger;
using Sanet.MakaMek.Presentation.ViewModels.Maps;
using Sanet.MakaMek.Services;
using Sanet.MVVM.Core.ViewModels;

namespace Sanet.MakaMek.Presentation.ViewModels;

/// <summary>
/// ViewModel for map configuration settings with tab support for
/// selecting pre-existing maps or generating new ones
/// </summary>
public class MapConfigViewModel : BindableBase, IDisposable
{
    private int _forestCoverage = 20;
    private object? _previewImage;
    private CancellationTokenSource? _updateCts;
    private readonly object _mapUpdateSync = new();
    private int _mapUpdateGeneration;
    private CancellationTokenSource? _previewCts;
    private int _previewRequestId;
    private CancellationTokenSource? _selectedPreviewCts;
    private int _selectedPreviewRequestId;
    private MapPreviewItem? _overridePreviewItem;
    private object? _overridePreviewOriginal;
    private readonly List<MapPreviewItem> _pendingInitialPreviews = [];
    private readonly MapSourceFilter _sourceFilter;
    private bool _isDisposed;
    private readonly MapGenerationService _mapGeneration;
    private readonly AvailableMapsService _availableMaps;
    private readonly ITerrainAssetService? _terrainAssetService;
    private readonly MapUpdateDebouncer _mapUpdateDebouncer;
    private readonly IDispatcherService _dispatcherService;
    private readonly object _previewRequestSync = new();
    private readonly ILogger<MapConfigViewModel> _logger;
    private readonly ILocalizationService _localizationService;
    private readonly List<BiomeOption> _availableBiomes = [];
    private IBattleMap? _effectiveMap;
    private bool _isBiomeOverrideEnabled;
    private bool _isRefreshingBiomeOptions;
    private BiomeOption? _selectedBiome;

    /// <summary>
    /// Creates the map config screen. The map services are resolved by the composition root; this
    /// screen only coordinates their results and the parameter state.
    /// </summary>
    public MapConfigViewModel(
        MapGenerationService mapGeneration,
        AvailableMapsService availableMaps,
        MapSourceFilter sourceFilter,
        IDispatcherService dispatcherService,
        ILogger<MapConfigViewModel> logger,
        ILocalizationService localizationService,
        ITerrainAssetService? terrainAssetService = null)
    {
        _mapGeneration = mapGeneration;
        _availableMaps = availableMaps;
        _sourceFilter = sourceFilter;
        _terrainAssetService = terrainAssetService;
        _dispatcherService = dispatcherService;
        _logger = logger;
        _localizationService = localizationService;
        _sourceFilter.SelectionChanged += RebuildVisibleMaps;

        LoadMapCommand = new AsyncCommand(LoadMap);

        // Subscribe with debouncing
        _mapUpdateDebouncer = new MapUpdateDebouncer(() =>
            UpdateMap().SafeFireAndForget(ex => _logger.LogErrorUpdatingMap(ex)));

        // Generate an initial map and preview
        UpdateMap().SafeFireAndForget(ex => _logger.LogErrorGeneratingInitialMap(ex));
        
        // Load available pre-existing maps
        LoadAvailableMaps().SafeFireAndForget(ex => _logger.LogErrorLoadingAvailableMaps(ex));

        LoadBiomesAsync().SafeFireAndForget(ex => _logger.LogErrorLoadingBiomes(ex));
    }

    public string MapWidthFormatted => string.Format(CultureInfo.InvariantCulture,
        _localizationService.GetString("MapConfig_Width_Formatted"), MapWidth);
    public string MapHeightFormatted => string.Format(CultureInfo.InvariantCulture,
        _localizationService.GetString("MapConfig_Height_Formatted"), MapHeight);
    public string ForestCoverageFormatted => string.Format(CultureInfo.InvariantCulture,
        _localizationService.GetString("MapConfig_ForestCoverage_Formatted"), ForestCoverage);
    public string LightWoodsFormatted => string.Format(CultureInfo.InvariantCulture,
        _localizationService.GetString("MapConfig_LightWoods_Formatted"), LightWoodsPercentage);
    public string HillCoverageFormatted => string.Format(CultureInfo.InvariantCulture,
        _localizationService.GetString("MapConfig_HillCoverage_Formatted"), HillCoverage);
    public string MaxElevationFormatted => string.Format(CultureInfo.InvariantCulture,
        _localizationService.GetString("MapConfig_MaxElevation_Formatted"), MaxElevation);
    public string RoughCoverageFormatted => string.Format(CultureInfo.InvariantCulture,
        _localizationService.GetString("MapConfig_RoughCoverage_Formatted"), RoughCoverage);
    public string LakeCoverageFormatted => string.Format(CultureInfo.InvariantCulture,
        _localizationService.GetString("MapConfig_LakeCoverage_Formatted"), LakeCoverage);
    public string LakeMaxDepthFormatted => string.Format(CultureInfo.InvariantCulture,
        _localizationService.GetString("MapConfig_LakeMaxDepth_Formatted"), LakeMaxDepth);
    public string RiverCountFormatted => string.Format(CultureInfo.InvariantCulture,
        _localizationService.GetString("MapConfig_RiverCount_Formatted"), RiverCount);
    public string RoadCountFormatted => string.Format(CultureInfo.InvariantCulture,
        _localizationService.GetString("MapConfig_RoadCount_Formatted"), RoadCount);

    /// <summary>
    /// Maximum allowed rough terrain coverage to ensure a hex cannot contain both woods and rough terrain.
    /// WoodCoverage + RoughCoverage cannot be greater than 100.
    /// </summary>
    public int MaxRoughCoverage => 100 - ForestCoverage;

    /// <summary>
    /// Maximum allowed forest coverage to ensure a hex cannot contain both woods and rough terrain.
    /// WoodCoverage + RoughCoverage cannot be greater than 100.
    /// </summary>
    public int MaxForestCoverage => 100 - RoughCoverage;

    /// <summary>
    /// Currently selected tab index. 0 = Select Map, 1 = Generate Map
    /// </summary>
    public int SelectedTabIndex
    {
        get;
        set
        {
            if (field == value) return;
            if (field == 0)
            {
                RestoreSelectedOverridePreview();
                CancelSelectedPreviewRequest();
            }
            field = value;
            NotifyPropertyChanged();
            ResetBiomeOverride();
            NotifyPropertyChanged(nameof(Map));
        }
    }

    /// <summary>
    /// Collection of pre-existing maps available for selection,
    /// with a trailing load-map placeholder sentinel
    /// </summary>
    public ObservableCollection<object> AvailableMaps { get; } = [];

    /// <summary>
    /// Source filter state derived from the loaded map catalogue.
    /// </summary>
    public MapSourceFilter SourceFilter => _sourceFilter;

    /// <summary>
    /// Biome choices loaded from <see cref="ITerrainAssetService"/>, plus the active map's
    /// default biome as an unavailable placeholder when its package is missing.
    /// </summary>
    public ObservableCollection<BiomeOption> BiomeOptions { get; } = [];

    /// <summary>
    /// Whether the shared biome override controls should be shown for the active map source.
    /// </summary>
    public bool IsBiomeOverrideVisible
    {
        get;
        private set => SetProperty(ref field, value);
    }

    /// <summary>
    /// Whether the active map should use the biome selected in <see cref="SelectedBiome"/>.
    /// </summary>
    public bool IsBiomeOverrideEnabled
    {
        get => _isBiomeOverrideEnabled;
        set
        {
            if (_isBiomeOverrideEnabled == value) return;
            _isBiomeOverrideEnabled = value;
            NotifyPropertyChanged();
            UpdateEffectiveMap();
        }
    }

    /// <summary>
    /// The biome selected for the override dropdown, preselected with the active map default.
    /// </summary>
    public BiomeOption? SelectedBiome
    {
        get => _selectedBiome;
        set
        {
            if (_isRefreshingBiomeOptions || Equals(_selectedBiome, value)) return;
            _selectedBiome = value;
            NotifyPropertyChanged();
            UpdateEffectiveMap();
        }
    }

    /// <summary>
    /// Display name of the generated map's original default biome.
    /// </summary>
    public string GeneratedMapBiomeName
    {
        get;
        private set => SetProperty(ref field, value);
    } = string.Empty;

    /// <summary>
    /// Currently selected pre-existing map
    /// </summary>
    public MapPreviewItem? SelectedMap
    {
        get;
        private set
        {
            if (ReferenceEquals(field, value)) return;
            field = value;
            NotifyPropertyChanged();
            if (value != null)
            {
                value.DefaultBiomeName = ResolveBiomeName(value.Map.Biome);
            }
            if (SelectedTabIndex == 0)
            {
                ResetBiomeOverride();
            }
        }
    }

    /// <summary>
    /// Whether maps are currently being loaded
    /// </summary>
    public bool IsLoadingMaps
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public int MapWidth
    {
        get;
        set
        {
            SetProperty(ref field, value);
            NotifyPropertyChanged(nameof(MapWidthFormatted));
            StartMapUpdate();
        }
    } = 15;

    private void StartMapUpdate()
    {
        lock (_mapUpdateSync)
        {
            _mapUpdateGeneration++;
            IsGenerating = true;
        }
        _mapUpdateDebouncer.Trigger();
    }

    public int MapHeight
    {
        get;
        set
        {
            SetProperty(ref field, value);
            NotifyPropertyChanged(nameof(MapHeightFormatted));
            StartMapUpdate();
        }
    } = 17;

    public int ForestCoverage
    {
        get => _forestCoverage;
        set
        {
            SetProperty(ref _forestCoverage, value);
            NotifyPropertyChanged(nameof(HasForest));
            NotifyPropertyChanged(nameof(ForestCoverageFormatted));
            NotifyPropertyChanged(nameof(MaxRoughCoverage));
            NotifyPropertyChanged(nameof(RoughCoverageFormatted));
            StartMapUpdate();
        }
    }

    public int RoughCoverage
    {
        get;
        set
        {
            SetProperty(ref field, value);
            NotifyPropertyChanged(nameof(RoughCoverageFormatted));
            NotifyPropertyChanged(nameof(MaxForestCoverage));
            StartMapUpdate();
        }
    } = 10;

    public int LightWoodsPercentage
    {
        get;
        set
        {
            SetProperty(ref field, value);
            NotifyPropertyChanged(nameof(LightWoodsFormatted));
            StartMapUpdate();
        }
    } = 30;

    public int HillCoverage
    {
        get;
        set
        {
            SetProperty(ref field, value);
            NotifyPropertyChanged(nameof(HillCoverageFormatted));
            NotifyPropertyChanged(nameof(HasHills));
            StartMapUpdate();
        }
    }

    public int MaxElevation
    {
        get;
        set
        {
            SetProperty(ref field, value);
            NotifyPropertyChanged(nameof(MaxElevationFormatted));
            StartMapUpdate();
        }
    } = 2;

    public int LakeCoverage
    {
        get;
        set
        {
            SetProperty(ref field, value);
            NotifyPropertyChanged(nameof(LakeCoverageFormatted));
            NotifyPropertyChanged(nameof(HasLakes));
            StartMapUpdate();
        }
    }

    public int LakeMaxDepth
    {
        get;
        set
        {
            SetProperty(ref field, value);
            NotifyPropertyChanged(nameof(LakeMaxDepthFormatted));
            StartMapUpdate();
        }
    } = 2;

    public int RiverCount
    {
        get;
        set
        {
            SetProperty(ref field, value);
            NotifyPropertyChanged(nameof(RiverCountFormatted));
            StartMapUpdate();
        }
    }

    public int RoadCount
    {
        get;
        set
        {
            SetProperty(ref field, value);
            NotifyPropertyChanged(nameof(RoadCountFormatted));
            StartMapUpdate();
        }
    }

    public bool HasForest => _forestCoverage > 0;

    public bool HasHills => HillCoverage > 0;

    public bool HasLakes => LakeCoverage > 0;

    /// <summary>
    /// The effective active map depending on which tab is selected and the biome override.
    /// Tab 0 (Select Map): returns the selected pre-existing map.
    /// Tab 1 (Generate Map): returns the procedurally generated map.
    /// </summary>
    public IBattleMap? Map => _effectiveMap;

    /// <summary>
    /// The procedurally generated map (from the Generate tab)
    /// </summary>
    private IBattleMap? GeneratedMap { get; set; }

    private IBattleMap? ActiveOriginalMap => SelectedTabIndex == 0 ? SelectedMap?.Map : GeneratedMap;

    public object? PreviewImage
    {
        get => _previewImage;
        private set => SetProperty(ref _previewImage, value);
    }

    public bool IsGenerating
    {
        get;
        private set => SetProperty(ref field, value);
    }

    /// <summary>
    /// Selects the specified map item and deselects all others
    /// </summary>
    public void SelectMap(MapPreviewItem item)
    {
        foreach (var map in _sourceFilter.AllMaps)
        {
            map.IsSelected = map == item;
        }
        if (ReferenceEquals(item, SelectedMap)) return;
        RestoreSelectedOverridePreview();
        SelectedMap = item;
    }

    public IAsyncCommand LoadMapCommand { get; }

    public IAsyncCommand ExportMapCommand => field ??= new AsyncCommand(async () =>
    {
        if (Map == null) return;
        await _availableMaps.Export(
            Map,
            SelectedTabIndex == 0 ? SelectedMap : null,
            _localizationService.GetString("EditMap_ExportMapDialogTitle"));
    });

    private async Task LoadMap()
    {
        try
        {
            var item = await _availableMaps.LoadFromFileAsync("Select Map File");
            if (item is null)
            {
                return;
            }

            item.DefaultBiomeName = ResolveBiomeName(item.Map.Biome);
            _sourceFilter.Add(item);
            RebuildVisibleMaps();
            SelectedTabIndex = 0;
            SelectMap(item);
        }
        catch (Exception ex)
        {
            _logger.LogErrorLoadingMapFromFile(ex);
        }
    }

    /// <summary>
    /// Loads available pre-existing maps from the resource provider
    /// </summary>
    internal async Task LoadAvailableMaps()
    {
        IsLoadingMaps = true;
        CancelSelectedPreviewRequest();
        RestoreSelectedOverridePreview();
        var previousFilterSource = _sourceFilter.SelectedSource;
        ClearAvailableMaps();
        try
        {
            var items = await _availableMaps.GetAvailableMapsAsync();
            foreach (var item in items)
            {
                item.DefaultBiomeName = ResolveBiomeName(item.Map.Biome);
                _pendingInitialPreviews.Add(item);
            }

            _sourceFilter.ReplaceAll(items, previousFilterSource);
            RebuildVisibleMaps();

            var tasks = new List<Task>(items.Count);
            foreach (var item in items)
            {
                // Create preview generation task
                tasks.Add(RenderAvailablePreviewAsync(item));
            }

            // Execute all preview generation in parallel
            await Task.WhenAll(tasks);
        }
        catch (Exception ex)
        {
            _logger.LogErrorLoadingAvailableMaps(ex);
        }
        finally
        {
            IsLoadingMaps = false;
        }
    }

    /// <summary>
    /// Loads biome IDs and display names through the terrain asset service.
    /// </summary>
    internal async Task LoadBiomesAsync()
    {
        try
        {
            var loaded = await _mapGeneration.LoadBiomesAsync(_terrainAssetService);
            await _dispatcherService.InvokeOnUIThread(() =>
            {
                _availableBiomes.Clear();
                _availableBiomes.AddRange(loaded);

                foreach (var item in _sourceFilter.AllMaps)
                {
                    item.DefaultBiomeName = ResolveBiomeName(item.Map.Biome);
                }

                ApplyBiomeSelection(resetOverride: false);
            });
        }
        catch (Exception ex)
        {
            _logger.LogErrorLoadingBiomes(ex);
        }
    }

    private string ResolveBiomeName(string? biomeId)
    {
        if (string.IsNullOrWhiteSpace(biomeId)) return biomeId ?? string.Empty;
        return _availableBiomes.FirstOrDefault(biome => biome.Id == biomeId)?.Name ?? biomeId;
    }

    private void ResetBiomeOverride()
    {
        RefreshBiomeSelection(resetOverride: true);
    }

    private void RefreshBiomeSelection(bool resetOverride)
    {
        _dispatcherService.RunOnUIThread(() => ApplyBiomeSelection(resetOverride));
    }

    private void ApplyBiomeSelection(bool resetOverride, bool requestPreview = true)
    {
        var originalMap = ActiveOriginalMap;
        var defaultBiome = originalMap?.Biome;
        var options = BuildBiomeOptions(defaultBiome, originalMap);
        var isBiomeOverrideVisible = HasCompatibleAlternative(defaultBiome, options);
        var desiredId = resetOverride ? defaultBiome : _selectedBiome?.Id ?? defaultBiome;
        var resolved = options.FirstOrDefault(option => option.Id == desiredId);
        var isBiomeOverrideEnabled = !resetOverride &&
            _isBiomeOverrideEnabled &&
            !IsSelectionLost(desiredId, resolved);
        var desired = resolved ?? ResolveFallbackBiome(options, defaultBiome);
        var effectiveMap = CalculateEffectiveMap(originalMap, isBiomeOverrideEnabled, desired);

        IsBiomeOverrideVisible = isBiomeOverrideVisible;
        UpdateBiomeOverrideEnabled(isBiomeOverrideEnabled);

        var optionsChanged = BiomeOptionsChanged(options);
        if (optionsChanged)
        {
            RefreshBiomeOptions(options);
        }

        if (!ReferenceEquals(_selectedBiome, desired) || optionsChanged)
        {
            _selectedBiome = desired;
            NotifyPropertyChanged(nameof(SelectedBiome));
        }

        GeneratedMapBiomeName = GeneratedMap == null
            ? string.Empty
            : ResolveBiomeName(GeneratedMap.Biome);

        SetEffectiveMap(effectiveMap, requestPreview);
    }

    private static bool HasCompatibleAlternative(string? defaultBiome, List<BiomeOption> options) =>
        defaultBiome != null &&
        options.Any(option => option.IsAvailable && option.Id != defaultBiome);

    private static bool IsSelectionLost(string? desiredId, BiomeOption? resolved) =>
        desiredId != null && resolved is null;

    private static BiomeOption? ResolveFallbackBiome(List<BiomeOption> options, string? defaultBiome) =>
        options.FirstOrDefault(option => option.Id == defaultBiome)
        ?? options.FirstOrDefault();

    private void UpdateBiomeOverrideEnabled(bool isBiomeOverrideEnabled)
    {
        if (_isBiomeOverrideEnabled == isBiomeOverrideEnabled) return;
        _isBiomeOverrideEnabled = isBiomeOverrideEnabled;
        NotifyPropertyChanged(nameof(IsBiomeOverrideEnabled));
    }

    private bool BiomeOptionsChanged(List<BiomeOption> options)
    {
        if (BiomeOptions.Count != options.Count) return true;
        for (var index = 0; index < options.Count; index++)
        {
            if (!ReferenceEquals(BiomeOptions[index], options[index])) return true;
        }
        return false;
    }

    private void RefreshBiomeOptions(List<BiomeOption> options)
    {
        _isRefreshingBiomeOptions = true;
        try
        {
            BiomeOptions.Clear();
            foreach (var option in options)
            {
                BiomeOptions.Add(option);
            }
        }
        finally
        {
            _isRefreshingBiomeOptions = false;
        }
    }

    private List<BiomeOption> BuildBiomeOptions(string? defaultBiome, IBattleMap? originalMap)
    {
        var options = new List<BiomeOption>();
        if (!string.IsNullOrWhiteSpace(defaultBiome) &&
            !_availableBiomes.Any(biome => biome.Id == defaultBiome))
        {
            options.Add(new BiomeOption(defaultBiome, ResolveBiomeName(defaultBiome), isAvailable: false));
        }

        foreach (var biome in _availableBiomes)
        {
            if (originalMap is null || biome.Supports(originalMap))
            {
                options.Add(biome);
            }
        }

        return options;
    }

    private void UpdateEffectiveMap()
    {
        _dispatcherService.RunOnUIThread(() =>
        {
            var effective = CalculateEffectiveMap(ActiveOriginalMap, _isBiomeOverrideEnabled, _selectedBiome);
            SetEffectiveMap(effective);
        });
    }

    private IBattleMap? CalculateEffectiveMap(IBattleMap? original, bool isBiomeOverrideEnabled, BiomeOption? selectedBiome)
    {
        if (original != null && isBiomeOverrideEnabled &&
            selectedBiome is { IsAvailable: true } &&
            selectedBiome.Id != original.Biome &&
            selectedBiome.Supports(original))
        {
            return _mapGeneration.CreateWithBiome(original, selectedBiome.Id);
        }

        return original;
    }

    private void SetEffectiveMap(IBattleMap? effective, bool requestPreview = true)
    {
        if (ReferenceEquals(_effectiveMap, effective)) return;
        _effectiveMap = effective;
        NotifyPropertyChanged(nameof(Map));
        if (SelectedTabIndex == 1)
        {
            if (requestPreview)
            {
                RequestGeneratedPreview();
            }
        }
        else
        {
            RequestSelectedMapPreview();
        }
    }

    private async Task UpdateMap()
    {
        int generation;
        lock (_mapUpdateSync)
        {
            generation = _mapUpdateGeneration;
        }

        // Cancel any previous update operation
        if (_updateCts is not null)
        {
            await _updateCts.CancelAsync();
            _updateCts?.Dispose();
        }

        _updateCts = new CancellationTokenSource();
        var token = _updateCts.Token;
        CancelGeneratedPreviewRequest();

        try
        {
            var generatedMap = _mapGeneration.Generate(
                MapWidth,
                MapHeight,
                ForestCoverage,
                LightWoodsPercentage,
                RoughCoverage,
                HillCoverage,
                MaxElevation,
                LakeCoverage,
                LakeMaxDepth,
                RiverCount,
                RoadCount);
            if (token.IsCancellationRequested) return;

            IBattleMap? previewTarget = null;
            var previewRequestId = 0;
            var previewToken = CancellationToken.None;
            await _dispatcherService.InvokeOnUIThread(() =>
            {
                if (token.IsCancellationRequested) return;

                GeneratedMap = generatedMap;
                if (SelectedTabIndex == 1)
                {
                    ApplyBiomeSelection(resetOverride: false, requestPreview: false);
                    previewTarget = _effectiveMap ?? generatedMap;
                }
                else
                {
                    previewTarget = generatedMap;
                }

                if (previewTarget != null)
                {
                    previewToken = BeginGeneratedPreviewRequest(out previewRequestId);
                }
            });

            if (token.IsCancellationRequested || previewTarget == null) return;

            await RenderGeneratedPreviewAsync(previewTarget, previewRequestId, previewToken);
        }
        catch (OperationCanceledException)
        {
            // Expected when a newer update cancels this one - ignore gracefully
        }
        finally
        {
            // Only clear the flag if this operation wasn't canceled or superseded
            if (!token.IsCancellationRequested)
            {
                lock (_mapUpdateSync)
                {
                    if (generation == _mapUpdateGeneration)
                    {
                        IsGenerating = false;
                    }
                }
            }
        }
    }

    private void CancelGeneratedPreviewRequest()
    {
        CancellationTokenSource? previous;
        lock (_previewRequestSync)
        {
            previous = _previewCts;
            _previewCts = null;
            Interlocked.Increment(ref _previewRequestId);
        }

        previous?.Cancel();
        previous?.Dispose();
    }

    private CancellationToken BeginGeneratedPreviewRequest(out int requestId)
    {
        var cts = new CancellationTokenSource();
        var token = cts.Token;
        CancellationTokenSource? previous;
        lock (_previewRequestSync)
        {
            previous = _previewCts;
            _previewCts = cts;
            requestId = Interlocked.Increment(ref _previewRequestId);
        }

        previous?.Cancel();
        previous?.Dispose();
        return token;
    }

    internal Task LastGeneratedPreviewTask { get; private set; } = Task.CompletedTask;

    internal Task LastSelectedPreviewTask { get; private set; } = Task.CompletedTask;

    private void RequestGeneratedPreview()
    {
        var map = _effectiveMap ?? GeneratedMap;
        if (map == null) return;

        var token = BeginGeneratedPreviewRequest(out var requestId);

        LastGeneratedPreviewTask = Task.Run(async () =>
        {
            try
            {
                await RenderGeneratedPreviewAsync(map, requestId, token);
            }
            catch (OperationCanceledException)
            {
                // expected
            }
            catch (Exception ex)
            {
                _logger.LogErrorUpdatingMap(ex);
            }
        });
    }

    private void RequestSelectedMapPreview()
    {
        var selected = SelectedMap;
        if (selected == null)
        {
            RestoreSelectedOverridePreview();
            return;
        }

        if (!ShouldOverrideSelectedMap(selected))
        {
            CancelSelectedPreviewRequest();
            RestoreSelectedOverridePreview();
            return;
        }

        if (_pendingInitialPreviews.Contains(selected))
        {
            return;
        }

        StartSelectedMapPreviewRender(selected, _effectiveMap!);
    }

    private async Task RenderAvailablePreviewAsync(MapPreviewItem item)
    {
        await _availableMaps.RenderPreviewAsync(item);
        await _dispatcherService.InvokeOnUIThread(() =>
        {
            _pendingInitialPreviews.Remove(item);
            var stillOwned = !_isDisposed
                && _sourceFilter.AllMaps.Any(candidate => ReferenceEquals(candidate, item));
            if (!stillOwned)
            {
                (item.PreviewImage as IDisposable)?.Dispose();
                item.PreviewImage = null;
                return;
            }

            if (SelectedTabIndex == 0 && ReferenceEquals(SelectedMap, item))
            {
                RequestSelectedMapPreview();
            }
        });
    }

    private bool ShouldOverrideSelectedMap(MapPreviewItem selected)
    {
        return _isBiomeOverrideEnabled
            && _selectedBiome is { IsAvailable: true }
            && _selectedBiome.Id != selected.Map.Biome
            && _effectiveMap != null;
    }

    private void StartSelectedMapPreviewRender(MapPreviewItem selected, IBattleMap map)
    {
        CancelSelectedPreviewRequest();
        var cts = new CancellationTokenSource();
        _selectedPreviewCts = cts;
        var requestId = Interlocked.Increment(ref _selectedPreviewRequestId);
        var token = cts.Token;

        LastSelectedPreviewTask = Task.Run(async () =>
        {
            object? newPreview = null;
            try
            {
                newPreview = await _mapGeneration.RenderPreviewAsync(map, token);
                if (newPreview == null) return;
                if (IsStaleSelectedPreviewRequest(requestId, token))
                {
                    (newPreview as IDisposable)?.Dispose();
                    return;
                }

                _dispatcherService.RunOnUIThread(() => ApplySelectedMapPreview(selected, map.Biome, newPreview, requestId, token));
            }
            catch (OperationCanceledException)
            {
                (newPreview as IDisposable)?.Dispose();
            }
            catch (Exception ex)
            {
                (newPreview as IDisposable)?.Dispose();
                _logger.LogErrorUpdatingMap(ex);
            }
        });
    }

    private bool IsStaleSelectedPreviewRequest(int requestId, CancellationToken token)
    {
        return token.IsCancellationRequested
            || requestId != Volatile.Read(ref _selectedPreviewRequestId);
    }

    private bool IsStaleSelectedPreview(int requestId, MapPreviewItem selected, string biomeId, CancellationToken token)
    {
        return IsStaleSelectedPreviewRequest(requestId, token)
            || !ReferenceEquals(SelectedMap, selected)
            || !(_isBiomeOverrideEnabled && _selectedBiome?.Id == biomeId);
    }

    private void ApplySelectedMapPreview(MapPreviewItem selected, string biomeId, object? newPreview, int requestId, CancellationToken token)
    {
        if (IsStaleSelectedPreview(requestId, selected, biomeId, token))
        {
            (newPreview as IDisposable)?.Dispose();
            return;
        }

        if (!ReferenceEquals(_overridePreviewItem, selected))
        {
            RestoreSelectedOverridePreview();
            _overridePreviewItem = selected;
            _overridePreviewOriginal = selected.PreviewImage;
        }

        var oldDisplayed = selected.PreviewImage as IDisposable;
        selected.PreviewImage = newPreview;
        if (!ReferenceEquals(oldDisplayed, newPreview) && !ReferenceEquals(oldDisplayed, _overridePreviewOriginal))
        {
            oldDisplayed?.Dispose();
        }
    }

    private void CancelSelectedPreviewRequest()
    {
        if (_selectedPreviewCts == null) return;
        _selectedPreviewCts.Cancel();
        _selectedPreviewCts.Dispose();
        _selectedPreviewCts = null;
    }

    private void RestoreSelectedOverridePreview()
    {
        if (_overridePreviewItem == null) return;
        var current = _overridePreviewItem.PreviewImage as IDisposable;
        _overridePreviewItem.PreviewImage = _overridePreviewOriginal;
        if (!ReferenceEquals(current, _overridePreviewOriginal))
        {
            current?.Dispose();
        }
        _overridePreviewItem = null;
        _overridePreviewOriginal = null;
    }

    private async Task RenderGeneratedPreviewAsync(IBattleMap map, int requestId, CancellationToken token)
    {
        var newPreview = await _mapGeneration.RenderPreviewAsync(map, token);
        if (newPreview == null) return;

        if (token.IsCancellationRequested || requestId != Volatile.Read(ref _previewRequestId))
        {
            (newPreview as IDisposable)?.Dispose();
            return;
        }

        await _dispatcherService.InvokeOnUIThread(() => ApplyGeneratedPreview(newPreview, requestId, token));
    }

    private void ApplyGeneratedPreview(object newPreview, int requestId, CancellationToken token)
    {
        if (token.IsCancellationRequested || requestId != Volatile.Read(ref _previewRequestId))
        {
            (newPreview as IDisposable)?.Dispose();
            return;
        }

        var oldPreview = _previewImage as IDisposable;
        PreviewImage = newPreview;
        if (!ReferenceEquals(oldPreview, newPreview))
        {
            oldPreview?.Dispose();
        }
    }

    public void Dispose()
    {
        _isDisposed = true;
        _updateCts?.Cancel();
        _updateCts?.Dispose();
        _updateCts = null;
        CancelGeneratedPreviewRequest();
        CancelSelectedPreviewRequest();
        RestoreSelectedOverridePreview();

        (_previewImage as IDisposable)?.Dispose();
        ClearAvailableMaps();
        _mapUpdateDebouncer.Dispose();
        GC.SuppressFinalize(this);
    }

    private void ClearAvailableMaps()
    {
        AvailableMaps.Clear();
        foreach (var item in _sourceFilter.AllMaps)
        {
            (item.PreviewImage as IDisposable)?.Dispose();
        }
        _sourceFilter.Clear();
        _overridePreviewItem = null;
        _overridePreviewOriginal = null;
        _pendingInitialPreviews.Clear();
        SelectedMap = null;
    }

    private void RebuildVisibleMaps()
    {
        var visibleItems = _sourceFilter.GetVisibleItems();
        AvailableMaps.Clear();
        foreach (var item in visibleItems)
        {
            if (item is MapPreviewItem map)
            {
                map.IsSelected = ReferenceEquals(map, SelectedMap);
            }
            AvailableMaps.Add(item);
        }

        var visibleMaps = visibleItems.OfType<MapPreviewItem>().ToList();
        if (SelectedMap is not null && visibleMaps.Any(item => ReferenceEquals(item, SelectedMap)))
        {
            return;
        }

        if (visibleMaps.Count > 0)
        {
            SelectMap(visibleMaps[0]);
            return;
        }

        SelectedMap = null;
        if (SelectedTabIndex == 0)
        {
            ResetBiomeOverride();
        }
    }
}

