using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Highlights;
using Sanet.MakaMek.Map.Models.MovementCosts;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Map.Tests.Models;

public class HexTests
{
    [Fact]
    public void Constructor_SetsCoordinatesAndLevel()
    {
        // Arrange
        var coords = new HexCoordinates(1, 2);

        // Act
        var sut = new Hex(coords, 3);

        // Assert
        sut.Coordinates.ShouldBe(coords);
        sut.Level.ShouldBe(3);
    }

    [Fact]
    public void Constructor_DefaultLevel_IsZero()
    {
        // Arrange & Act
        var sut = new Hex(new HexCoordinates(0, 0));

        // Assert
        sut.Level.ShouldBe(0);
    }

    [Fact]
    public void AddTerrain_AddsTerrainToHex()
    {
        // Arrange
        var sut = new Hex(new HexCoordinates(0, 0));
        var heavyWoods = new HeavyWoodsTerrain();

        // Act
        sut.AddTerrain(heavyWoods);

        // Assert
        sut.HasTerrain(MakaMekTerrains.HeavyWoods).ShouldBeTrue();
        sut.GetTerrain(MakaMekTerrains.HeavyWoods).ShouldBe(heavyWoods);
    }

    [Fact]
    public void RemoveTerrain_RemovesTerrainFromHex()
    {
        // Arrange
        var sut = new Hex(new HexCoordinates(0, 0));
        sut.AddTerrain(new HeavyWoodsTerrain());

        // Act
        sut.RemoveTerrain(MakaMekTerrains.HeavyWoods);

        // Assert
        sut.HasTerrain(MakaMekTerrains.HeavyWoods).ShouldBeFalse();
        sut.GetTerrain(MakaMekTerrains.HeavyWoods).ShouldBeNull();
    }
    
    [Fact]
    public void ReplaceTerrains_ReplacesAllTerrainInHex()
    {
        // Arrange
        var sut = new Hex(new HexCoordinates(0, 0));
        sut.AddTerrain(new HeavyWoodsTerrain());
        sut.AddTerrain(new LightWoodsTerrain());

        // Act  
        sut.ReplaceTerrains([new ClearTerrain()]);

        // Assert
        sut.HasTerrain(MakaMekTerrains.Clear).ShouldBeTrue();
        sut.HasTerrain(MakaMekTerrains.HeavyWoods).ShouldBeFalse();
        sut.HasTerrain(MakaMekTerrains.LightWoods).ShouldBeFalse();
    }

    [Fact]
    public void GetTerrains_ReturnsAllTerrains()
    {
        // Arrange
        var sut = new Hex(new HexCoordinates(0, 0));
        var heavyWoods = new HeavyWoodsTerrain();
        sut.AddTerrain(heavyWoods);

        // Act
        var terrains = sut.GetTerrains().ToList();

        // Assert
        terrains.Count.ShouldBe(1);
        terrains.ShouldContain(heavyWoods);
    }

    [Fact]
    public void GetCeiling_ReturnsLevelPlusHighestTerrainHeight()
    {
        // Arrange
        var sut = new Hex(new HexCoordinates(0, 0), 2);
        sut.AddTerrain(new HeavyWoodsTerrain());

        // Act
        var ceiling = sut.GetCeiling();

        // Assert
        ceiling.ShouldBe(4); // Base level (2) + terrain height (2)
    }

    [Fact]
    public void GetCeiling_WithNoTerrain_ReturnsLevel()
    {
        // Arrange
        var sut = new Hex(new HexCoordinates(0, 0), 2);

        // Act
        var ceiling = sut.GetCeiling();

        // Assert
        ceiling.ShouldBe(2);
    }

    [Fact]
    public void GetEnterMovementCost_BothHexesRoadPavedWithHeavyWoodsUnderlying_ReturnsCostsForRoadTotal1()
    {
        var fromHex = new Hex(new HexCoordinates(0, 0));
        fromHex.AddTerrain(new RoadTerrain());
        fromHex.AddTerrain(new HeavyWoodsTerrain());
        var toHex = new Hex(new HexCoordinates(1, 0));
        toHex.AddTerrain(new RoadTerrain());
        toHex.AddTerrain(new HeavyWoodsTerrain());

        var costs = toHex.GetEnterMovementCost(fromHex, HexSurface.Ground, HexSurface.Ground).ToList();

        costs.Count.ShouldBe(2);
        costs.Any(c => c is HexEnterMovementCost && c.Value == 1).ShouldBeTrue();
        costs.Any(c => c is TerrainMovementCost t && t.TerrainId == MakaMekTerrains.Road && t.Value == 0).ShouldBeTrue();
        costs.Sum(c => c.Value).ShouldBe(1);
    }

