using Sanet.MakaMek.Map.Exceptions;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;

namespace Sanet.MakaMek.Map.Generators;

/// <summary>
/// Minimal uniform-terrain <see cref="ITerrainGenerator"/> that gives every in-bounds hex the
/// same terrain. Retained as a deliberately small fixture generator for tests and trivial maps;
/// procedural maps are composed through <see cref="MapGeneratorBuilder"/>.
/// </summary>
public class SingleTerrainGenerator : ITerrainGenerator
{
    private readonly int _width;
    private readonly int _height;
    private readonly Terrain _terrain;

    public SingleTerrainGenerator(int width, int height, Terrain terrain)
    {
        MapDimensionValidator.Validate(width, height);

        _width = width;
        _height = height;
        _terrain = terrain;
    }

    public Hex Generate(HexCoordinates coordinates)
    {
        if (!coordinates.IsWithinBounds(_width, _height))
        {
            throw new HexOutsideOfMapBoundariesException(coordinates, _width, _height);
        }
        
        return new Hex(coordinates).WithTerrain(_terrain);
    }
}
