using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Map.Pathfinding;
using Shouldly;

namespace Sanet.MakaMek.Map.Tests.Pathfinding;

public class LineOfSightCalculatorTests
{
    [Fact]
    public void Get_ClearPath_ReturnsUnblockedResultWithTargetHex()
    {
        var sut = CreateSut(TraversalTestMap.BuildClearGrid(1, 5));

        var result = sut.Calculate(new HexCoordinates(1, 1), new HexCoordinates(1, 5), 2, 1, null, null, null, null);

        result.HasLineOfSight.ShouldBeTrue();
        result.AttackerLosLevel.ShouldBe(2);
        result.TargetLosLevel.ShouldBe(1);
        result.TotalInterveningFactor.ShouldBe(0);
        result.HexPath.Select(h => h.Hex.Coordinates).ShouldBe(
        [
            new HexCoordinates(1, 2),
            new HexCoordinates(1, 3),
            new HexCoordinates(1, 4),
            new HexCoordinates(1, 5)
        ]);
    }

    [Fact]
    public void Get_WalksTheSegmentsProducedByLineTo()
    {
        var grid = TraversalTestMap.BuildClearGrid(6, 5);
        var sut = CreateSut(grid);
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(6, 1);

        var result = sut.Calculate(from, to, 2, 1, null, null, null, null);

        var expectedPath = from.LineTo(to).Select(s => s.MainOption).Skip(1).ToList();
        result.HexPath.Select(h => h.Hex.Coordinates).ShouldBe(expectedPath);
    }

    [Fact]
    public void Get_OffMapCoordinates_ReturnsInvalidCoordinatesBlock()
    {
        var sut = CreateSut(TraversalTestMap.BuildClearGrid(3, 3));
        var from = new HexCoordinates(9, 9);
        var to = new HexCoordinates(1, 1);

        var result = sut.Calculate(from, to, 0, 0, null, null, null, null);

        result.HasLineOfSight.ShouldBeFalse();
        result.BlockReason.ShouldBe(LineOfSightBlockReason.InvalidCoordinates);
        result.BlockingHexCoordinates.ShouldBe(from);
        result.HexPath.ShouldBeEmpty();
        result.TotalInterveningFactor.ShouldBe(0);
    }

    [Fact]
    public void Get_MissingInterveningHex_ReturnsInvalidCoordinatesBlock()
    {
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(1, 5);
        var mainLine = from.LineTo(to).Select(s => s.MainOption).ToList();
        var missing = mainLine[2];

        var grid = new HexGrid(1, 5, "test.biome");
        foreach (var coordinates in mainLine.Where(c => c != missing))
        {
            grid.AddHex(TraversalTestMap.CreateHex(coordinates.Q, coordinates.R, 0, new ClearTerrain()));
        }

        var sut = CreateSut(grid);

        var result = sut.Calculate(from, to, 2, 2, null, null, null, null);

        result.HasLineOfSight.ShouldBeFalse();
        result.BlockReason.ShouldBe(LineOfSightBlockReason.InvalidCoordinates);
        result.BlockingHexCoordinates.ShouldBe(missing);
    }

    [Fact]
    public void Get_AccumulatedTerrainFactor_BlocksWhenThresholdReached()
    {
        var grid = TraversalTestMap.BuildClearGrid(1, 5);
        grid.AddHex(TraversalTestMap.CreateHex(1, 2, 0, new LightWoodsTerrain()));
        grid.AddHex(TraversalTestMap.CreateHex(1, 3, 0, new LightWoodsTerrain()));
        grid.AddHex(TraversalTestMap.CreateHex(1, 4, 0, new LightWoodsTerrain()));
        var sut = CreateSut(grid);

        var result = sut.Calculate(new HexCoordinates(1, 1), new HexCoordinates(1, 5), 2, 1, null, null, null, null);

        result.HasLineOfSight.ShouldBeFalse();
        result.BlockReason.ShouldBe(LineOfSightBlockReason.InterveningTerrain);
        result.BlockingHexCoordinates.ShouldBe(new HexCoordinates(1, 4));
        result.TotalInterveningFactor.ShouldBe(3);
        result.HexPath.Count.ShouldBe(3);
    }

