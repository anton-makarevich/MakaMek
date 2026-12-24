using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;

namespace Sanet.MakaMek.Presentation.ViewModels.Maps;

/// <summary>
/// A biome choice shown in the map configuration. Unavailable entries represent the active
/// map's default biome when its package is not loaded.
/// </summary>
public sealed class BiomeOption
{
    public BiomeOption(
        string id,
        string name,
        bool isAvailable = true,
        IReadOnlySet<MakaMekTerrains>? supportedTerrains = null)
    {
        Id = id;
        Name = name;
        IsAvailable = isAvailable;
        SupportedTerrains = supportedTerrains;
    }

    public string Id { get; }

    public string Name { get; }

    public bool IsAvailable { get; }

    /// <summary>
    /// Declared terrain support, or <c>null</c> for universal/legacy biomes.
    /// </summary>
    public IReadOnlySet<MakaMekTerrains>? SupportedTerrains { get; }

    /// <summary>
    /// Whether this biome can represent every terrain entry on <paramref name="map"/>.
    /// </summary>
    public bool Supports(IBattleMap map) => map.SupportsTerrains(SupportedTerrains);

    public override string ToString() => Name;
}
