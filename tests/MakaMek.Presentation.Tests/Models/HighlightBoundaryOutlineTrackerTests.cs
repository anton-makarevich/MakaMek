using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Services;
using Sanet.MakaMek.Presentation.Models;
using Sanet.MakaMek.Presentation.Models.Highlights;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.Models;

public class HighlightBoundaryOutlineTrackerTests
{
    [Fact]
    public void UpdateFor_ComputesTheBoundaryMasksForTheRegion()
    {
        // Arrange
        var tracker = new HighlightBoundaryOutlineTracker(new TerrainBitmaskService());
        var center = new HexCoordinates(1, 2);
        var top = center.GetNeighbour(HexDirection.Top);

        // Act
        var changed = tracker.UpdateFor(
            new HashSet<HexCoordinates> { center, top },
            new MovementReachableHighlight(MovementType.Walk));

        // Assert
        changed.ShouldBeTrue();
        tracker.Outlines.Count.ShouldBe(2);
        tracker.Outlines[center].EdgeMask.ShouldBe((byte)0b111110);
        tracker.Outlines[top].EdgeMask.ShouldBe((byte)0b110111);
        tracker.Outlines[center].HighlightType.ShouldBeOfType<MovementReachableHighlight>();
    }

    [Fact]
    public void UpdateFor_MergesOutlinesOfDifferentHighlightTypes()
    {
        // Arrange
        var tracker = new HighlightBoundaryOutlineTracker(new TerrainBitmaskService());
        var movement = new HexCoordinates(1, 1);
        var attack = new HexCoordinates(2, 2);
        var attackNeighbour = attack.GetNeighbour(HexDirection.Top);

        // Act
        tracker.UpdateFor(
            new HashSet<HexCoordinates> { movement },
            new MovementReachableHighlight(MovementType.Walk));
        tracker.UpdateFor(
            new HashSet<HexCoordinates> { attack, attackNeighbour },
            new AttackReachableHighlight(["Medium Laser"]));

        // Assert
        tracker.Outlines.Count.ShouldBe(3);
        tracker.Outlines[movement].HighlightType.ShouldBeOfType<MovementReachableHighlight>();
        tracker.Outlines[attack].HighlightType.ShouldBeOfType<AttackReachableHighlight>();
        tracker.Outlines[attackNeighbour].HighlightType.ShouldBeOfType<AttackReachableHighlight>();
    }

    [Fact]
    public void BuildForRegions_GroupsCoordinatesByHighlightType()
    {
        // Arrange
        var tracker = new HighlightBoundaryOutlineTracker(new TerrainBitmaskService());
        var movement = new HexCoordinates(1, 1);
        var attack = new HexCoordinates(2, 2);
        var attackNeighbour = attack.GetNeighbour(HexDirection.Top);

        var regions = new Dictionary<HexCoordinates, IHexHighlightType>
        {
            { movement, new MovementReachableHighlight(MovementType.Walk) },
            { attack, new AttackReachableHighlight(["Medium Laser"]) },
            { attackNeighbour, new AttackReachableHighlight(["Medium Laser"]) }
        };

        // Act
        var changed = tracker.BuildForRegions(regions);

        // Assert
        changed.ShouldBeTrue();
        tracker.Outlines.Count.ShouldBe(3);
        tracker.Outlines[movement].HighlightType.ShouldBeOfType<MovementReachableHighlight>();
        tracker.Outlines[attack].HighlightType.ShouldBeOfType<AttackReachableHighlight>();
        tracker.Outlines[attackNeighbour].HighlightType.ShouldBeOfType<AttackReachableHighlight>();
    }

    [Fact]
    public void BuildForRegions_OutlinesAdjacentMovementTypesSeparately()
    {
        // Arrange
        var tracker = new HighlightBoundaryOutlineTracker(new TerrainBitmaskService());
        var walk = new HexCoordinates(2, 2);
        var run = walk.GetNeighbour(HexDirection.Top);

        // Act
        tracker.BuildForRegions(new Dictionary<HexCoordinates, IHexHighlightType>
        {
            { walk, new MovementReachableHighlight(MovementType.Walk) },
            { run, new MovementReachableHighlight(MovementType.Run) }
        });

        // Assert: neither hex shares its region, so all six edges of both are drawn.
        tracker.Outlines[walk].EdgeMask.ShouldBe((byte)0b111111);
        tracker.Outlines[run].EdgeMask.ShouldBe((byte)0b111111);
        tracker.Outlines[run].HighlightType.ShouldBe(new MovementReachableHighlight(MovementType.Run));
    }