    [Fact]
    public void Get_HexBaseLevelAboveLosLine_BlocksForElevation()
    {
        var grid = TraversalTestMap.BuildClearGrid(1, 5);
        grid.AddHex(TraversalTestMap.CreateHex(1, 3, 2, new ClearTerrain()));
        var sut = CreateSut(grid);

        var result = sut.Calculate(new HexCoordinates(1, 1), new HexCoordinates(1, 5), 2, 1, null, null, null, null);

        result.HasLineOfSight.ShouldBeFalse();
        result.BlockReason.ShouldBe(LineOfSightBlockReason.Elevation);
        result.BlockingHexCoordinates.ShouldBe(new HexCoordinates(1, 3));
        result.TotalInterveningFactor.ShouldBe(0);
    }

    [Fact]
    public void Get_SubmergedTarget_BlocksForWaterSubmersion()
    {
        var grid = TraversalTestMap.BuildClearGrid(1, 3);
        grid.AddHex(TraversalTestMap.CreateHex(1, 2, 0, new WaterTerrain(-1)));
        var sut = CreateSut(grid);

        var result = sut.Calculate(new HexCoordinates(1, 1), new HexCoordinates(1, 2), 1, 0, null, HexSurface.Ground, null, null);

        result.HasLineOfSight.ShouldBeFalse();
        result.BlockReason.ShouldBe(LineOfSightBlockReason.WaterSubmersion);
        result.BlockingHexCoordinates.ShouldBe(new HexCoordinates(1, 2));
        result.HexPath.ShouldBeEmpty();
        result.TotalInterveningFactor.ShouldBe(0);
    }

    [Fact]
    public void Get_SameHex_ReturnsUnblockedWithSingleTargetHex()
    {
        var sut = CreateSut(TraversalTestMap.BuildClearGrid(3, 3));
        var coordinates = new HexCoordinates(2, 2);

        var result = sut.Calculate(coordinates, coordinates, 1, 0, null, null, null, null);

        result.HasLineOfSight.ShouldBeTrue();
        result.HexPath.Count.ShouldBe(1);
        result.HexPath[0].Hex.Coordinates.ShouldBe(coordinates);
    }

    [Fact]
    public void Get_DividedLine_ResolvesTheDefenderFavouringOption()
    {
        var grid = TraversalTestMap.BuildClearGrid(10, 10);
        grid.AddHex(TraversalTestMap.CreateHex(3, 3, 0, new HeavyWoodsTerrain()));
        grid.AddHex(TraversalTestMap.CreateHex(4, 2, 0, new HeavyWoodsTerrain()));
        var sut = CreateSut(grid);

        var result = sut.Calculate(new HexCoordinates(2, 2), new HexCoordinates(6, 2), 2, 0, null, null, null, null);

        result.HasLineOfSight.ShouldBeFalse();
    }

    [Fact]
    public void Get_AirborneBaseLevel_OverridesStandingLevel()
    {
        var sut = CreateSut(TraversalTestMap.BuildGoldenGrid());

        var result = sut.Calculate(new HexCoordinates(1, 1), new HexCoordinates(6, 5), 1, 1, null, null, 6, null);

        result.HasLineOfSight.ShouldBeTrue();
        result.AttackerLosLevel.ShouldBe(7);
        result.TargetLosLevel.ShouldBe(1);
        result.TotalInterveningFactor.ShouldBe(0);
    }

    [Fact]
    public void Get_WithoutCacheClear_ReusesResolvedPath()
    {
        var grid = TraversalTestMap.BuildClearGrid(10, 10);
        var cache = new LineOfSightCache();
        var sut = new LineOfSightCalculator(grid, cache);
        var from = new HexCoordinates(2, 2);
        var to = new HexCoordinates(6, 2);

        sut.Calculate(from, to, 2, 2, null, null, null, null).HasLineOfSight.ShouldBeTrue();

        grid.AddHex(TraversalTestMap.CreateHex(3, 3, 0, new HeavyWoodsTerrain()));
        grid.AddHex(TraversalTestMap.CreateHex(4, 2, 0, new HeavyWoodsTerrain()));

        var cachedHit = sut.Calculate(from, to, 2, 2, null, null, null, null);
        cachedHit.HasLineOfSight.ShouldBeTrue();
        cachedHit.TotalInterveningFactor.ShouldBe(2);

        cache.Clear();

        sut.Calculate(from, to, 2, 2, null, null, null, null).HasLineOfSight.ShouldBeFalse();
    }

