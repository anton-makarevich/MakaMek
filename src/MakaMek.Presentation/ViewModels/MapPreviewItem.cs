using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Models;
using Sanet.MVVM.Core.ViewModels;

namespace Sanet.MakaMek.Presentation.ViewModels;

/// <summary>
/// Represents a pre-existing map available for selection
/// </summary>
public class MapPreviewItem : BindableBase
{
    public required string Name { get; init; }
    public required IBattleMap Map { get; init; }

    public string Source
    {
        get;
        init => field = BattleMapData.NormalizeSource(value);
    } = BattleMapData.DefaultSource;

    public List<HexData>? JoinColumn { get; init; }

    public string DefaultBiome => Map.Biome;

    public string DefaultBiomeName
    {
        get => string.IsNullOrWhiteSpace(field) ? Map.Biome : field;
        set => SetProperty(ref field, value);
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
