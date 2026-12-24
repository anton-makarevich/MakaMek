using System.Collections.ObjectModel;
using Sanet.Localization;
using Sanet.MakaMek.Map.Data;
using Sanet.MVVM.Core.ViewModels;

namespace Sanet.MakaMek.Presentation.ViewModels.Maps;

/// <summary>
/// Owns the map catalogue source filter state: master map list, source filter options and visibility.
/// </summary>
public sealed class MapSourceFilter : BindableBase
{
    private readonly ILocalizationService _localizationService;
    private readonly List<MapPreviewItem> _allMaps = [];
    private readonly Lock _sync = new();
    private MapSourceFilterOption? _selectedOption;
    private bool _isRebuildingOptions;

    public MapSourceFilter(ILocalizationService localizationService)
    {
        _localizationService = localizationService;
    }

    public ObservableCollection<MapSourceFilterOption> Options { get; } = [];

    public IReadOnlyList<MapPreviewItem> AllMaps => _allMaps;

    public string? SelectedSource => _selectedOption?.Source;

    public MapSourceFilterOption? SelectedOption
    {
        get => _selectedOption;
        set
        {
            if (_isRebuildingOptions) return;
            var normalized = value ?? Options.FirstOrDefault();
            if (Equals(_selectedOption, normalized)) return;
            _selectedOption = normalized;
            NotifyPropertyChanged();
            SelectionChanged?.Invoke();
        }
    }

    public event Action? SelectionChanged;

    public void Clear()
    {
        _allMaps.Clear();
        _isRebuildingOptions = true;
        try
        {
            Options.Clear();
            _selectedOption = null;
        }
        finally
        {
            _isRebuildingOptions = false;
        }
        NotifyPropertyChanged(nameof(SelectedOption));
    }

    public void ReplaceAll(IEnumerable<MapPreviewItem> maps, string? preferredSource)
    {
        lock (_sync)
        {
            _allMaps.Clear();
            _allMaps.AddRange(maps);
            RebuildOptions(preferredSource);
        }
    }

    public void Add(MapPreviewItem item)
    {
        lock (_sync)
        {
            _allMaps.Add(item);
            RebuildOptions(selectedSource: null);
        }
    }

    /// <summary>
    /// Visible catalogue rows for the current filter, with the trailing load-map placeholder sentinel.
    /// </summary>
    public IReadOnlyList<object> GetVisibleItems()
    {
        var selectedSource = SelectedSource;
        IEnumerable<MapPreviewItem> visibleMaps = selectedSource is null
            ? _allMaps
            : _allMaps.Where(item => string.Equals(item.Source, selectedSource, StringComparison.OrdinalIgnoreCase));
        var items = new List<object>();
        items.AddRange(visibleMaps);
        items.Add(new LoadMapPlaceholder());
        return items;
    }

    private void RebuildOptions(string? selectedSource)
    {
        var options = new List<MapSourceFilterOption>
        {
            new(null, _localizationService.GetString("MapConfig_AllSources"))
        };
        var sources = _allMaps
            .Select(item => item.Source)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(source => source, StringComparer.OrdinalIgnoreCase);
        foreach (var source in sources)
        {
            var label = string.Equals(source, BattleMapData.DefaultSource, StringComparison.OrdinalIgnoreCase)
                ? _localizationService.GetString("MapConfig_Source_Custom")
                : source;
            options.Add(new MapSourceFilterOption(source, label));
        }

        var selected = options.FirstOrDefault(option =>
                           string.Equals(option.Source, selectedSource, StringComparison.OrdinalIgnoreCase))
                       ?? options[0];
        _isRebuildingOptions = true;
        try
        {
            Options.Clear();
            foreach (var option in options)
            {
                Options.Add(option);
            }
            _selectedOption = selected;
        }
        finally
        {
            _isRebuildingOptions = false;
        }
        NotifyPropertyChanged(nameof(SelectedOption));
    }
}