    [Fact]
    public void Get_InterveningHillAdjacentToAttackerAtOrAboveAttackerLosLevel_BlocksForElevation()
    {
        // Regression for #1966: TW p.100 adjacent-to-attacker clause.
        // Attacker LOS 2 (level 0 + height 2), target LOS 5 (level 3 + height 2).
        // Intervening hex is level 3, adjacent to attacker. Interpolated LOS is 3.5, so the
        // old interpolation-only check would miss it, but the adjacent-attacker rule blocks it.
        var grid = TraversalTestMap.BuildClearGrid(1, 3);
        grid.AddHex(TraversalTestMap.CreateHex(1, 2, 3, new ClearTerrain()));
        grid.AddHex(TraversalTestMap.CreateHex(1, 3, 3, new ClearTerrain()));
        var sut = CreateSut(grid);

        var result = sut.Calculate(new HexCoordinates(1, 1), new HexCoordinates(1, 3), 2, 2, null, null, null, null);

        result.HasLineOfSight.ShouldBeFalse();
        result.BlockReason.ShouldBe(LineOfSightBlockReason.Elevation);
        result.BlockingHexCoordinates.ShouldBe(new HexCoordinates(1, 2));
    }

    [Fact]
    public void Get_InterveningHillAdjacentToTargetAtOrAboveTargetLosLevel_BlocksForElevation()
    {
        // Mirror of the adjacent-attacker clause for the target side.
        // Attacker LOS 5 (level 3 + height 2), target LOS 2 (level 0 + height 2).
        // Intervening hex is level 3, adjacent to target. Interpolated LOS is 3.5.
        var grid = TraversalTestMap.BuildClearGrid(1, 3);
        grid.AddHex(TraversalTestMap.CreateHex(1, 1, 3, new ClearTerrain()));
        grid.AddHex(TraversalTestMap.CreateHex(1, 2, 3, new ClearTerrain()));
        var sut = CreateSut(grid);

        var result = sut.Calculate(new HexCoordinates(1, 1), new HexCoordinates(1, 3), 2, 2, null, null, null, null);

        result.HasLineOfSight.ShouldBeFalse();
        result.BlockReason.ShouldBe(LineOfSightBlockReason.Elevation);
        result.BlockingHexCoordinates.ShouldBe(new HexCoordinates(1, 2));
    }

    [Fact]
    public void Get_DividedLine_BothOptionsAdjacentToAttackerBlock_WhenAtOrAboveAttackerLosLevel()
    {
        // Regression for #1966: both divided options adjacent to attacker are at/above attacker
        // LOS level, so LOS is blocked regardless of defender choice.
        // Divided line (2,2)->(4,2): options are (3,2) and (3,3), both distance 1 from attacker.
        var grid = TraversalTestMap.BuildClearGrid(5, 5);
        grid.AddHex(TraversalTestMap.CreateHex(3, 2, 2, new ClearTerrain()));
        grid.AddHex(TraversalTestMap.CreateHex(3, 3, 3, new LightWoodsTerrain()));
        grid.AddHex(TraversalTestMap.CreateHex(4, 2, 3, new LightWoodsTerrain()));
        var sut = CreateSut(grid);

        var from = new HexCoordinates(2, 2);
        var to = new HexCoordinates(4, 2);
        var line = from.LineTo(to);
        var intervening = line.Skip(1).SkipLast(1).ToList();
        intervening.Count.ShouldBe(1);
        intervening[0].SecondOption.ShouldNotBeNull();
        intervening[0].MainOption.DistanceTo(from).ShouldBe(1);
        intervening[0].SecondOption!.DistanceTo(from).ShouldBe(1);

        // Attacker LOS 2 (level 0 + height 2), target LOS 5 (level 3 + height 2).
        // Interpolated LOS at the intervening hex is 3.5, so old interpolation-only logic would
        // NOT block level 2 or 3. Both options are adjacent to attacker and >= attacker LOS 2.
        var result = sut.Calculate(from, to, 2, 2, null, null, null, null);

        result.HasLineOfSight.ShouldBeFalse();
        result.BlockReason.ShouldBe(LineOfSightBlockReason.Elevation);
    }

