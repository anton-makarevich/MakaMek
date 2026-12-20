namespace Sanet.MakaMek.Map.Models.Terrains;

public static class TerrainExtensions
{
    internal static IReadOnlyList<MakaMekTerrains> RoadSurfaceTerrains { get; } =
        [MakaMekTerrains.Road, MakaMekTerrains.Pavement, MakaMekTerrains.Bridge];

    extension(Terrain terrain)
    {
        /// <summary>
        /// Whether this terrain provides a road/paved/bridge travel surface on the given hex surface.
        /// </summary>
        public bool IsRoadSurface(HexSurface surface) => (terrain.Id, surface) switch
        {
            (MakaMekTerrains.Road, HexSurface.Ground) => true,
            (MakaMekTerrains.Pavement, HexSurface.Ground) => true,
            (MakaMekTerrains.Bridge, HexSurface.Bridge) => true,
            _ => false
        };

        /// <summary>
        /// Whether this terrain's movement cost applies when entering on the given surface.
        /// </summary>
        public bool AppliesToSurface(HexSurface surface) => (terrain.Id, surface) switch
        {
            (MakaMekTerrains.Water, HexSurface.Bridge) => false,
            (MakaMekTerrains.Bridge, HexSurface.Ground) => false,
            _ => true
        };
    }
}