    [Fact]
    public void GetEnterMovementCost_OnlyDestinationHasRoad_ReturnsCostsForRoadTotal1()
    {
        var fromHex = new Hex(new HexCoordinates(0, 0));
        var toHex = new Hex(new HexCoordinates(1, 0));
        toHex.AddTerrain(new RoadTerrain());

        var costs = toHex.GetEnterMovementCost(fromHex, HexSurface.Ground, HexSurface.Ground).ToList();

        costs.Count.ShouldBe(2);
        costs.Any(c => c is HexEnterMovementCost && c.Value == 1).ShouldBeTrue();
        costs.Any(c => c is TerrainMovementCost t && t.TerrainId == MakaMekTerrains.Road && t.Value == 0).ShouldBeTrue();
        costs.Sum(c => c.Value).ShouldBe(1);
    }

    [Fact]
    public void GetEnterMovementCost_OnlyDestinationHasRoadWithHeavyWoodsUnderlying_ReturnsAllTerrainCosts()
    {
        var fromHex = new Hex(new HexCoordinates(0, 0));
        fromHex.AddTerrain(new ClearTerrain());
        var toHex = new Hex(new HexCoordinates(1, 0));
        toHex.AddTerrain(new RoadTerrain());
        toHex.AddTerrain(new HeavyWoodsTerrain());

        var costs = toHex.GetEnterMovementCost(fromHex, HexSurface.Ground, HexSurface.Ground).ToList();

        costs.Count.ShouldBe(3);
        costs.Any(c => c is HexEnterMovementCost && c.Value == 1).ShouldBeTrue();
        costs.Any(c => c is TerrainMovementCost t && t.TerrainId == MakaMekTerrains.Road && t.Value == 0).ShouldBeTrue();
        costs.Any(c => c is TerrainMovementCost t && t.TerrainId == MakaMekTerrains.HeavyWoods && t.Value == 2).ShouldBeTrue();
        costs.Sum(c => c.Value).ShouldBe(3);
    }

    [Fact]
    public void GetEnterMovementCost_OnlySourceHasRoad_ReturnsHeavyWoodsTotal3()
    {
        var fromHex = new Hex(new HexCoordinates(0, 0));
        fromHex.AddTerrain(new RoadTerrain());
        var toHex = new Hex(new HexCoordinates(1, 0));
        toHex.AddTerrain(new HeavyWoodsTerrain());

        var costs = toHex.GetEnterMovementCost(fromHex, HexSurface.Ground, HexSurface.Ground).ToList();

        costs.Count.ShouldBe(2);
        costs.Any(c => c is HexEnterMovementCost && c.Value == 1).ShouldBeTrue();
        costs.Any(c => c is TerrainMovementCost t && t.TerrainId == MakaMekTerrains.HeavyWoods && t.Value == 2).ShouldBeTrue();
        costs.Sum(c => c.Value).ShouldBe(3);
    }

    [Fact]
    public void GetEnterMovementCost_NeitherHexHasRoad_ReturnsHeavyWoodsTotal3()
    {
        var fromHex = new Hex(new HexCoordinates(0, 0));
        fromHex.AddTerrain(new HeavyWoodsTerrain());
        var toHex = new Hex(new HexCoordinates(1, 0));
        toHex.AddTerrain(new HeavyWoodsTerrain());

        var costs = toHex.GetEnterMovementCost(fromHex, HexSurface.Ground, HexSurface.Ground).ToList();

        costs.Count.ShouldBe(2);
        costs.Any(c => c is HexEnterMovementCost && c.Value == 1).ShouldBeTrue();
        costs.Any(c => c is TerrainMovementCost t && t.TerrainId == MakaMekTerrains.HeavyWoods && t.Value == 2).ShouldBeTrue();
        costs.Sum(c => c.Value).ShouldBe(3);
    }

