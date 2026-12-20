using Sanet.MakaMek.Map.Exceptions;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;

namespace Sanet.MakaMek.Map.Generators;

public class AlternatingRowsGenerator : ITerrainGenerator
{
    private readonly int _width;
    private readonly int _height;
    private readonly Terrain _evenTerrain;
    private readonly Terrain _oddTerrain;

    public AlternatingRowsGenerator(int width, int height, Terrain evenTerrain, Terrain oddTerrain)
    {
        MapDimensionValidator.Validate(width, height);

        _width = width;
        _height = height;
        _evenTerrain = evenTerrain;
        _oddTerrain = oddTerrain;
    }

    public Hex Generate(HexCoordinates coordinates)
    {
        if (!coordinates.IsWithinBounds(_width, _height))
        {
            throw new HexOutsideOfMapBoundariesException(coordinates, _width, _height);
        }
        
        return new Hex(coordinates)
            .WithTerrain(coordinates.R % 2 == 0 ? _evenTerrain : _oddTerrain);
    }
}