    [Fact]
    public void Get_NonAdjacentHillBelowBothUnits_DoesNotBlock()
    {
        // Preserves existing behavior: a hill below both unit LOS levels and not adjacent to
        // either endpoint does not intervene when below the interpolated LOS line.
        var grid = TraversalTestMap.BuildClearGrid(1, 5);
        grid.AddHex(TraversalTestMap.CreateHex(1, 3, 1, new ClearTerrain()));
        var sut = CreateSut(grid);

        // Both LOS levels are 4 (level 0 + height 4). Interpolated is 4 everywhere.
        // Hex base is 1 < 4 and not adjacent to attacker/target (distance 2 from each).
        var result = sut.Calculate(new HexCoordinates(1, 1), new HexCoordinates(1, 5), 4, 4, null, null, null, null);

        result.HasLineOfSight.ShouldBeTrue();
    }

    [Fact]
    public void Get_AdjacentTerrainFeatureBelowInterpolatedLos_ContributesInterveningFactor()
    {
        // Feature ceiling reaches attacker adjacency threshold even though base is below LOS line.
        // Attacker LOS 2 (0+2), target LOS 5 (3+2), interpolated at middle hex is 3.5.
        // Light woods on level-0 hex: ceiling 2 >= attacker LOS 2, so it intervenes by adjacency.
        var grid = TraversalTestMap.BuildClearGrid(1, 3);
        grid.AddHex(TraversalTestMap.CreateHex(1, 2, 0, new LightWoodsTerrain()));
        grid.AddHex(TraversalTestMap.CreateHex(1, 3, 3, new ClearTerrain()));
        var sut = CreateSut(grid);

        var result = sut.Calculate(new HexCoordinates(1, 1), new HexCoordinates(1, 3), 2, 2, null, null, null, null);

        result.HasLineOfSight.ShouldBeTrue();
        result.TotalInterveningFactor.ShouldBe(1);
    }

    [Fact]
    public void Get_AdjacentTerrainFeatureBelowInterpolatedLos_CanAccumulateToBlock()
    {
        // Feature case from #1966 plan: a terrain feature whose ceiling reaches the adjacency
        // threshold contributes even if the hex base is below the interpolated LOS line.
        // Attacker LOS 2 (0+2), target LOS 5 (3+2). Intervening hex (1,2) is adjacent to attacker:
        // base 0 is below interpolated 3.5, but light-woods ceiling 2 >= attacker LOS 2.
        // Two more woods hexes along the line contribute by the "both units" / interpolation-compatible
        // clause (same-level endpoints would also work); here we use a flat high line so all qualify.
        var grid = TraversalTestMap.BuildClearGrid(1, 5);
        grid.AddHex(TraversalTestMap.CreateHex(1, 2, 0, new LightWoodsTerrain()));
        grid.AddHex(TraversalTestMap.CreateHex(1, 3, 0, new LightWoodsTerrain()));
        grid.AddHex(TraversalTestMap.CreateHex(1, 4, 0, new LightWoodsTerrain()));
        var sut = CreateSut(grid);

        // Both LOS 2 (level 0 + height 2): all three ceilings are 2 >= 2, so all contribute.
        var result = sut.Calculate(new HexCoordinates(1, 1), new HexCoordinates(1, 5), 2, 2, null, null, null, null);

        result.HasLineOfSight.ShouldBeFalse();
        result.BlockReason.ShouldBe(LineOfSightBlockReason.InterveningTerrain);
        result.TotalInterveningFactor.ShouldBe(3);
    }

    [Fact]
    public void Get_UnitWithZeroLosLevel_BlocksAdjacentHill()
    {
        // Unit queries must use the TW predicate even when standing level plus height is zero.
        var grid = TraversalTestMap.BuildClearGrid(1, 3);
        grid.AddHex(TraversalTestMap.CreateHex(1, 1, -2, new ClearTerrain()));
        grid.AddHex(TraversalTestMap.CreateHex(1, 2, 1, new ClearTerrain()));
        grid.AddHex(TraversalTestMap.CreateHex(1, 3, 1, new ClearTerrain()));
        var sut = CreateSut(grid);

        var result = sut.Calculate(new HexCoordinates(1, 1), new HexCoordinates(1, 3), 2, 2, null, null, null, null);

        result.AttackerLosLevel.ShouldBe(0);
        result.TargetLosLevel.ShouldBe(3);
        result.HasLineOfSight.ShouldBeFalse();
        result.BlockReason.ShouldBe(LineOfSightBlockReason.Elevation);
        result.BlockingHexCoordinates.ShouldBe(new HexCoordinates(1, 2));
    }