    [Fact]
    public void GetEnterMovementCost_HexWithoutTerrains_ReturnsOnlyHexEntry()
    {
        var fromHex = new Hex(new HexCoordinates(0, 0));
        fromHex.AddTerrain(new ClearTerrain());
        var toHex = new Hex(new HexCoordinates(1, 0)); // no terrains at all

        var costs = toHex.GetEnterMovementCost(fromHex, HexSurface.Ground, HexSurface.Ground).ToList();

        costs.Count.ShouldBe(1);
        costs.Any(c => c is HexEnterMovementCost && c.Value == 1).ShouldBeTrue();
        costs.Sum(c => c.Value).ShouldBe(1);
    }

    [Fact]
    public void GetEnterMovementCost_RoadToPavement_ReturnsRoadSurfaceTotal1()
    {
        var fromHex = new Hex(new HexCoordinates(0, 0));
        fromHex.AddTerrain(new RoadTerrain());
        fromHex.AddTerrain(new HeavyWoodsTerrain());
        var toHex = new Hex(new HexCoordinates(1, 0));
        toHex.AddTerrain(new PavementTerrain());
        toHex.AddTerrain(new HeavyWoodsTerrain());

        var costs = toHex.GetEnterMovementCost(fromHex, HexSurface.Ground, HexSurface.Ground).ToList();

        costs.Count.ShouldBe(2);
        costs.Any(c => c is HexEnterMovementCost && c.Value == 1).ShouldBeTrue();
        costs.Any(c => c is TerrainMovementCost t && t.TerrainId == MakaMekTerrains.Pavement && t.Value == 0).ShouldBeTrue();
        costs.Sum(c => c.Value).ShouldBe(1);
    }

    [Fact]
    public void GetEnterMovementCost_EnteringGroundUnderBridge_ExcludesBridgeCost()
    {
        var fromHex = new Hex(new HexCoordinates(0, 0));
        fromHex.AddTerrain(new ClearTerrain());
        var toHex = new Hex(new HexCoordinates(1, 0));
        toHex.AddTerrain(new ClearTerrain());
        toHex.AddTerrain(new BridgeTerrain(2, 0));

        var costs = toHex.GetEnterMovementCost(fromHex, HexSurface.Ground, HexSurface.Ground).ToList();

        costs.Count.ShouldBe(2);
        costs.Any(c => c is HexEnterMovementCost { Value: 1 }).ShouldBeTrue();
        costs.Any(c => c is TerrainMovementCost { TerrainId: MakaMekTerrains.Clear, Value: 0 }).ShouldBeTrue();
        costs.Any(c => c is TerrainMovementCost { TerrainId: MakaMekTerrains.Bridge }).ShouldBeFalse();
        costs.Sum(c => c.Value).ShouldBe(1);
    }

    [Fact]
    public void GetEnterMovementCost_EnteringBridgeSurfaceOverWater_ExcludesWaterCost()
    {
        var fromHex = new Hex(new HexCoordinates(0, 0));
        fromHex.AddTerrain(new ClearTerrain());
        var toHex = new Hex(new HexCoordinates(1, 0));
        toHex.AddTerrain(new WaterTerrain(-1));
        toHex.AddTerrain(new BridgeTerrain(0, 0));

        var costs = toHex.GetEnterMovementCost(fromHex, HexSurface.Ground, HexSurface.Bridge).ToList();

        costs.Count.ShouldBe(2);
        costs.Any(c => c is HexEnterMovementCost { Value: 1 }).ShouldBeTrue();
        costs.Any(c => c is TerrainMovementCost { TerrainId: MakaMekTerrains.Bridge, Value: 0 }).ShouldBeTrue();
        costs.Any(c => c is TerrainMovementCost { TerrainId: MakaMekTerrains.Water }).ShouldBeFalse();
        costs.Sum(c => c.Value).ShouldBe(1);
    }

