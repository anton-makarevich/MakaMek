using NSubstitute;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Generators;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Map.Pathfinding;
using Sanet.MakaMek.Map.Tests.Pathfinding;
using Shouldly;

namespace Sanet.MakaMek.Map.Tests.Factories;

public class BattleMapFactoryTests
{
    private readonly IBattleMapFactory _sut = new BattleMapFactory(
        compatibilityPolicy: new BiomeTerrainCompatibilityPolicy(new SnowBiomeLookup()));

    [Fact]
    public void GenerateMap_CreatesCorrectSizedMap()
    {
        // Arrange
        const int width = 5;
        const int height = 4;
        var generator = Substitute.For<ITerrainGenerator>();
        generator.Generate(Arg.Any<HexCoordinates>())
            .Returns(c => new Hex(c.Arg<HexCoordinates>()));

        // Act
        var map = _sut.GenerateMap(width, height, generator);

        // Assert
        map.Width.ShouldBe(width);
        map.Height.ShouldBe(height);

        // Check if all hexes are created
        for (var r = 1; r < height+1; r++)
        {
            for (var q = 1; q < width+1; q++)
            {
                var hex = map.GetHex(new HexCoordinates(q, r));
                hex.ShouldNotBeNull();
            }
        }

        // Verify generator was called for each hex
        generator.Received(width * height).Generate(Arg.Any<HexCoordinates>());
    }

    [Fact]
    public void GenerateMap_WithTerrainGenerator_CreatesCorrectTerrain()
    {
        // Arrange
        const int width = 3;
        const int height = 3;
        var generator = Substitute.For<ITerrainGenerator>();
        generator.Generate(Arg.Any<HexCoordinates>())
            .Returns(c => {
                var hex = new Hex(c.Arg<HexCoordinates>());
                hex.AddTerrain(new ClearTerrain());
                return hex;
            });

        // Act
        var map = _sut.GenerateMap(width, height, generator);

        // Assert
        // Check all hexes have clear terrain
        for (var q = 1; q < width+1; q++)
        {
            for (var r = 1; r < height+1; r++)
            {
                var hex = map.GetHex(new HexCoordinates(q, r));
                hex!.HasTerrain(MakaMekTerrains.Clear).ShouldBeTrue();
            }
        }

        // Verify generator was called for each hex
        generator.Received(width * height).Generate(Arg.Any<HexCoordinates>());
    }
    
    [Fact]
    public void CreateFromData_ShouldCloneHexesCorrectly()
    {
        // Arrange
        var originalMap = (BattleMap)new BattleMapFactory().CreateEmpty(3, 3);
        // Add hexes with different terrains and levels
        var hex1 = new Hex(new HexCoordinates(1, 1));
        hex1.AddTerrain(new ClearTerrain());
        originalMap.AddHex(hex1);
        
        var hex2 = new Hex(new HexCoordinates(2, 2), 1);
        hex2.AddTerrain(new LightWoodsTerrain());
        originalMap.AddHex(hex2);
        
        var hex3 = new Hex(new HexCoordinates(3, 3), 2);
        hex3.AddTerrain(new HeavyWoodsTerrain());
        originalMap.AddHex(hex3);
        
        var hexDataList = originalMap.ToData();

        // Act
        var clonedMap = _sut.CreateFromData(hexDataList);

        // Assert
        foreach (var hex in originalMap.GetHexes())
        {
            var clonedHex = clonedMap.GetHex(hex.Coordinates);
            clonedHex.ShouldNotBeNull();
            clonedHex.Level.ShouldBe(hex.Level);
            clonedHex.GetTerrains().Select(t => t.ToData().Type).ShouldBeEquivalentTo(hex.GetTerrains().Select(t => t.ToData().Type));
            
            // Verify terrain properties are preserved
            foreach (var terrain in hex.GetTerrains())
            {
                var clonedTerrain = clonedHex.GetTerrain(terrain.Id);
                clonedTerrain.ShouldNotBeNull();
                clonedTerrain.Height.ShouldBe(terrain.Height);
                clonedTerrain.MovementCost.ShouldBe(terrain.MovementCost);
            }
        }
    }

