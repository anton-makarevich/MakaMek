using Sanet.MakaMek.Map.Models;
using Sanet.MVVM.Core.ViewModels;

namespace Sanet.MakaMek.Presentation.ViewModels;

/// <summary>
/// Represents a pre-existing map available for selection
/// </summary>
public class MapPreviewItem : BindableBase
{
    private string? _defaultBiomeName;

    public required string Name { get; init; }
    public required IBattleMap Map { get; init; }

    public string DefaultBiome => Map.Biome;

    public string DefaultBiomeName
    {
        get => string.IsNullOrWhiteSpace(_defaultBiomeName) ? Map.Biome : _defaultBiomeName;
        set => SetProperty(ref _defaultBiomeName, value);
    }

    public object? PreviewImage
    {
        get;
        set => SetProperty(ref field, value);
    }

    public bool IsSelected
    {
        get;
        set => SetProperty(ref field, value);
    }
}