    [Fact]
    public void GetEnterMovementCost_BothHexesRoadPavedWithDifferentUnderlyingTerrains_ReturnsRoadTotal1()
    {
        var fromHex = new Hex(new HexCoordinates(0, 0));
        fromHex.AddTerrain(new RoadTerrain());
        fromHex.AddTerrain(new ClearTerrain());
        var toHex = new Hex(new HexCoordinates(1, 0));
        toHex.AddTerrain(new RoadTerrain());
        toHex.AddTerrain(new RoughTerrain());

        var costs = toHex.GetEnterMovementCost(fromHex, HexSurface.Ground, HexSurface.Ground).ToList();

        costs.Count.ShouldBe(2);
        costs.Any(c => c is HexEnterMovementCost && c.Value == 1).ShouldBeTrue();
        costs.Any(c => c is TerrainMovementCost t && t.TerrainId == MakaMekTerrains.Road && t.Value == 0).ShouldBeTrue();
        costs.Sum(c => c.Value).ShouldBe(1);
    }

    [Fact]
    public void GetEnterMovementCost_BothHexesPavedWithHeavyWoodsUnderlying_ReturnsCostsForPavementTotal1()
    {
        var fromHex = new Hex(new HexCoordinates(0, 0));
        fromHex.AddTerrain(new PavementTerrain());
        fromHex.AddTerrain(new HeavyWoodsTerrain());
        var toHex = new Hex(new HexCoordinates(1, 0));
        toHex.AddTerrain(new PavementTerrain());
        toHex.AddTerrain(new HeavyWoodsTerrain());

        var costs = toHex.GetEnterMovementCost(fromHex, HexSurface.Ground, HexSurface.Ground).ToList();

        costs.Count.ShouldBe(2);
        costs.Any(c => c is HexEnterMovementCost && c.Value == 1).ShouldBeTrue();
        costs.Any(c => c is TerrainMovementCost t && t.TerrainId == MakaMekTerrains.Pavement && t.Value == 0).ShouldBeTrue();
        costs.Sum(c => c.Value).ShouldBe(1);
    }

    [Fact]
    public void GetEnterMovementCost_OnlyDestinationHasPavement_ReturnsCostsForPavementTotal1()
    {
        var fromHex = new Hex(new HexCoordinates(0, 0));
        var toHex = new Hex(new HexCoordinates(1, 0));
        toHex.AddTerrain(new PavementTerrain());

        var costs = toHex.GetEnterMovementCost(fromHex, HexSurface.Ground, HexSurface.Ground).ToList();

        costs.Count.ShouldBe(2);
        costs.Any(c => c is HexEnterMovementCost && c.Value == 1).ShouldBeTrue();
        costs.Any(c => c is TerrainMovementCost t && t.TerrainId == MakaMekTerrains.Pavement && t.Value == 0).ShouldBeTrue();
        costs.Sum(c => c.Value).ShouldBe(1);
    }

    [Fact]
    public void GetEnterMovementCost_OnlyDestinationHasPavementWithHeavyWoodsUnderlying_ReturnsAllTerrainCosts()
    {
        var fromHex = new Hex(new HexCoordinates(0, 0));
        fromHex.AddTerrain(new ClearTerrain());
        var toHex = new Hex(new HexCoordinates(1, 0));
        toHex.AddTerrain(new PavementTerrain());
        toHex.AddTerrain(new HeavyWoodsTerrain());

        var costs = toHex.GetEnterMovementCost(fromHex, HexSurface.Ground, HexSurface.Ground).ToList();

        costs.Count.ShouldBe(3);
        costs.Any(c => c is HexEnterMovementCost && c.Value == 1).ShouldBeTrue();
        costs.Any(c => c is TerrainMovementCost t && t.TerrainId == MakaMekTerrains.Pavement && t.Value == 0).ShouldBeTrue();
        costs.Any(c => c is TerrainMovementCost t && t.TerrainId == MakaMekTerrains.HeavyWoods && t.Value == 2).ShouldBeTrue();
        costs.Sum(c => c.Value).ShouldBe(3);
    }

    [Fact]
    public void GetEnterMovementCost_BothHexesPavedWithDifferentUnderlyingTerrains_ReturnsPavementTotal1()
    {
        var fromHex = new Hex(new HexCoordinates(0, 0));
        fromHex.AddTerrain(new PavementTerrain());
        fromHex.AddTerrain(new ClearTerrain());
        var toHex = new Hex(new HexCoordinates(1, 0));
        toHex.AddTerrain(new PavementTerrain());
        toHex.AddTerrain(new RoughTerrain());

        var costs = toHex.GetEnterMovementCost(fromHex, HexSurface.Ground, HexSurface.Ground).ToList();

        costs.Count.ShouldBe(2);
        costs.Any(c => c is HexEnterMovementCost && c.Value == 1).ShouldBeTrue();
        costs.Any(c => c is TerrainMovementCost t && t.TerrainId == MakaMekTerrains.Pavement && t.Value == 0).ShouldBeTrue();
        costs.Sum(c => c.Value).ShouldBe(1);
    }

