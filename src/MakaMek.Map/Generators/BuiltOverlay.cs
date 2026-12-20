using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;

namespace Sanet.MakaMek.Map.Generators;

internal sealed record BuiltOverlay(
    Dictionary<HexCoordinates, int> Patches,
    Func<HexCoordinates, int, Random, Terrain> TerrainSelector,
    bool Additive);
