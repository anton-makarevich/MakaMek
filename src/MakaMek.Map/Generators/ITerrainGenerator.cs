using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Map.Generators;

/// <summary>
/// Contract for a terrain generator consumed by <c>BattleMapFactory</c>. Procedural maps are
/// produced by <see cref="MapGeneratorBuilder.Build"/>.
/// </summary>
public interface ITerrainGenerator
{
    /// <summary>
    /// Generates terrain for a hex at the given coordinates
    /// </summary>
    Hex Generate(HexCoordinates coordinates);
}