    [Fact]
    public void HighlightsChanged_ShouldEmit_WhenHighlightAdded()
    {
        // Arrange
        var sut = new Hex(new HexCoordinates(0, 0));
        var emittedValues = new List<IReadOnlyCollection<IHexHighlightType>>();
        
        using var subscription = sut.HighlightsChanged
            .Subscribe(emittedValues.Add);

        // Act
        sut.AddHighlight(new MovementReachableHighlight(MovementType.Walk));
        
        // Assert - first highlight added
        emittedValues.Count.ShouldBeGreaterThanOrEqualTo(1);
        emittedValues[^1].Count.ShouldBe(1);
        emittedValues[^1].ShouldContain(h => h is MovementReachableHighlight);
        
        // Act - second highlight
        sut.AddHighlight(new AttackReachableHighlight([]));
        
        // Assert - now we should have 2 highlights
        emittedValues.Count.ShouldBeGreaterThanOrEqualTo(2);
        emittedValues[^1].Count.ShouldBe(2);
    }

    [Fact]
    public void HighlightsChanged_ShouldNotEmit_WhenSameHighlightTypeAdded()
    {
        // Arrange
        var sut = new Hex(new HexCoordinates(0, 0));
        var emittedValues = new List<IReadOnlyCollection<IHexHighlightType>>();
        
        using var subscription = sut.HighlightsChanged
            .Subscribe(emittedValues.Add);

        // Act
        sut.AddHighlight(new MovementReachableHighlight(MovementType.Walk));
        sut.AddHighlight(new MovementReachableHighlight(MovementType.Walk)); // Same type, should not emit

        // Assert
        emittedValues.Count.ShouldBe(1);
        emittedValues[0].Count.ShouldBe(1);
    }

    [Fact]
    public void AddHighlight_ShouldAddToHighlightsCollection()
    {
        // Arrange
        var sut = new Hex(new HexCoordinates(0, 0));
        var highlight = new MovementReachableHighlight(MovementType.Walk);

        // Act
        sut.AddHighlight(highlight);

        // Assert
        sut.Highlights.Count.ShouldBe(1);
        sut.Highlights.ShouldContain(highlight);
    }

    [Fact]
    public void RemoveHighlight_ShouldRemoveSpecificType()
    {
        // Arrange
        var sut = new Hex(new HexCoordinates(0, 0));
        sut.AddHighlight(new MovementReachableHighlight(MovementType.Walk));
        sut.AddHighlight(new AttackReachableHighlight([]));

        // Act
        sut.RemoveHighlight<MovementReachableHighlight>();

        // Assert
        sut.Highlights.Count.ShouldBe(1);
        sut.HasHighlight<MovementReachableHighlight>().ShouldBeFalse();
        sut.HasHighlight<AttackReachableHighlight>().ShouldBeTrue();
    }

    [Fact]
    public void RemoveHighlight_ShouldEmitHighlightsChanged()
    {
        // Arrange
        var sut = new Hex(new HexCoordinates(0, 0));
        sut.AddHighlight(new MovementReachableHighlight(MovementType.Walk));
        var emittedValues = new List<IReadOnlyCollection<IHexHighlightType>>();
        
        using var subscription = sut.HighlightsChanged
            .Subscribe(emittedValues.Add);

        // Act
        sut.RemoveHighlight<MovementReachableHighlight>();

        // Assert
        emittedValues.Count.ShouldBe(1);
        emittedValues[0].Count.ShouldBe(0);
    }

    [Fact]
    public void RemoveHighlight_ShouldNotEmit_WhenTypeNotPresent()
    {
        // Arrange
        var sut = new Hex(new HexCoordinates(0, 0));
        var emittedValues = new List<IReadOnlyCollection<IHexHighlightType>>();
        
        using var subscription = sut.HighlightsChanged
            .Subscribe(emittedValues.Add);

        // Act
        sut.RemoveHighlight<MovementReachableHighlight>(); // No highlight of this type

        // Assert
        emittedValues.Count.ShouldBe(0);
    }