    [Fact]
    public void CreateFromData_IgnoresJoinColumnAndUsesActiveHexBounds()
    {
        var data = new BattleMapData
        {
            Biome = "makamek.biomes.grasslands",
            HexData =
            [
                new HexData
                {
                    Coordinates = new HexCoordinateData(1, 1),
                    Terrains = [new TerrainData { Type = MakaMekTerrains.Clear }]
                },
                new HexData
                {
                    Coordinates = new HexCoordinateData(15, 17),
                    Terrains = [new TerrainData { Type = MakaMekTerrains.Clear }]
                }
            ],
            JoinColumn =
            [
                new HexData
                {
                    Coordinates = new HexCoordinateData(16, 1),
                    Terrains = [new TerrainData { Type = MakaMekTerrains.Water, Height = -1 }]
                }
            ]
        };

        var map = _sut.CreateFromData(data);

        map.Width.ShouldBe(15);
        map.Height.ShouldBe(17);
        map.GetHex(new HexCoordinates(16, 1)).ShouldBeNull();
        map.GetHexes().Count().ShouldBe(2);
    }

    [Fact]
    public void CreateFromData_ShouldPreserveWaterDepth()
    {
        // Arrange
        var originalMap = (BattleMap)new BattleMapFactory().CreateEmpty(3, 3);
        
        // Add hexes with water at different depths
        var shallowWaterHex = new Hex(new HexCoordinates(1, 1));
        shallowWaterHex.AddTerrain(new WaterTerrain(0)); // Shallow water
        originalMap.AddHex(shallowWaterHex);
        
        var standardWaterHex = new Hex(new HexCoordinates(2, 2));
        standardWaterHex.AddTerrain(new WaterTerrain(-1)); // Standard depth
        originalMap.AddHex(standardWaterHex);
        
        var deepWaterHex = new Hex(new HexCoordinates(3, 3));
        deepWaterHex.AddTerrain(new WaterTerrain(-2)); // Deep water
        originalMap.AddHex(deepWaterHex);
        
        var mapData = originalMap.ToData();

        // Act
        var clonedMap = _sut.CreateFromData(mapData);

        // Assert
        // Shallow water (depth 0)
        var clonedShallow = clonedMap.GetHex(new HexCoordinates(1, 1));
        clonedShallow.ShouldNotBeNull();
        var shallowWater = clonedShallow.GetTerrain(MakaMekTerrains.Water) as WaterTerrain;
        shallowWater.ShouldNotBeNull();
        shallowWater.Height.ShouldBe(0);
        shallowWater.MovementCost.ShouldBe(0); // Shallow water = 0 additional MP

        // Standard water (depth -1)
        var clonedStandard = clonedMap.GetHex(new HexCoordinates(2, 2));
        clonedStandard.ShouldNotBeNull();
        var standardWater = clonedStandard.GetTerrain(MakaMekTerrains.Water) as WaterTerrain;
        standardWater.ShouldNotBeNull();
        standardWater.Height.ShouldBe(-1);
        standardWater.MovementCost.ShouldBe(1); // Standard depth = 1 additional MP

        // Deep water (depth -2)
        var clonedDeep = clonedMap.GetHex(new HexCoordinates(3, 3));
        clonedDeep.ShouldNotBeNull();
        var deepWater = clonedDeep.GetTerrain(MakaMekTerrains.Water) as WaterTerrain;
        deepWater.ShouldNotBeNull();
        deepWater.Height.ShouldBe(-2);
        deepWater.MovementCost.ShouldBe(3); // Deep water = 3 additional MP
    }

    [Fact]
    public void CreateWithBiome_WithDefaultFactory_AllowsTargetBeforeCopying()
    {
        var factory = new BattleMapFactory();
        var source = factory.CreateEmpty(3, 3);

        var copy = factory.CreateWithBiome(source, "custom.biome");

        copy.Biome.ShouldBe("custom.biome");
        copy.Width.ShouldBe(3);
        copy.Height.ShouldBe(3);
    }

    [Fact]
    public void CreateWithBiome_ShouldPreserveSparseDimensionsAndHexData_WithoutMutatingSource()
    {
        // Arrange
        var source = (BattleMap)new BattleMapFactory().CreateEmpty(8, 7, "makamek.biomes.grasslands");
        var sourceHex = new Hex(new HexCoordinates(2, 3), 2);
        sourceHex.AddTerrain(new LightWoodsTerrain());
        sourceHex.AddTerrain(new WaterTerrain(-1));
        source.AddHex(sourceHex);

        // Act
        var copy = _sut.CreateWithBiome(source, "makamek.biomes.snow");

        // Assert
        copy.ShouldNotBeSameAs(source);
        copy.Width.ShouldBe(8);
        copy.Height.ShouldBe(7);
        copy.Biome.ShouldBe("makamek.biomes.snow");
        copy.GetHexes().Count().ShouldBe(1);

        var copiedHex = copy.GetHex(new HexCoordinates(2, 3));
        copiedHex.ShouldNotBeNull();
        copiedHex.ShouldNotBeSameAs(sourceHex);
        copiedHex.Biome.ShouldBe("makamek.biomes.snow");
        copiedHex.Level.ShouldBe(2);
        copiedHex.HasTerrain(MakaMekTerrains.LightWoods).ShouldBeTrue();
        copiedHex.GetWaterDepth().ShouldBe(1);

        source.Biome.ShouldBe("makamek.biomes.grasslands");
        sourceHex.Biome.ShouldBe("makamek.biomes.grasslands");
    }