    [Fact]
    public void BuildForRegions_ReplacesThePreviousOutlines()
    {
        // Arrange
        var tracker = new HighlightBoundaryOutlineTracker(new TerrainBitmaskService());
        tracker.UpdateFor(
            new HashSet<HexCoordinates> { new(1, 1) },
            new MovementReachableHighlight(MovementType.Walk));

        // Act
        tracker.BuildForRegions(new Dictionary<HexCoordinates, IHexHighlightType>
        {
            { new HexCoordinates(2, 2), new AttackReachableHighlight(["Medium Laser"]) }
        });

        // Assert
        tracker.Outlines.Count.ShouldBe(1);
        tracker.Outlines.Keys.ShouldContain(new HexCoordinates(2, 2));
    }

    [Fact]
    public void UpdateFor_WithoutABitmaskServiceLeavesNoOutlines()
    {
        // Arrange
        var tracker = new HighlightBoundaryOutlineTracker(null);

        // Act
        var changed = tracker.UpdateFor(
            new HashSet<HexCoordinates> { new(1, 1) },
            new MovementReachableHighlight(MovementType.Walk));

        // Assert
        changed.ShouldBeFalse();
        tracker.Outlines.ShouldBeEmpty();
    }

    [Fact]
    public void BuildForRegions_WithoutABitmaskServiceLeavesNoOutlines()
    {
        // Arrange
        var tracker = new HighlightBoundaryOutlineTracker(null);

        // Act
        var changed = tracker.BuildForRegions(new Dictionary<HexCoordinates, IHexHighlightType>
        {
            { new HexCoordinates(1, 1), new MovementReachableHighlight(MovementType.Walk) }
        });

        // Assert
        changed.ShouldBeFalse();
        tracker.Outlines.ShouldBeEmpty();
    }

    [Fact]
    public void RemoveFor_DropsOnlyTheProvidedCoordinates()
    {
        // Arrange
        var tracker = new HighlightBoundaryOutlineTracker(new TerrainBitmaskService());
        var first = new HexCoordinates(1, 1);
        var second = new HexCoordinates(1, 2);
        tracker.UpdateFor(
            new HashSet<HexCoordinates> { first, second },
            new MovementReachableHighlight(MovementType.Walk));

        // Act
        var changed = tracker.RemoveFor(new HashSet<HexCoordinates> { first });

        // Assert
        changed.ShouldBeTrue();
        tracker.Outlines.Count.ShouldBe(1);
        tracker.Outlines.ContainsKey(first).ShouldBeFalse();
        tracker.Outlines.ContainsKey(second).ShouldBeTrue();
    }

    [Fact]
    public void RemoveFor_WithNoOutlinesReportsNoChange()
    {
        // Arrange
        var tracker = new HighlightBoundaryOutlineTracker(new TerrainBitmaskService());

        // Act
        var changed = tracker.RemoveFor(new HashSet<HexCoordinates> { new(1, 1) });

        // Assert
        changed.ShouldBeFalse();
    }

    [Fact]
    public void Clear_DropsEveryOutlineAndReportsTheChange()
    {
        // Arrange
        var tracker = new HighlightBoundaryOutlineTracker(new TerrainBitmaskService());
        tracker.UpdateFor(
            new HashSet<HexCoordinates> { new(1, 1) },
            new MovementReachableHighlight(MovementType.Walk));

        // Act
        var changed = tracker.Clear();

        // Assert
        changed.ShouldBeTrue();
        tracker.Outlines.ShouldBeEmpty();
    }

    [Fact]
    public void Clear_WithNoOutlinesReportsNoChange()
    {
        // Arrange
        var tracker = new HighlightBoundaryOutlineTracker(new TerrainBitmaskService());

        // Act
        var changed = tracker.Clear();

        // Assert
        changed.ShouldBeFalse();
    }
}
