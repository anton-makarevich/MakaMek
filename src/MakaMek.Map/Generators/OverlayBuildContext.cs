using Sanet.MakaMek.Map.Generators.Levels;
using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Map.Generators;

/// <summary>
/// Per-build state shared by overlay factories while <see cref="MapGeneratorBuilder.Build"/>
/// materializes them. A fresh instance is created for every build call.
/// </summary>
internal sealed class OverlayBuildContext(ILevelProvider levelProvider)
{
    public ILevelProvider LevelProvider { get; } = levelProvider;

    public HashSet<HexCoordinates> LakeHexes { get; } = [];

    public HashSet<HexCoordinates> RiverHexes { get; } = [];

    public HashSet<HexCoordinates> WaterHexes => [.. LakeHexes, .. RiverHexes];

    public bool ContainsWater(HexCoordinates coordinates) =>
        LakeHexes.Contains(coordinates) || RiverHexes.Contains(coordinates);

    public void ClearWater(IEnumerable<HexCoordinates> coordinates)
    {
        foreach (var coordinate in coordinates)
        {
            LakeHexes.Remove(coordinate);
            RiverHexes.Remove(coordinate);
        }
    }
}