    [Fact]
    public void Get_HeightlessQueryToElevatedHex_DoesNotApplyUnitAdjacencyRule()
    {
        // A heightless target on elevated ground has a positive LOS level, but it is not a unit.
        var grid = TraversalTestMap.BuildClearGrid(1, 3);
        grid.AddHex(TraversalTestMap.CreateHex(1, 2, 2, new ClearTerrain()));
        grid.AddHex(TraversalTestMap.CreateHex(1, 3, 3, new ClearTerrain()));
        var sut = CreateSut(grid);

        var heightlessResult = sut.Calculate(
            new HexCoordinates(1, 1), new HexCoordinates(1, 3), 2, 0, null, null, null, null,
            isHeightlessQuery: true);

        heightlessResult.TargetLosLevel.ShouldBe(3);
        heightlessResult.HasLineOfSight.ShouldBeTrue();

        var unitResult = sut.Calculate(
            new HexCoordinates(1, 1), new HexCoordinates(1, 3), 2, 0, null, null, null, null);

        unitResult.HasLineOfSight.ShouldBeFalse();
        unitResult.BlockReason.ShouldBe(LineOfSightBlockReason.Elevation);
    }

    [Fact]
    public void Get_DividedLine_PrefersElevationBlockingOptionOverHigherRawFactor()
    {
        // The main option is an adjacent hill that blocks; the secondary option only has woods factor.
        var grid = TraversalTestMap.BuildClearGrid(5, 5);
        grid.AddHex(TraversalTestMap.CreateHex(3, 2, 2, new ClearTerrain()));
        grid.AddHex(TraversalTestMap.CreateHex(3, 3, 0, new LightWoodsTerrain()));
        grid.AddHex(TraversalTestMap.CreateHex(4, 2, 3, new ClearTerrain()));
        var sut = CreateSut(grid);

        var result = sut.Calculate(
            new HexCoordinates(2, 2), new HexCoordinates(4, 2), 2, 2, null, null, null, null);

        result.HasLineOfSight.ShouldBeFalse();
        result.BlockReason.ShouldBe(LineOfSightBlockReason.Elevation);
        result.BlockingHexCoordinates.ShouldBe(new HexCoordinates(3, 2));
    }

    [Fact]
    public void Get_NonAdjacentHillAboveSlopedLosLine_BlocksForElevation()
    {
        // Attacker LOS 10 (level 8 + height 2), target LOS 2 (level 0 + height 2), interpolated 6.
        // The level-7 hill is non-adjacent to both endpoints but still rises above the LOS line.
        var grid = TraversalTestMap.BuildClearGrid(1, 5);
        grid.AddHex(TraversalTestMap.CreateHex(1, 1, 8, new ClearTerrain()));
        grid.AddHex(TraversalTestMap.CreateHex(1, 3, 7, new ClearTerrain()));
        var sut = CreateSut(grid);

        var result = sut.Calculate(new HexCoordinates(1, 1), new HexCoordinates(1, 5), 2, 2, null, null, null, null);

        result.HasLineOfSight.ShouldBeFalse();
        result.BlockReason.ShouldBe(LineOfSightBlockReason.Elevation);
        result.BlockingHexCoordinates.ShouldBe(new HexCoordinates(1, 3));
    }

    [Fact]
    public void Get_ElevationBlockedHill_IncludesTerrainFactorInTotal()
    {
        var grid = TraversalTestMap.BuildClearGrid(1, 3);
        grid.AddHex(TraversalTestMap.CreateHex(1, 2, 2, new LightWoodsTerrain()));
        var sut = CreateSut(grid);

        var result = sut.Calculate(new HexCoordinates(1, 1), new HexCoordinates(1, 3), 2, 1, null, null, null, null);

        result.BlockReason.ShouldBe(LineOfSightBlockReason.Elevation);
        result.TotalInterveningFactor.ShouldBe(1);
    }

    [Fact]
    public void Get_Unblocked_TotalInterveningFactorExcludesTargetEntry()
    {
        var grid = TraversalTestMap.BuildClearGrid(1, 3);
        grid.AddHex(TraversalTestMap.CreateHex(1, 2, 0, new LightWoodsTerrain()));
        grid.AddHex(TraversalTestMap.CreateHex(1, 3, 0, new HeavyWoodsTerrain()));
        var sut = CreateSut(grid);

        var result = sut.Calculate(new HexCoordinates(1, 1), new HexCoordinates(1, 3), 2, 2, null, null, null, null);

        result.HasLineOfSight.ShouldBeTrue();
        result.HexPath.Select(h => (h.Hex.Coordinates, h.InterveningFactor)).ShouldBe(
        [
            (new HexCoordinates(1, 2), 1),
            (new HexCoordinates(1, 3), 2)
        ]);
        result.TotalInterveningFactor.ShouldBe(1);
    }