    [Fact]
    public void CreateFromData_ShouldStampHexesWithMapBiome()
    {
        // Arrange
        var mapData = new BattleMapData
        {
            Biome = "makamek.biomes.snow",
            HexData =
            [
                new HexData
                {
                    Coordinates = new HexCoordinateData(1, 1),
                    Terrains = [new TerrainData { Type = MakaMekTerrains.Clear }]
                }
            ]
        };

        // Act
        var map = _sut.CreateFromData(mapData);

        // Assert
        map.Biome.ShouldBe("makamek.biomes.snow");
        map.GetHex(new HexCoordinates(1, 1))!.Biome.ShouldBe("makamek.biomes.snow");
    }

    [Fact]
    public void CreateFromData_ShouldReturnEmptyMap_WhenHexDataIsEmpty()
    {
        // Arrange
        var emptyMapData = new BattleMapData
        {
            HexData = [],
            Biome = "TestBiome"
        };

        // Act
        var result = _sut.CreateFromData(emptyMapData);

        // Assert
        result.Width.ShouldBe(0);
        result.Height.ShouldBe(0);
        result.Biome.ShouldBe("TestBiome");
        result.GetHexes().ShouldBeEmpty();
    }

    [Fact]
    public void CreateEmpty_CreatesMapWithRequestedDimensionsAndBiome()
    {
        // Act
        var map = _sut.CreateEmpty(4, 3, "makamek.biomes.desert");

        // Assert
        map.Width.ShouldBe(4);
        map.Height.ShouldBe(3);
        map.Biome.ShouldBe("makamek.biomes.desert");
        map.GetHexes().ShouldBeEmpty();
    }

    [Fact]
    public void Constructor_UsesInjectedMovementRulesForPathfindingAndReachability()
    {
        // Arrange
        var movementRules = new FixedCostMovementRules(5);
        var factory = new BattleMapFactory(movementRules, new HexJumpRules());
        var map = factory.GenerateMap(3, 1, new SingleTerrainGenerator(3, 1, new ClearTerrain()));
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(2, 1), HexDirection.Top);

        // Act
        var path = map.FindPath(start, target, MovementType.Walk, 4, 1);
        var reachable = map.GetReachableHexes(start, 4, 1);

        // Assert
        path.ShouldBeNull("the injected rules charge 5 MP for the adjacent move");
        reachable.Count.ShouldBe(1);
        reachable.ShouldContain(r => r.Coordinates == start.Coordinates);
        movementRules.TransitionCalls.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void Constructor_UsesInjectedJumpRulesForJumpPathfindingAndReachability()
    {
        // Arrange
        var jumpRules = new StubJumpRules
        {
            StartLevel = 0,
            Ceiling = 10,
            ReferenceLevel = 0,
            CanCrossPredicate = (_, _) => false
        };
        var factory = new BattleMapFactory(new HexMovementRules(), jumpRules);
        var map = factory.GenerateMap(3, 1, new SingleTerrainGenerator(3, 1, new ClearTerrain()));
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(3, 1), HexDirection.Top);

        // Act
        var path = map.FindPath(start, target, MovementType.Jump, 2, 1);
        var reachable = map.GetJumpReachableHexes(start.Coordinates, 2);