    [Fact]
    public void HasHighlight_ShouldReturnTrue_WhenTypePresent()
    {
        // Arrange
        var sut = new Hex(new HexCoordinates(0, 0));
        sut.AddHighlight(new MovementReachableHighlight(MovementType.Walk));

        // Act & Assert
        sut.HasHighlight<MovementReachableHighlight>().ShouldBeTrue();
        sut.HasHighlight<AttackReachableHighlight>().ShouldBeFalse();
    }

    [Fact]
    public void ClearHighlights_ShouldRemoveAllHighlights()
    {
        // Arrange
        var sut = new Hex(new HexCoordinates(0, 0));
        sut.AddHighlight(new MovementReachableHighlight(MovementType.Walk));
        sut.AddHighlight(new AttackReachableHighlight([]));
        sut.AddHighlight(new LosBlockingHighlight(LineOfSightBlockReason.Elevation));

        // Act
        sut.ClearHighlights();

        // Assert
        sut.Highlights.Count.ShouldBe(0);
    }

    [Fact]
    public void ClearHighlights_ShouldEmitHighlightsChanged()
    {
        // Arrange
        var sut = new Hex(new HexCoordinates(0, 0));
        sut.AddHighlight(new MovementReachableHighlight(MovementType.Walk));
        var emittedValues = new List<IReadOnlyCollection<IHexHighlightType>>();
        
        using var subscription = sut.HighlightsChanged
            .Subscribe(emittedValues.Add);

        // Act
        sut.ClearHighlights();

        // Assert
        emittedValues.Count.ShouldBe(1);
        emittedValues[0].Count.ShouldBe(0);
    }

    [Fact]
    public void ClearHighlights_ShouldNotEmit_WhenNoHighlights()
    {
        // Arrange
        var sut = new Hex(new HexCoordinates(0, 0));
        var emittedValues = new List<IReadOnlyCollection<IHexHighlightType>>();
        
        using var subscription = sut.HighlightsChanged
            .Subscribe(emittedValues.Add);

        // Act
        sut.ClearHighlights();

        // Assert
        emittedValues.Count.ShouldBe(0);
    }

    [Fact]
    public void Highlights_ShouldSupportMultipleTypesSimultaneously()
    {
        // Arrange
        var sut = new Hex(new HexCoordinates(0, 0));

        // Act
        sut.AddHighlight(new MovementReachableHighlight(MovementType.Walk));
        sut.AddHighlight(new AttackReachableHighlight([]));
        sut.AddHighlight(new LosBlockingHighlight(LineOfSightBlockReason.Elevation));

        // Assert
        sut.Highlights.Count.ShouldBe(3);
        sut.HasHighlight<MovementReachableHighlight>().ShouldBeTrue();
        sut.HasHighlight<AttackReachableHighlight>().ShouldBeTrue();
        sut.HasHighlight<LosBlockingHighlight>().ShouldBeTrue();
    }

    [Fact]
    public void Dispose_ShouldCompleteSubjectAndDisposeIt()
    {
        // Arrange
        var sut = new Hex(new HexCoordinates(0, 0));
        var completedCalled = false;
        var emittedValues = new List<IReadOnlyCollection<IHexHighlightType>>();
        
        using var subscription = sut.HighlightsChanged
            .Subscribe(
                emittedValues.Add,
                () => completedCalled = true);

        // Act
        sut.AddHighlight(new MovementReachableHighlight(MovementType.Walk)); // Should emit before disposal
        sut.Dispose();

        // Assert
        emittedValues.Count.ShouldBe(1);
        emittedValues[0].Count.ShouldBe(1);
        completedCalled.ShouldBeTrue();
    }

    [Fact]
    public void Dispose_ShouldNotEmitAfterDisposal()
    {
        // Arrange
        var sut = new Hex(new HexCoordinates(0, 0));
        var emittedValues = new List<IReadOnlyCollection<IHexHighlightType>>();
        
        using var subscription = sut.HighlightsChanged
            .Subscribe(emittedValues.Add);

        // Act
        sut.Dispose();
        
        // This should not emit anything since the subject is disposed
        sut.AddHighlight(new MovementReachableHighlight(MovementType.Walk));

        // Assert
        emittedValues.Count.ShouldBe(0);
    }

