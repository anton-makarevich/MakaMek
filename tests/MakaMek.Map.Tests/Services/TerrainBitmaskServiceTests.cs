using Sanet.MakaMek.Map.Factories;
using NSubstitute;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Map.Services;
using Shouldly;

namespace Sanet.MakaMek.Map.Tests.Services;

public class TerrainBitmaskServiceTests
{
    private readonly TerrainBitmaskService _sut = new();

    private static void SetupNeighborsByBitmask(
        IHexMapReader map,
        HexCoordinates centerCoords,
        IEnumerable<HexDirection> directions,
        MakaMekTerrains terrain)
    {
        foreach (var direction in directions)
        {
            var neighborCoords = centerCoords.GetNeighbour(direction);
            var neighborHex = CreateHexWithTerrain(terrain);
            map.GetHex(neighborCoords).Returns(neighborHex);
        }
    }

    [Fact]
    public void ComputeRawBitmask_NoNeighborsWithTerrain_ReturnsZero()
    {
        // Arrange
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);
        var directions = HexDirectionExtensions.AllDirections;

        SetupNeighborsByBitmask(map, centerCoords, directions, MakaMekTerrains.Clear);

        // Act
        var result = _sut.ComputeRawBitmask(map, centerCoords, MakaMekTerrains.Water);