        // Assert
        path.ShouldBeNull();
        reachable.Count.ShouldBe(1);
        reachable[0].Coordinates.ShouldBe(start.Coordinates);
        jumpRules.CanCrossCalls.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void Constructor_UsesInjectedCollaboratorFactoriesPerMap()
    {
        // Arrange
        var createCalls = new Dictionary<string, int>();
        void Count(string name) => createCalls[name] = createCalls.GetValueOrDefault(name) + 1;

        var collaborators = new BattleMapCollaboratorFactories
        {
            CreateMovementPathCache = () => { Count(nameof(BattleMapCollaboratorFactories.CreateMovementPathCache)); return new MovementPathCache(); },
            CreateLineOfSightCache = () => { Count(nameof(BattleMapCollaboratorFactories.CreateLineOfSightCache)); return new LineOfSightCache(); },
            CreatePathfinder = (grid, rules) => { Count(nameof(BattleMapCollaboratorFactories.CreatePathfinder)); return new NullPathfinder(grid, rules); },
            CreateJumpPathfinder = (grid, rules) => { Count(nameof(BattleMapCollaboratorFactories.CreateJumpPathfinder)); return new NullJumpPathfinder(grid, rules); },
            CreateReachability = (grid, movementRules, jumpRules) => { Count(nameof(BattleMapCollaboratorFactories.CreateReachability)); return new EmptyReachability(grid, movementRules, jumpRules); },
            CreateLineOfSight = (grid, cache) => { Count(nameof(BattleMapCollaboratorFactories.CreateLineOfSight)); return new BlockedLineOfSight(grid, cache); }
        };
        var factory = new BattleMapFactory(
            new FixedCostMovementRules(1),
            new HexJumpRules(),
            collaborators);

        // Act
        var first = factory.GenerateMap(2, 2, new SingleTerrainGenerator(2, 2, new ClearTerrain()));
        var second = factory.GenerateMap(2, 2, new SingleTerrainGenerator(2, 2, new ClearTerrain()));

        // Assert
        createCalls.Count.ShouldBe(6);
        createCalls.Values.ShouldAllBe(count => count == 2);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(2, 2), HexDirection.Top);
        foreach (var map in new IBattleMap[] { first, second })
        {
            map.FindPath(start, target, MovementType.Walk, 10, 1).ShouldBeNull();
            map.FindPath(start, target, MovementType.Jump, 2, 1).ShouldBeNull();
            map.GetReachableHexes(start, 10, 1).ShouldBeEmpty();
            map.GetJumpReachableHexes(new HexCoordinates(1, 1), 2).ShouldBeEmpty();
            map.GetLineOfSight(new HexCoordinates(1, 1), new HexCoordinates(2, 2), 1)
                .BlockReason.ShouldBe(LineOfSightBlockReason.WaterSubmersion);
        }
    }

    private sealed class SnowBiomeLookup : IBiomeTerrainSupportLookup
    {
        public bool TryGetSupportedTerrains(
            string biomeId,
            out IReadOnlySet<MakaMekTerrains>? supportedTerrains)
        {
            supportedTerrains = null;
            return biomeId == "makamek.biomes.snow";
        }
    }

    private sealed class NullPathfinder(IHexGrid grid, IHexMovementRules rules) : HexPathfinder(grid, rules)
    {
        public override MovementPath? Find(PathRequest request, MovementPathCache cache) => null;
    }

    private sealed class NullJumpPathfinder(IHexGrid grid, IHexJumpRules rules) : JumpPathfinder(grid, rules)
    {
        public override MovementPath? Find(HexPosition from, HexPosition target, int movementPoints,
            int approachWaypointOffset, MovementPathCache cache) => null;
    }

    private sealed class EmptyReachability(IHexGrid grid, IHexMovementRules movementRules, IHexJumpRules jumpRules)
        : HexReachabilityCalculator(grid, movementRules, jumpRules)
    {
        public override IReadOnlyList<HexReachabilityData> GetReachable(HexPosition start, int maxMovementPoints,
            int unitHeight, IReadOnlySet<HexCoordinates>? prohibitedHexes, int? maxLevelChange) => [];

        public override IReadOnlyList<HexReachabilityData> GetJumpReachable(HexCoordinates start, int movementPoints,
            IReadOnlySet<HexCoordinates>? prohibitedHexes, HexSurface startSurface) => [];
    }

    private sealed class BlockedLineOfSight(IHexGrid grid, LineOfSightCache cache) : LineOfSightCalculator(grid, cache)
    {
        public override LineOfSightResult Calculate(HexCoordinates from, HexCoordinates destination, int attackHeight,
            int targetHeight, HexSurface? fromSurface, HexSurface? toSurface, int? fromBaseLevel, int? toBaseLevel,
            bool isHeightlessQuery = false) =>
            LineOfSightResult.Blocked(from, destination, from, LineOfSightBlockReason.WaterSubmersion);
    }
}