    [Fact]
    public void GetLevelDifference_ReturnsCorrectDifference()
    {
        // Arrange
        var hex1 = new Hex(new HexCoordinates(1, 1), 5);
        var hex2 = new Hex(new HexCoordinates(2, 2), 3);

        // Act
        var difference = hex1.GetLevelDifference(hex2);

        // Assert
        difference.ShouldBe(2); // 5 - 3 = 2
    }

    [Fact]
    public void GetLevelDifference_ReturnsNegativeWhenOtherHexIsHigher()
    {
        // Arrange
        var hex1 = new Hex(new HexCoordinates(1, 1), 2);
        var hex2 = new Hex(new HexCoordinates(2, 2), 4);

        // Act
        var difference = hex1.GetLevelDifference(hex2);

        // Assert
        difference.ShouldBe(-2); // 2 - 4 = -2
    }

    [Fact]
    public void GetLevelDifference_ReturnsZeroWhenLevelsAreEqual()
    {
        // Arrange
        var hex1 = new Hex(new HexCoordinates(1, 1), 3);
        var hex2 = new Hex(new HexCoordinates(2, 2), 3);

        // Act
        var difference = hex1.GetLevelDifference(hex2);

        // Assert
        difference.ShouldBe(0); // 3 - 3 = 0
    }

    [Fact]
    public void GetLevelDifference_IsSymmetric()
    {
        // Arrange
        var hex1 = new Hex(new HexCoordinates(1, 1), 6);
        var hex2 = new Hex(new HexCoordinates(2, 2), 2);

        // Act
        var difference1 = hex1.GetLevelDifference(hex2);
        var difference2 = hex2.GetLevelDifference(hex1);

        // Assert
        difference1.ShouldBe(4);  // 6 - 2 = 4
        difference2.ShouldBe(-4); // 2 - 6 = -4
        difference1.ShouldBe(-difference2);
    }

    [Fact]
    public void GetLevelDifference_WorksWithNegativeLevels()
    {
        // Arrange
        var hex1 = new Hex(new HexCoordinates(1, 1), -1);
        var hex2 = new Hex(new HexCoordinates(2, 2), -3);

        // Act
        var difference = hex1.GetLevelDifference(hex2);

        // Assert
        difference.ShouldBe(2); // -1 - (-3) = 2
    }

    [Fact]
    public void Dispose_ShouldBeIdempotent()
    {
        // Arrange
        var sut = new Hex(new HexCoordinates(0, 0));
        var completedCalled = false;
        
        using var subscription = sut.HighlightsChanged
            .Subscribe(_ => { }, () => completedCalled = true);

        // Act
        sut.Dispose();
        sut.Dispose(); // Second call should not cause issues

        // Assert
        completedCalled.ShouldBeTrue();
    }

    [Fact]
    public void TerrainsChanged_ShouldEmit_WhenAddTerrainCalled()
    {
        // Arrange
        var sut = new Hex(new HexCoordinates(0, 0));
        var emittedCount = 0;
        using var subscription = sut.TerrainsChanged
            .Subscribe(_ => emittedCount++);

        // Act
        sut.AddTerrain(new HeavyWoodsTerrain());

        // Assert
        emittedCount.ShouldBe(1);
        sut.HasTerrain(MakaMekTerrains.HeavyWoods).ShouldBeTrue();
    }

    [Fact]
    public void TerrainsChanged_ShouldEmit_WhenRemoveTerrainCalled()
    {
        // Arrange
        var sut = new Hex(new HexCoordinates(0, 0));
        sut.AddTerrain(new HeavyWoodsTerrain());
        var emittedCount = 0;
        using var subscription = sut.TerrainsChanged
            .Subscribe(_ => emittedCount++);

        // Act
        sut.RemoveTerrain(MakaMekTerrains.HeavyWoods);

        // Assert
        emittedCount.ShouldBe(1);
        sut.HasTerrain(MakaMekTerrains.HeavyWoods).ShouldBeFalse();
    }