    [Fact]
    public void Get_Blocked_PathStopsAtBlockingHexAndExcludesTarget()
    {
        var grid = TraversalTestMap.BuildClearGrid(1, 5);
        grid.AddHex(TraversalTestMap.CreateHex(1, 2, 0, new LightWoodsTerrain()));
        grid.AddHex(TraversalTestMap.CreateHex(1, 3, 0, new LightWoodsTerrain()));
        grid.AddHex(TraversalTestMap.CreateHex(1, 4, 0, new LightWoodsTerrain()));
        var sut = CreateSut(grid);

        var result = sut.Calculate(new HexCoordinates(1, 1), new HexCoordinates(1, 5), 2, 1, null, null, null, null);

        result.HasLineOfSight.ShouldBeFalse();
        result.HexPath[^1].Hex.Coordinates.ShouldBe(result.BlockingHexCoordinates);
        result.HexPath.ShouldNotContain(h => h.Hex.Coordinates == new HexCoordinates(1, 5));
        result.TotalInterveningFactor.ShouldBe(3);
    }

    [Fact]
    public void UnblockedFactory_MatchesCalculatorResult()
    {
        var grid = TraversalTestMap.BuildClearGrid(1, 3);
        grid.AddHex(TraversalTestMap.CreateHex(1, 2, 0, new LightWoodsTerrain()));
        grid.AddHex(TraversalTestMap.CreateHex(1, 3, 0, new HeavyWoodsTerrain()));
        var sut = CreateSut(grid);

        var calculatorResult = sut.Calculate(new HexCoordinates(1, 1), new HexCoordinates(1, 3), 2, 2, null, null, null, null);
        var factoryResult = LineOfSightResult.Unblocked(
            calculatorResult.From,
            calculatorResult.To,
            calculatorResult.AttackerLosLevel,
            calculatorResult.TargetLosLevel,
            calculatorResult.HexPath);

        factoryResult.HasLineOfSight.ShouldBe(calculatorResult.HasLineOfSight);
        factoryResult.HexPath.ShouldBeSameAs(calculatorResult.HexPath);
        factoryResult.TotalInterveningFactor.ShouldBe(calculatorResult.TotalInterveningFactor);
    }

    [Fact]
    public void BlockedFactory_MatchesCalculatorResult()
    {
        var grid = TraversalTestMap.BuildClearGrid(1, 5);
        grid.AddHex(TraversalTestMap.CreateHex(1, 2, 0, new LightWoodsTerrain()));
        grid.AddHex(TraversalTestMap.CreateHex(1, 3, 0, new LightWoodsTerrain()));
        grid.AddHex(TraversalTestMap.CreateHex(1, 4, 0, new LightWoodsTerrain()));
        var sut = CreateSut(grid);

        var calculatorResult = sut.Calculate(new HexCoordinates(1, 1), new HexCoordinates(1, 5), 2, 1, null, null, null, null);
        var factoryResult = LineOfSightResult.Blocked(
            calculatorResult.From,
            calculatorResult.To,
            calculatorResult.BlockingHexCoordinates!,
            calculatorResult.BlockReason!.Value,
            calculatorResult.AttackerLosLevel,
            calculatorResult.TargetLosLevel,
            calculatorResult.HexPath);

        factoryResult.HasLineOfSight.ShouldBe(calculatorResult.HasLineOfSight);
        factoryResult.HexPath.ShouldBeSameAs(calculatorResult.HexPath);
        factoryResult.BlockingHexCoordinates.ShouldBe(calculatorResult.BlockingHexCoordinates);
        factoryResult.BlockReason.ShouldBe(calculatorResult.BlockReason);
        factoryResult.TotalInterveningFactor.ShouldBe(calculatorResult.TotalInterveningFactor);
    }

    private static LineOfSightCalculator CreateSut(IHexGrid grid)
    {
        return new LineOfSightCalculator(grid, new LineOfSightCache());
    }
}