        // Assert
        result.ShouldBe((byte)0);
    }

    [Fact]
    public void ComputeRawBitmask_AllNeighborsWithTerrain_ReturnsAllBitsSet()
    {
        // Arrange
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);
        var directions = HexDirectionExtensions.AllDirections;

        SetupNeighborsByBitmask(map, centerCoords, directions, MakaMekTerrains.Water);

        // Act
        var result = _sut.ComputeRawBitmask(map, centerCoords, MakaMekTerrains.Water);

        // Assert
        result.ShouldBe((byte)0b111111); // All 6 bits set
    }

    [Fact]
    public void ComputeBoundaryMask_SingleHex_ReturnsAllBitsSet()
    {
        var centerCoords = new HexCoordinates(3, 3);
        var coordinatesSet = new HashSet<HexCoordinates> { centerCoords };

        var result = _sut.ComputeBoundaryMask(centerCoords, coordinatesSet);

        result.ShouldBe((byte)0b111111);
    }

    [Fact]
    public void ComputeBoundaryMask_InteriorHex_ReturnsZero()
    {
        var centerCoords = new HexCoordinates(3, 3);
        var coordinatesSet = new HashSet<HexCoordinates> { centerCoords };
        foreach (var direction in HexDirectionExtensions.AllDirections)
        {
            coordinatesSet.Add(centerCoords.GetNeighbour(direction));
        }

        var result = _sut.ComputeBoundaryMask(centerCoords, coordinatesSet);

        result.ShouldBe((byte)0);
    }

    [Fact]
    public void ComputeBoundaryMask_MultiHexCluster_SetsOnlyOuterEdges()
    {
        var centerCoords = new HexCoordinates(3, 3);
        var topCoords = centerCoords.GetNeighbour(HexDirection.Top);
        var topRightCoords = centerCoords.GetNeighbour(HexDirection.TopRight);
        var coordinatesSet = new HashSet<HexCoordinates>
        {
            centerCoords,
            topCoords,
            topRightCoords
        };

        var centerMask = _sut.ComputeBoundaryMask(centerCoords, coordinatesSet);
        var topMask = _sut.ComputeBoundaryMask(topCoords, coordinatesSet);
        var topRightMask = _sut.ComputeBoundaryMask(topRightCoords, coordinatesSet);

        centerMask.ShouldBe((byte)0b111100);
        topMask.ShouldBe((byte)0b110011);
        topRightMask.ShouldBe((byte)0b001111);
    }

    [Fact]
    public void ComputeRawBitmask_SingleNeighborInTopDirection_SetsBit0()
    {
        // Arrange
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);
        var directions = HexDirectionExtensions.AllDirections;

        foreach (var direction in directions)
        {
            var terrainType = direction == HexDirection.Top ? MakaMekTerrains.Water : MakaMekTerrains.Clear;
            SetupNeighborsByBitmask(map, centerCoords, [direction], terrainType);
        }

        // Act
        var result = _sut.ComputeRawBitmask(map, centerCoords, MakaMekTerrains.Water);

        // Assert
        result.ShouldBe((byte)0b000001); // Only bit 0 set
    }

    [Fact]
    public void ComputeRawBitmask_SingleNeighborInTopLeftDirection_SetsBit5()
    {
        // Arrange
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);
        var directions = HexDirectionExtensions.AllDirections;

        foreach (var direction in directions)
        {
            var terrainType = direction == HexDirection.TopLeft ? MakaMekTerrains.Water : MakaMekTerrains.Clear;
            SetupNeighborsByBitmask(map, centerCoords, [direction], terrainType);
        }

        // Act
        var result = _sut.ComputeRawBitmask(map, centerCoords, MakaMekTerrains.Water);

        // Assert
        result.ShouldBe((byte)0b100000); // Only bit 5 set
    }

    [Fact]
    public void ComputeRawBitmask_MultipleNeighborsWithTerrain_SetsCorrectBits()
    {
        // Arrange
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);
        var directions = HexDirectionExtensions.AllDirections;

        // Top (0), BottomRight (2), and BottomLeft (4) have water
        const byte expectedMask = 1 << 0 | 1 << 2 | 1 << 4; // 0b010101

        foreach (var direction in directions)
        {
            var hasWater = direction is HexDirection.Top or HexDirection.BottomRight or HexDirection.BottomLeft;
            var terrainType = hasWater ? MakaMekTerrains.Water : MakaMekTerrains.Clear;
            SetupNeighborsByBitmask(map, centerCoords, [direction], terrainType);
        }

        // Act
        var result = _sut.ComputeRawBitmask(map, centerCoords, MakaMekTerrains.Water);

        // Assert
        result.ShouldBe(expectedMask);
    }

    [Fact]
    public void ComputeRawBitmask_NullNeighbor_DoesNotSetBit()
    {
        // Arrange
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);
        var directions = HexDirectionExtensions.AllDirections;

        // Top neighbor is null (out of bounds)
        var topCoords = centerCoords.GetNeighbour(HexDirection.Top);
        map.GetHex(topCoords).Returns((Hex?)null);

        // Other neighbors have water
        foreach (var direction in directions.Where(d => d != HexDirection.Top))
        {
            SetupNeighborsByBitmask(map, centerCoords, [direction], MakaMekTerrains.Water);
        }

        // Act
        var result = _sut.ComputeRawBitmask(map, centerCoords, MakaMekTerrains.Water);

        // Assert
        result.ShouldBe((byte)0b111110); // Bits 1-5 set, bit 0 not set
    }

    [Fact]
    public void ComputeRawBitmask_NeighborWithoutRequestedTerrain_DoesNotSetBit()
    {
        // Arrange
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);
        var directions = HexDirectionExtensions.AllDirections;

        SetupNeighborsByBitmask(map, centerCoords, directions, MakaMekTerrains.LightWoods);

        // Act
        var result = _sut.ComputeRawBitmask(map, centerCoords, MakaMekTerrains.Water);

        // Assert
        result.ShouldBe((byte)0);
    }

    [Fact]
    public void ComputeRawBitmask_DifferentTerrainType_DoesNotSetBits()
    {
        // Arrange
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);
        var directions = HexDirectionExtensions.AllDirections;

        SetupNeighborsByBitmask(map, centerCoords, directions, MakaMekTerrains.Water);

        // Act
        var result = _sut.ComputeRawBitmask(map, centerCoords, MakaMekTerrains.LightWoods);

        // Assert
        result.ShouldBe((byte)0);
    }

    [Fact]
    public void ComputeCanonicalBitmask_AllBitsZero_ReturnsZeroWithZeroRotation()
    {
        // Arrange
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);
        var directions = HexDirectionExtensions.AllDirections;

        SetupNeighborsByBitmask(map, centerCoords, directions, MakaMekTerrains.Clear);

        // Act
        var result = _sut.ComputeCanonicalBitmask(map, centerCoords, MakaMekTerrains.Water);

        // Assert
        result.CanonicalMask.ShouldBe((byte)0);
        result.RotationSteps.ShouldBe(0);
    }

    [Fact]
    public void ComputeCanonicalBitmask_AllBitsSet_ReturnsAllBitsWithZeroRotation()
    {
        // Arrange
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);
        var directions = HexDirectionExtensions.AllDirections;

        SetupNeighborsByBitmask(map, centerCoords, directions, MakaMekTerrains.Water);

        // Act
        var result = _sut.ComputeCanonicalBitmask(map, centerCoords, MakaMekTerrains.Water);

        // Assert
        result.CanonicalMask.ShouldBe((byte)0b111111);
        result.RotationSteps.ShouldBe(0);
    }

    [Fact]
    public void ComputeCanonicalBitmask_SingleBitAlreadyLowest_ReturnsSameMaskWithZeroRotation()
    {
        // Arrange
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);
        var directions = HexDirectionExtensions.AllDirections;

        foreach (var direction in directions)
        {
            var terrainType = direction == HexDirection.Top ? MakaMekTerrains.Water : MakaMekTerrains.Clear;
            SetupNeighborsByBitmask(map, centerCoords, [direction], terrainType);
        }

        // Act
        var result = _sut.ComputeCanonicalBitmask(map, centerCoords, MakaMekTerrains.Water);

        // Assert
        result.CanonicalMask.ShouldBe((byte)0b000001);
        result.RotationSteps.ShouldBe(0);
    }

    [Fact]
    public void ComputeCanonicalBitmask_SingleBitAtPosition2_RotatesToPosition0()
    {
        // Arrange
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);
        var directions = HexDirectionExtensions.AllDirections;

        foreach (var direction in directions)
        {
            var terrainType = direction == HexDirection.BottomRight ? MakaMekTerrains.Water : MakaMekTerrains.Clear;
            SetupNeighborsByBitmask(map, centerCoords, [direction], terrainType);
        }

        // Act
        var result = _sut.ComputeCanonicalBitmask(map, centerCoords, MakaMekTerrains.Water);

        // Assert
        result.CanonicalMask.ShouldBe((byte)0b000001);
        result.RotationSteps.ShouldBe(4); // Rotated 4 steps clockwise
    }

    [Fact]
    public void ComputeCanonicalBitmask_SingleBitAtTopLeft_RotatesToTop()
    {
        // Arrange
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);
        var directions = HexDirectionExtensions.AllDirections;

        foreach (var direction in directions)
        {
            var terrainType = direction == HexDirection.TopLeft ? MakaMekTerrains.Water : MakaMekTerrains.Clear;
            SetupNeighborsByBitmask(map, centerCoords, [direction], terrainType);
        }

        // Act
        var result = _sut.ComputeCanonicalBitmask(map, centerCoords, MakaMekTerrains.Water);

        // Assert
        // Only TopLeft (position 5) has water (0b100000)
        // RotateMask formula: ((mask << steps) | (mask >> (6-steps))) & 0x3F
        // rot1: bit 5 wraps to bit 0 via the right-shift wrap: (0>>5)=1, so result = 0b000001
        // 0b000001 (1) is already the lowest value, so rotation 1 wins
        result.CanonicalMask.ShouldBe((byte)0b000001);
        result.RotationSteps.ShouldBe(1);
    }

    [Fact]
    public void ComputeCanonicalBitmask_AdjacentPairAlreadyCanonical_ReturnsSameWithZeroRotation()
    {
        // Arrange
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);
        var directions = HexDirectionExtensions.AllDirections;

        // Top (0) and TopRight (1) have water: 0b000011
        // This is already the lowest rotation
        foreach (var direction in directions)
        {
            var terrainType = direction is HexDirection.Top or HexDirection.TopRight
                ? MakaMekTerrains.Water
                : MakaMekTerrains.Clear;
            SetupNeighborsByBitmask(map, centerCoords, [direction], terrainType);
        }

        // Act
        var result = _sut.ComputeCanonicalBitmask(map, centerCoords, MakaMekTerrains.Water);

        // Assert
        result.CanonicalMask.ShouldBe((byte)0b000011);
        result.RotationSteps.ShouldBe(0);
    }

    [Fact]
    public void ComputeCanonicalBitmask_AdjacentPairNotCanonical_RotatesToLowest()
    {
        // Arrange
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);
        var directions = HexDirectionExtensions.AllDirections;

        // BottomRight (2) and Bottom (3) have water: 0b001100
        // rot1: 0b011000 (24), rot2: 0b110000 (48), rot3: 0b100001 (33), rot4: 0b000011 (3)
        // Lowest is 3 at rotation 4
        foreach (var direction in directions)
        {
            var terrainType = direction is HexDirection.BottomRight or HexDirection.Bottom
                ? MakaMekTerrains.Water
                : MakaMekTerrains.Clear;
            SetupNeighborsByBitmask(map, centerCoords, [direction], terrainType);
        }

        // Act
        var result = _sut.ComputeCanonicalBitmask(map, centerCoords, MakaMekTerrains.Water);

        // Assert
        result.CanonicalMask.ShouldBe((byte)0b000011);
        result.RotationSteps.ShouldBe(4);
    }

    [Fact]
    public void ComputeCanonicalBitmask_AlternatingPattern_ReturnsCorrectCanonical()
    {
        // Arrange
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);
        var directions = HexDirectionExtensions.AllDirections;

        // Positions 0, 2, 4 have water: 0b010101
        // This pattern has rotational symmetry - rotating by 2 gives the same pattern
        // 0b010101 (21), rot1: 0b101010 (42), rot2: 0b010101 (21), etc.
        // Lowest is 0b010101 (21) at rotation 0
        foreach (var direction in directions)
        {
            var terrainType = (int)direction % 2 == 0 ? MakaMekTerrains.Water : MakaMekTerrains.Clear;
            SetupNeighborsByBitmask(map, centerCoords, [direction], terrainType);
        }

        // Act
        var result = _sut.ComputeCanonicalBitmask(map, centerCoords, MakaMekTerrains.Water);

        // Assert
        result.CanonicalMask.ShouldBe((byte)0b010101);
        result.RotationSteps.ShouldBe(0);
    }

    [Fact]
    public void ComputeCanonicalBitmask_AlternatingPatternOffset_ReturnsCanonicalFromOffset()
    {
        // Arrange
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);
        var directions = HexDirectionExtensions.AllDirections;

        // Positions 1, 3, 5 have water: 0b101010
        // Should rotate 1 step to become 0b010101
        foreach (var direction in directions)
        {
            var terrainType = (int)direction % 2 == 1 ? MakaMekTerrains.Water : MakaMekTerrains.Clear;
            SetupNeighborsByBitmask(map, centerCoords, [direction], terrainType);
        }

        // Act
        var result = _sut.ComputeCanonicalBitmask(map, centerCoords, MakaMekTerrains.Water);

        // Assert
        result.CanonicalMask.ShouldBe((byte)0b010101);
        result.RotationSteps.ShouldBe(1);
    }

    [Fact]
    public void ComputeCanonicalBitmask_ThreeConsecutiveBits_ReturnsLowestRotation()
    {
        // Arrange
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);
        var directions = HexDirectionExtensions.AllDirections;

        // Positions 3, 4, 5 have water: 0b111000
        // rot1: 0b011100 (28), rot2: 0b001110 (14), rot3: 0b000111 (7)
        // Lowest is 7 at rotation 3
        foreach (var direction in directions)
        {
            var terrainType = direction is HexDirection.Bottom or HexDirection.BottomLeft or HexDirection.TopLeft
                ? MakaMekTerrains.Water
                : MakaMekTerrains.Clear;
            SetupNeighborsByBitmask(map, centerCoords, [direction], terrainType);
        }

        // Act
        var result = _sut.ComputeCanonicalBitmask(map, centerCoords, MakaMekTerrains.Water);

        // Assert
        result.CanonicalMask.ShouldBe((byte)0b000111);
        result.RotationSteps.ShouldBe(3);
    }

    [Fact]
    public void ComputeRawBitmask_AllNeighborsNull_ReturnsZero()
    {
        // Arrange
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(0, 0);
        var directions = HexDirectionExtensions.AllDirections;

        // All neighbors are null (map boundaries)
        foreach (var direction in directions)
        {
            var neighborCoords = centerCoords.GetNeighbour(direction);
            map.GetHex(neighborCoords).Returns((Hex?)null);
        }

        // Act
        var result = _sut.ComputeRawBitmask(map, centerCoords, MakaMekTerrains.Water);

        // Assert
        result.ShouldBe((byte)0);
    }

    [Fact]
    public void ComputeCanonicalBitmask_SingleBitAtVariousPositions_CanonicalizesCorrectly()
    {
        // Test that a single bit at any position canonicalizes to 0b000001
        for (var position = 0; position < 6; position++)
        {
            // Arrange
            var map = Substitute.For<IHexMapReader>();
            var centerCoords = new HexCoordinates(5, 5);
            var directions = HexDirectionExtensions.AllDirections;

            foreach (var direction in directions)
            {
                var terrainType = (int)direction == position ? MakaMekTerrains.Water : MakaMekTerrains.Clear;
                SetupNeighborsByBitmask(map, centerCoords, [direction], terrainType);
            }

            // Act
            var result = _sut.ComputeCanonicalBitmask(map, centerCoords, MakaMekTerrains.Water);

            // Assert
            result.CanonicalMask.ShouldBe((byte)0b000001, $"Failed for position {position}");
            var expectedRotation = (6 - position) % 6;
            result.RotationSteps.ShouldBe(expectedRotation, $"Failed for position {position}");
        }
    }

    [Fact]
    public void ComputeCanonicalBitmask_TwoBitsWithGap_ReturnsLowestRotation()
    {
        // Arrange
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);
        var directions = HexDirectionExtensions.AllDirections;

        // Positions 0 and 3 have water (opposite): 0b001001
        // rot1: 0b100100 (36), rot2: 0b010010 (18), rot3: 0b001001 (9)
        // This has rotational symmetry of 3, lowest is 9 at rotation 0
        foreach (var direction in directions)
        {
            var terrainType = direction is HexDirection.Top or HexDirection.Bottom
                ? MakaMekTerrains.Water
                : MakaMekTerrains.Clear;
            SetupNeighborsByBitmask(map, centerCoords, [direction], terrainType);
        }

        // Act
        var result = _sut.ComputeCanonicalBitmask(map, centerCoords, MakaMekTerrains.Water);

        // Assert
        result.CanonicalMask.ShouldBe((byte)0b001001);
        result.RotationSteps.ShouldBe(0);
    }

    [Fact]
    public void ComputeCanonicalBitmask_TwoBitsAdjacentNotCanonical_RotatesCorrectly()
    {
        // Arrange
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);
        var directions = HexDirectionExtensions.AllDirections;

        // Positions 4 and 5 have water: 0b110000
        // rot1: (96|1)&63=33, rot2: (192|3)&63=3, rot3: 6, rot4: 12, rot5: 24
        // Lowest is 3 (0b000011) at rotation 2
        foreach (var direction in directions)
        {
            var terrainType = direction is HexDirection.BottomLeft or HexDirection.TopLeft
                ? MakaMekTerrains.Water
                : MakaMekTerrains.Clear;
            SetupNeighborsByBitmask(map, centerCoords, [direction], terrainType);
        }

        // Act
        var result = _sut.ComputeCanonicalBitmask(map, centerCoords, MakaMekTerrains.Water);

        // Assert
        result.CanonicalMask.ShouldBe((byte)0b000011);
        result.RotationSteps.ShouldBe(2);
    }

    private static Hex CreateHexWithTerrain(MakaMekTerrains terrainType, int? level = null)
    {
        var hex = new Hex(new HexCoordinates(0, 0));
        if (level.HasValue) hex.Level = level.Value;
        Terrain terrain = terrainType switch
        {
            MakaMekTerrains.Clear => new ClearTerrain(),
            MakaMekTerrains.LightWoods => new LightWoodsTerrain(),
            MakaMekTerrains.HeavyWoods => new HeavyWoodsTerrain(),
            MakaMekTerrains.Rough => new RoughTerrain(),
            MakaMekTerrains.Water => new WaterTerrain(),
            MakaMekTerrains.Road => new RoadTerrain(),
            MakaMekTerrains.Pavement => new PavementTerrain(),
            MakaMekTerrains.Bridge => new BridgeTerrain(),
            _ => throw new ArgumentOutOfRangeException(nameof(terrainType))
        };

        hex.AddTerrain(terrain);
        return hex;
    }

    [Fact]
    public void CanonicalizeRawMask_ZeroMask_ReturnsZeroWithNoRotation()
    {
        var result = _sut.CanonicalizeRawMask(0);

        result.CanonicalMask.ShouldBe((byte)0);
        result.RotationSteps.ShouldBe(0);
    }

    [Fact]
    public void CanonicalizeRawMask_AllBitsSet_ReturnsAllBitsWithNoRotation()
    {
        var result = _sut.CanonicalizeRawMask(0b111111);

        result.CanonicalMask.ShouldBe((byte)0b111111);
        result.RotationSteps.ShouldBe(0);
    }

    [Fact]
    public void CanonicalizeRawMask_SingleBitAtPosition0_ReturnsSameNoRotation()
    {
        var result = _sut.CanonicalizeRawMask(0b000001);

        result.CanonicalMask.ShouldBe((byte)0b000001);
        result.RotationSteps.ShouldBe(0);
    }

    [Fact]
    public void CanonicalizeRawMask_SingleBitAtPosition2_RotatesToPosition0()
    {
        var result = _sut.CanonicalizeRawMask(0b000100);

        result.CanonicalMask.ShouldBe((byte)0b000001);
        result.RotationSteps.ShouldBe(4);
    }

    [Fact]
    public void CanonicalizeRawMask_SingleBitAtPosition5_RotatesToPosition0()
    {
        var result = _sut.CanonicalizeRawMask(0b100000);

        result.CanonicalMask.ShouldBe((byte)0b000001);
        result.RotationSteps.ShouldBe(1);
    }

    [Fact]
    public void CanonicalizeRawMask_AdjacentPairAlreadyCanonical_ReturnsSameNoRotation()
    {
        var result = _sut.CanonicalizeRawMask(0b000011);

        result.CanonicalMask.ShouldBe((byte)0b000011);
        result.RotationSteps.ShouldBe(0);
    }

    [Fact]
    public void CanonicalizeRawMask_AdjacentPairNotCanonical_RotatesToLowest()
    {
        var result = _sut.CanonicalizeRawMask(0b001100);

        result.CanonicalMask.ShouldBe((byte)0b000011);
        result.RotationSteps.ShouldBe(4);
    }

    [Fact]
    public void CanonicalizeRawMask_AlternatingPattern_ReturnsSame()
    {
        var result = _sut.CanonicalizeRawMask(0b010101);

        result.CanonicalMask.ShouldBe((byte)0b010101);
        result.RotationSteps.ShouldBe(0);
    }

    [Fact]
    public void CanonicalizeRawMask_AlternatingPatternOffset_RotatesToCanonical()
    {
        var result = _sut.CanonicalizeRawMask(0b101010);

        result.CanonicalMask.ShouldBe((byte)0b010101);
        result.RotationSteps.ShouldBe(1);
    }

    [Fact]
    public void CanonicalizeRawMask_TwoOppositeBits_ReturnsLowestRotation()
    {
        var result = _sut.CanonicalizeRawMask(0b001001);

        result.CanonicalMask.ShouldBe((byte)0b001001);
        result.RotationSteps.ShouldBe(0);
    }

    [Fact]
    public void CanonicalizeRawMask_ThreeConsecutiveBits_RotatesToLowest()
    {
        var result = _sut.CanonicalizeRawMask(0b111000);

        result.CanonicalMask.ShouldBe((byte)0b000111);
        result.RotationSteps.ShouldBe(3);
    }

    [Fact]
    public void ComputeRawBitmask_WithRoadFilter_ConnectedNeighbor_SetsBit()
    {
        // Arrange
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);
        var directions = HexDirectionExtensions.AllDirections;

        var centerHex = CreateHexWithTerrain(MakaMekTerrains.Road, level: 3);
        map.GetHex(centerCoords).Returns(centerHex);

        foreach (var direction in directions)
        {
            var neighborCoords = centerCoords.GetNeighbour(direction);
            var neighborHex = direction == HexDirection.Top
                ? CreateHexWithTerrain(MakaMekTerrains.Road, level: 3)
                : CreateHexWithTerrain(MakaMekTerrains.Clear);
            map.GetHex(neighborCoords).Returns(neighborHex);
        }

        Func<Hex, Hex, bool> filter = (current, neighbor) => current.CanRoadConnectTo(neighbor);

        // Act
        var result = _sut.ComputeRawBitmask(map, centerCoords, MakaMekTerrains.Road, filter);

        // Assert
        result.ShouldBe((byte)0b000001);
    }

    [Fact]
    public void ComputeRawBitmask_WithRoadFilter_LevelDifferenceTooLarge_DoesNotSetBit()
    {
        // Arrange
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);
        var directions = HexDirectionExtensions.AllDirections;

        var centerHex = CreateHexWithTerrain(MakaMekTerrains.Road, level: 2);
        map.GetHex(centerCoords).Returns(centerHex);

        foreach (var direction in directions)
        {
            var neighborCoords = centerCoords.GetNeighbour(direction);
            var neighborHex = direction == HexDirection.Top
                ? CreateHexWithTerrain(MakaMekTerrains.Road, level: 0)
                : CreateHexWithTerrain(MakaMekTerrains.Clear);
            map.GetHex(neighborCoords).Returns(neighborHex);
        }

        Func<Hex, Hex, bool> filter = (current, neighbor) => current.CanRoadConnectTo(neighbor);

        // Act
        var result = _sut.ComputeRawBitmask(map, centerCoords, MakaMekTerrains.Road, filter);

        // Assert
        result.ShouldBe((byte)0);
    }

    [Fact]
    public void ComputeCanonicalBitmask_WithRoadFilter_ConnectedNeighbor_CanonicalizesCorrectly()
    {
        // Arrange
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);
        var directions = HexDirectionExtensions.AllDirections;

        var centerHex = CreateHexWithTerrain(MakaMekTerrains.Road, level: 1);
        map.GetHex(centerCoords).Returns(centerHex);

        foreach (var direction in directions)
        {
            var neighborCoords = centerCoords.GetNeighbour(direction);
            var neighborHex = direction == HexDirection.Top
                ? CreateHexWithTerrain(MakaMekTerrains.Road, level: 1)
                : CreateHexWithTerrain(MakaMekTerrains.Clear);
            map.GetHex(neighborCoords).Returns(neighborHex);
        }

        Func<Hex, Hex, bool> filter = (current, neighbor) => current.CanRoadConnectTo(neighbor);

        // Act
        var result = _sut.ComputeCanonicalBitmask(map, centerCoords, MakaMekTerrains.Road, filter);

        // Assert
        result.CanonicalMask.ShouldBe((byte)0b000001);
        result.RotationSteps.ShouldBe(0);
    }

    [Fact]
    public void ComputeRawBitmask_NonRoadTerrain_NullFilter_BehavesSameAsNoFilter()
    {
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);
        var directions = HexDirectionExtensions.AllDirections;

        var centerHex = CreateHexWithTerrain(MakaMekTerrains.Water);
        map.GetHex(centerCoords).Returns(centerHex);

        SetupNeighborsByBitmask(map, centerCoords, directions, MakaMekTerrains.Water);

        var result = _sut.ComputeRawBitmask(map, centerCoords, MakaMekTerrains.Water, null);

        result.ShouldBe((byte)0b111111);
    }

    [Fact]
    public void ComputeCanonicalBitmask_NonRoadTerrain_NullFilter_BehavesSameAsNoFilter()
    {
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);
        var directions = HexDirectionExtensions.AllDirections;

        SetupNeighborsByBitmask(map, centerCoords, directions, MakaMekTerrains.Water);

        var result = _sut.ComputeCanonicalBitmask(map, centerCoords, MakaMekTerrains.Water, null);

        result.CanonicalMask.ShouldBe((byte)0b111111);
        result.RotationSteps.ShouldBe(0);
    }

    [Fact]
    public void ComputeRawBitmask_WithRoadFilter_DefaultParameter_DoesNotFilter()
    {
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);
        var directions = HexDirectionExtensions.AllDirections;

        SetupNeighborsByBitmask(map, centerCoords, directions, MakaMekTerrains.Road);

        var result = _sut.ComputeRawBitmask(map, centerCoords, MakaMekTerrains.Road);

        result.ShouldBe((byte)0b111111);
    }

    [Theory]
    [InlineData(0b000001, 0)]
    [InlineData(0b000010, 5)]
    [InlineData(0b000100, 4)]
    [InlineData(0b001000, 3)]
    [InlineData(0b010000, 2)]
    [InlineData(0b100000, 1)]
    public void CanonicalizeRawMask_SingleBitAtAnyPosition_CanonicalizesToPosition0(byte mask, int expectedRotation)
    {
        var result = _sut.CanonicalizeRawMask(mask);

        result.CanonicalMask.ShouldBe((byte)0b000001);
        result.RotationSteps.ShouldBe(expectedRotation);
    }

    [Fact]
    public void CanonicalBitmaskResult_InvalidMask_Throws()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => _ = new CanonicalBitmaskResult(0b0100_0000, 0));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(6)]
    public void CanonicalBitmaskResult_InvalidRotation_Throws(int steps)
    {
        Should.Throw<ArgumentOutOfRangeException>(() => _ = new CanonicalBitmaskResult(0, steps));
    }

    [Fact]
    public void ComputeRawBitmask_NullCurrentHexWithFilter_NoBitsSet()
    {
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);

        // currentHex is null (out of bounds or not found)
        map.GetHex(centerCoords).Returns((Hex?)null);

        // All neighbors have the matching terrain
        foreach (var direction in HexDirectionExtensions.AllDirections)
        {
            var neighborCoords = centerCoords.GetNeighbour(direction);
            var neighborHex = CreateHexWithTerrain(MakaMekTerrains.Road);
            map.GetHex(neighborCoords).Returns(neighborHex);
        }

        Func<Hex, Hex, bool> filter = (current, neighbor) => true;

        var result = _sut.ComputeRawBitmask(map, centerCoords, MakaMekTerrains.Road, filter);

        result.ShouldBe((byte)0);
    }

    // ── CreateHexRenderData ──────────────────────────────────────────────────

    [Fact]
    public void CreateHexRenderData_ReturnsEdgesFromMap()
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(3, 3);
        var coord = new HexCoordinates(2, 2);
        map.AddHex(new Hex(coord));

        var result = _sut.CreateHexRenderData(map, coord);

        result.Edges.ShouldNotBeEmpty();
        result.Hex.Coordinates.ShouldBe(coord);
    }

    [Fact]
    public void CreateHexRenderData_NoWaterTerrain_WaterBitmaskIsNull()
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(3, 3);
        var coord = new HexCoordinates(2, 2);
        map.AddHex(new Hex(coord));

        var result = _sut.CreateHexRenderData(map, coord);

        result.WaterBitmask.ShouldBeNull();
    }

    [Fact]
    public void CreateHexRenderData_WithWaterTerrain_WaterBitmaskIsNotNull()
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(3, 3);
        var coord = new HexCoordinates(2, 2);
        var hex = new Hex(coord);
        hex.AddTerrain(new WaterTerrain());
        map.AddHex(hex);

        var result = _sut.CreateHexRenderData(map, coord);

        result.WaterBitmask.ShouldNotBeNull();
    }

    [Fact]
    public void CreateHexRenderData_NoRoadOrBridge_RoadBitmaskIsNull()
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(3, 3);
        var coord = new HexCoordinates(2, 2);
        map.AddHex(new Hex(coord));

        var result = _sut.CreateHexRenderData(map, coord);

        result.RoadBitmask.ShouldBeNull();
    }

    [Fact]
    public void CreateHexRenderData_WithRoadTerrain_RoadBitmaskIsNotNull()
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(3, 3);
        var coord = new HexCoordinates(2, 2);
        var hex = new Hex(coord);
        hex.AddTerrain(new RoadTerrain());
        map.AddHex(hex);

        var result = _sut.CreateHexRenderData(map, coord);

        result.RoadBitmask.ShouldNotBeNull();
    }

    [Fact]
    public void CreateHexRenderData_WithBridgeTerrain_RoadBitmaskIsNotNull()
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(3, 3);
        var coord = new HexCoordinates(2, 2);
        var hex = new Hex(coord);
        hex.AddTerrain(new BridgeTerrain());
        map.AddHex(hex);

        var result = _sut.CreateHexRenderData(map, coord);

        result.RoadBitmask.ShouldNotBeNull();
    }

    [Fact]
    public void CreateHexRenderData_WithPavementTerrain_RoadBitmaskIsNotNull()
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(3, 3);
        var coord = new HexCoordinates(2, 2);
        var hex = new Hex(coord);
        hex.AddTerrain(new PavementTerrain());
        map.AddHex(hex);

        var result = _sut.CreateHexRenderData(map, coord);

        result.RoadBitmask.ShouldNotBeNull();
    }

    [Fact]
    public void CreateHexRenderData_HexNotOnMap_ThrowsArgumentException()
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(3, 3);

        Should.Throw<ArgumentException>(() =>
            _sut.CreateHexRenderData(map, new HexCoordinates(2, 2)));
    }

    // ── ComputeRoadConnectivityMask ──────────────────────────────────────────

    [Fact]
    public void ComputeRoadConnectivityMask_RoadAndBridgeNeighbors_SetsBothBits()
    {
        // Arrange
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);

        var centerHex = CreateHexWithTerrain(MakaMekTerrains.Road);
        map.GetHex(centerCoords).Returns(centerHex);

        foreach (var direction in HexDirectionExtensions.AllDirections)
        {
            var neighborCoords = centerCoords.GetNeighbour(direction);
            Hex neighborHex;
            switch (direction)
            {
                case HexDirection.Top:
                    neighborHex = CreateHexWithTerrain(MakaMekTerrains.Road);
                    break;
                case HexDirection.TopRight:
                    neighborHex = new Hex(new HexCoordinates(0, 0));
                    neighborHex.AddTerrain(new BridgeTerrain());
                    break;
                default:
                    neighborHex = CreateHexWithTerrain(MakaMekTerrains.Clear);
                    break;
            }

            map.GetHex(neighborCoords).Returns(neighborHex);
        }

        // Act
        var result = _sut.ComputeRoadConnectivityMask(map, centerCoords);

        // Assert
        result.ShouldBe((byte)0b000011);
    }

    [Fact]
    public void ComputeRoadConnectivityMask_PavementNeighbor_SetsBit()
    {
        var map = Substitute.For<IBattleMap>();
        var centerCoords = new HexCoordinates(3, 3);

        map.GetHex(centerCoords).Returns(CreateHexWithTerrain(MakaMekTerrains.Road));

        foreach (var direction in HexDirectionExtensions.AllDirections)
        {
            var neighborCoords = centerCoords.GetNeighbour(direction);
            var neighborHex = direction == HexDirection.Top
                ? CreateHexWithTerrain(MakaMekTerrains.Pavement)
                : CreateHexWithTerrain(MakaMekTerrains.Clear);
            map.GetHex(neighborCoords).Returns(neighborHex);
        }

        var result = _sut.ComputeRoadConnectivityMask(map, centerCoords);

        result.ShouldBe((byte)0b000001);
    }

    [Fact]
    public void ComputeRoadConnectivityMask_NeighborTwoLevelsAway_DoesNotSetBit()
    {
        // Arrange
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);

        var centerHex = CreateHexWithTerrain(MakaMekTerrains.Road, level: 2);
        map.GetHex(centerCoords).Returns(centerHex);

        foreach (var direction in HexDirectionExtensions.AllDirections)
        {
            var neighborCoords = centerCoords.GetNeighbour(direction);
            var neighborHex = direction == HexDirection.Top
                ? CreateHexWithTerrain(MakaMekTerrains.Road, level: 0)
                : CreateHexWithTerrain(MakaMekTerrains.Clear);
            map.GetHex(neighborCoords).Returns(neighborHex);
        }

        // Act
        var result = _sut.ComputeRoadConnectivityMask(map, centerCoords);

        // Assert
        result.ShouldBe((byte)0);
    }

    [Fact]
    public void ComputeRoadConnectivityMask_NoRoadNeighbors_ReturnsZero()
    {
        // Arrange
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);

        map.GetHex(centerCoords).Returns(CreateHexWithTerrain(MakaMekTerrains.Road));

        foreach (var direction in HexDirectionExtensions.AllDirections)
        {
            var neighborCoords = centerCoords.GetNeighbour(direction);
            map.GetHex(neighborCoords).Returns(CreateHexWithTerrain(MakaMekTerrains.Clear));
        }

        // Act
        var result = _sut.ComputeRoadConnectivityMask(map, centerCoords);

        // Assert
        result.ShouldBe((byte)0);
    }

    [Theory]
    [InlineData(HexDirection.Top, 0b000001)]
    [InlineData(HexDirection.TopRight, 0b000010)]
    [InlineData(HexDirection.BottomRight, 0b000100)]
    [InlineData(HexDirection.Bottom, 0b001000)]
    [InlineData(HexDirection.BottomLeft, 0b010000)]
    [InlineData(HexDirection.TopLeft, 0b100000)]
    public void ComputeBoundaryMask_MissingNeighborInDirection_SetsExpectedBit(
        HexDirection missingDirection, byte expectedMask)
    {
        var centerCoords = new HexCoordinates(3, 3);

        var result = _sut.ComputeBoundaryMask(
            centerCoords,
            coords => coords != centerCoords.GetNeighbour(missingDirection));

        result.ShouldBe(expectedMask);
    }

    [Fact]
    public void ComputeRoadConnectivityMask_MixedRoadBridgeAndClearNeighbors_MapsBitsInDirectionOrder()
    {
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);
        map.GetHex(centerCoords).Returns(CreateHexWithTerrain(MakaMekTerrains.Road));

        foreach (var direction in HexDirectionExtensions.AllDirections)
        {
            Hex neighborHex;
            switch (direction)
            {
                case HexDirection.Top:
                    neighborHex = CreateHexWithTerrain(MakaMekTerrains.Road);
                    break;
                case HexDirection.TopRight:
                    neighborHex = CreateHexWithTerrain(MakaMekTerrains.Bridge);
                    break;
                case HexDirection.BottomRight:
                    neighborHex = CreateHexWithTerrain(MakaMekTerrains.Road);
                    break;
                case HexDirection.Bottom:
                    neighborHex = CreateHexWithTerrain(MakaMekTerrains.Clear);
                    break;
                case HexDirection.BottomLeft:
                    neighborHex = CreateHexWithTerrain(MakaMekTerrains.Road, level: 2);
                    break;
                case HexDirection.TopLeft:
                    neighborHex = CreateHexWithTerrain(MakaMekTerrains.Road);
                    neighborHex.AddTerrain(new BridgeTerrain());
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(direction), direction, null);
            }

            map.GetHex(centerCoords.GetNeighbour(direction)).Returns(neighborHex);
        }

        var result = _sut.ComputeRoadConnectivityMask(map, centerCoords);

        result.ShouldBe((byte)0b100111);
    }

    [Fact]
    public void ComputeRoadConnectivityMask_CenterBridgeConnectsToRoadAndBridgeNeighbors()
    {
        var map = Substitute.For<IHexMapReader>();
        var centerCoords = new HexCoordinates(3, 3);
        map.GetHex(centerCoords).Returns(CreateHexWithTerrain(MakaMekTerrains.Bridge));

        foreach (var direction in HexDirectionExtensions.AllDirections)
        {
            var neighborHex = direction switch
            {
                HexDirection.Top => CreateHexWithTerrain(MakaMekTerrains.Road),
                HexDirection.TopRight => CreateHexWithTerrain(MakaMekTerrains.Bridge),
                _ => CreateHexWithTerrain(MakaMekTerrains.Clear)
            };
            map.GetHex(centerCoords.GetNeighbour(direction)).Returns(neighborHex);
        }

        var result = _sut.ComputeRoadConnectivityMask(map, centerCoords);

        result.ShouldBe((byte)0b000011);
    }

    [Fact]
    public void CreateHexRenderData_WithWaterAndRoadNetworks_ComputesCanonicalMasks()
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5);
        var centerCoords = new HexCoordinates(3, 3);

        var centerHex = new Hex(centerCoords, level: 1);
        centerHex.AddTerrain(new WaterTerrain());
        centerHex.AddTerrain(new RoadTerrain());
        map.AddHex(centerHex);

        foreach (var direction in HexDirectionExtensions.AllDirections)
        {
            var neighborCoords = centerCoords.GetNeighbour(direction);
            var neighborHex = new Hex(neighborCoords, level: 1);
            switch (direction)
            {
                case HexDirection.Top:
                    neighborHex.AddTerrain(new WaterTerrain());
                    break;
                case HexDirection.TopRight:
                    neighborHex.AddTerrain(new WaterTerrain());
                    neighborHex.AddTerrain(new BridgeTerrain());
                    break;
                case HexDirection.BottomRight:
                    neighborHex.AddTerrain(new RoadTerrain());
                    break;
                case HexDirection.Bottom:
                    neighborHex.Level = 3;
                    neighborHex.AddTerrain(new RoadTerrain());
                    break;
                case HexDirection.TopLeft:
                    neighborHex.AddTerrain(new RoadTerrain());
                    break;
            }
            map.AddHex(neighborHex);
        }

        var result = _sut.CreateHexRenderData(map, centerCoords);

        result.Edges.Count.ShouldBe(6);
        result.WaterBitmask.ShouldNotBeNull();
        result.WaterBitmask.CanonicalMask.ShouldBe((byte)0b000011);
        result.WaterBitmask.RotationSteps.ShouldBe(0);
        result.RoadBitmask.ShouldNotBeNull();
        result.RoadBitmask.CanonicalMask.ShouldBe((byte)0b001101);
        result.RoadBitmask.RotationSteps.ShouldBe(1);
    }

    [Fact]
    public void CreateHexRenderData_UsesHexMapReaderForHexAndEdges()
    {
        var map = Substitute.For<IHexMapReader>();
        var coordinates = new HexCoordinates(2, 2);
        var hex = new Hex(coordinates);
        IReadOnlyList<HexEdge> edges = [new(coordinates, HexDirection.Top, 0)];
        map.GetHex(coordinates).Returns(hex);
        map.GetHexEdges(coordinates).Returns(edges);

        var result = _sut.CreateHexRenderData(map, coordinates);

        result.Hex.ShouldBe(hex);
        result.Edges.ShouldBe(edges);
        result.WaterBitmask.ShouldBeNull();
        result.RoadBitmask.ShouldBeNull();
    }
}