    [Fact]
    public void TerrainsChanged_ShouldNotEmit_WhenRemoveNonExistentTerrain()
    {
        // Arrange
        var sut = new Hex(new HexCoordinates(0, 0));
        var emittedCount = 0;
        using var subscription = sut.TerrainsChanged
            .Subscribe(_ => emittedCount++);

        // Act
        sut.RemoveTerrain(MakaMekTerrains.HeavyWoods);

        // Assert
        emittedCount.ShouldBe(0);
    }

    [Fact]
    public void TerrainsChanged_ShouldEmit_WhenReplaceTerrainsCalled()
    {
        // Arrange
        var sut = new Hex(new HexCoordinates(0, 0));
        sut.AddTerrain(new HeavyWoodsTerrain());
        var emittedCount = 0;
        using var subscription = sut.TerrainsChanged
            .Subscribe(_ => emittedCount++);

        // Act
        sut.ReplaceTerrains([new ClearTerrain(), new RoughTerrain()]);

        // Assert
        emittedCount.ShouldBe(1);
        sut.HasTerrain(MakaMekTerrains.HeavyWoods).ShouldBeFalse();
        sut.HasTerrain(MakaMekTerrains.Clear).ShouldBeTrue();
        sut.HasTerrain(MakaMekTerrains.Rough).ShouldBeTrue();
    }

    [Fact]
    public void TerrainsChanged_ShouldEmit_WhenBridgeReplacedWithRubble()
    {
        // Arrange - simulate bridge collapse
        var sut = new Hex(new HexCoordinates(0, 0));
        sut.AddTerrain(new BridgeTerrain(2, 40));
        var emittedCount = 0;
        using var subscription = sut.TerrainsChanged
            .Subscribe(_ => emittedCount++);

        // Act - simulate what BaseGame.OnBridgeCollapsed does
        sut.RemoveTerrain(MakaMekTerrains.Bridge);
        sut.AddTerrain(new RubbleTerrain());

        // Assert - two mutations = two emissions
        emittedCount.ShouldBe(2);
        sut.HasTerrain(MakaMekTerrains.Bridge).ShouldBeFalse();
        sut.HasTerrain(MakaMekTerrains.Rubble).ShouldBeTrue();
    }

    [Fact]
    public void TerrainsChanged_ShouldComplete_WhenHexDisposed()
    {
        // Arrange
        var sut = new Hex(new HexCoordinates(0, 0));
        var completed = false;
        using var subscription = sut.TerrainsChanged
            .Subscribe(_ => { }, () => completed = true);

        // Act
        sut.Dispose();

        // Assert
        completed.ShouldBeTrue();
    }

    [Fact]
    public void AddTerrain_ShouldNotThrow_WhenCalledAfterDispose()
    {
        var sut = new Hex(new HexCoordinates(0, 0));
        var emittedCount = 0;
        using var subscription = sut.TerrainsChanged.Subscribe(_ => emittedCount++);

        sut.Dispose();
        sut.AddTerrain(new HeavyWoodsTerrain());

        emittedCount.ShouldBe(0);
        sut.HasTerrain(MakaMekTerrains.HeavyWoods).ShouldBeFalse();
    }

    [Fact]
    public void RemoveTerrain_ShouldNotThrow_WhenCalledAfterDispose()
    {
        var sut = new Hex(new HexCoordinates(0, 0));
        sut.AddTerrain(new HeavyWoodsTerrain());
        var emittedCount = 0;
        using var subscription = sut.TerrainsChanged.Subscribe(_ => emittedCount++);

        sut.Dispose();
        sut.RemoveTerrain(MakaMekTerrains.HeavyWoods);

        emittedCount.ShouldBe(0);
        sut.HasTerrain(MakaMekTerrains.HeavyWoods).ShouldBeTrue();
    }

    [Fact]
    public void ReplaceTerrains_ShouldNotThrow_WhenCalledAfterDispose()
    {
        var sut = new Hex(new HexCoordinates(0, 0));
        sut.AddTerrain(new HeavyWoodsTerrain());
        var emittedCount = 0;
        using var subscription = sut.TerrainsChanged.Subscribe(_ => emittedCount++);

        sut.Dispose();
        sut.ReplaceTerrains([new ClearTerrain()]);

        emittedCount.ShouldBe(0);
        sut.HasTerrain(MakaMekTerrains.HeavyWoods).ShouldBeTrue();
    }
}
