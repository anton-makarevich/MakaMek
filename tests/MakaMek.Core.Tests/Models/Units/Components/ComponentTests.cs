using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Units.Components;
using Shouldly;
using Sanet.MakaMek.Core.Exceptions;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Components;
using Sanet.MakaMek.Core.Models.Units.Components.Engines;
using Sanet.MakaMek.Core.Models.Units.Components.Internal.Actuators;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;

namespace Sanet.MakaMek.Core.Tests.Models.Units.Components;

public class ComponentTests
{
    private class TestComponent(string name, int size = 1, int healthPoints = 1) : Component(new EquipmentDefinition(
        name,
        MakaMekComponent.Masc,
        0,
        size,
        healthPoints));
    
    private class TestUnitPart(string name, PartLocation location, int maxArmor, int maxStructure, int slots)
        : UnitPart(name, location, maxArmor, maxStructure, slots)
    {
        internal override bool CanBeBlownOff => true;

        public override IReadOnlyList<WeaponConfigurationOptions> GetWeaponsConfigurationOptions(HexPosition? forwardPosition = null)
        {
            return [];
        }
    }

    [Fact]
    public void Constructor_InitializesCorrectly()
    {
        // Arrange & Act
        var sut = new TestComponent("Test Component");

        // Assert
        sut.Name.ShouldBe("Test Component");
        sut.IsDestroyed.ShouldBeFalse();
        sut.IsActive.ShouldBeTrue();
        sut.IsMounted.ShouldBeFalse();
    }

    [Fact]
    public void Mount_SetsIsMountedToTrue()
    {
        // Arrange
        var sut = new TestComponent("Test Component");
        var unitPart = new TestUnitPart("Test Part", PartLocation.LeftArm, 10, 5, 10);


        // Act
        sut.Mount(unitPart,[0]);

        // Assert
        sut.IsMounted.ShouldBeTrue();
        sut.MountedAtFirstLocationSlots.ShouldBe([0]);
    }

    [Fact]
    public void Mount_ShouldHandleNonConsecutiveSlots()
    {
        // Arrange
        var sut = new TestComponent("Test Component", 3);
        var unitPart = new TestUnitPart("Test Part", PartLocation.LeftArm, 10, 5, 10);


        // Act
        sut.Mount( unitPart,[2,4,5]);

        // Assert
        sut.IsMounted.ShouldBeTrue();
        sut.MountedAtFirstLocationSlots.ShouldBe([2, 4, 5]);
    }

    [Fact]
    public void Mount_ShouldThrowWhenSlotsContainDuplicates()
    {
        // Arrange
        var sut = new TestComponent("Test Component", 3);
        var unitPart = new TestUnitPart("Test Part", PartLocation.LeftArm, 10, 5, 10);

        // Act & Assert
        Should.Throw<ComponentException>(() => sut.Mount(unitPart, [2, 2, 3]))
            .Message.ShouldBe("Slot assignments cannot contain duplicates.");
    }

    [Fact]
    public void Mount_ShouldThrowWhenSlotsExceedUnitPartCapacity()
    {
        // Arrange
        var sut = new TestComponent("Test Component", 2);
        var unitPart = new TestUnitPart("Test Part", PartLocation.LeftArm, 10, 5, 10);

        // Act & Assert
        Should.Throw<ComponentException>(() => sut.Mount(unitPart, [9, 10]))
            .Message.ShouldBe("Slot assignment exceeds available slots of the unit part.");
    }

    [Fact]
    public void Mount_ShouldNotPartiallyMount_WhenLaterSlotRangeIsInvalid()
    {
        var sut = new TestComponent("Test Component", 3);
        var unitPart = new TestUnitPart("Test Part", PartLocation.LeftArm, 10, 5, 3);

        Should.Throw<ComponentException>(() => sut.Mount(unitPart, [0, 2, 3]));

        sut.IsMounted.ShouldBeFalse();
        sut.SlotAssignments.ShouldBeEmpty();
    }

    [Fact]
    public void Mount_ShouldNotMount_WhenSlotIsNegative()
    {
        var sut = new TestComponent("Test Component");
        var unitPart = new TestUnitPart("Test Part", PartLocation.LeftArm, 10, 5, 3);

        Should.Throw<ArgumentOutOfRangeException>(() => sut.Mount(unitPart, [-1]));

        sut.SlotAssignments.ShouldBeEmpty();
    }

    [Fact]
    public void Mount_ShouldRejectNullMountLocation()
    {
        var sut = new TestComponent("Test Component");

        Should.Throw<ArgumentNullException>(() => sut.Mount(null!, [0]));

        sut.SlotAssignments.ShouldBeEmpty();
    }

    [Fact]
    public void Mount_ShouldRejectNullSlots()
    {
        var sut = new TestComponent("Test Component");
        var unitPart = new TestUnitPart("Test Part", PartLocation.LeftArm, 10, 5, 3);

        Should.Throw<ArgumentNullException>(() => sut.Mount(unitPart, null!));

        sut.SlotAssignments.ShouldBeEmpty();
    }

    [Fact]
    public void Mount_ShouldPreserveExistingAssignments_WhenNewAssignmentOverlaps()
    {
        var sut = new TestComponent("Test Component", 3);
        var unitPart = new TestUnitPart("Test Part", PartLocation.LeftArm, 10, 5, 3);
        sut.Mount(unitPart, [0]);

        Should.Throw<ComponentException>(() => sut.Mount(unitPart, [0]));

        sut.IsMounted.ShouldBeFalse();
        sut.GetMountedAtLocationSlots(PartLocation.LeftArm).ShouldBe([0]);
    }

    [Fact]
    public void Mount_ShouldSupportAssignmentsAcrossMultipleParts()
    {
        var sut = new TestComponent("Test Component", 3);
        var leftArm = new TestUnitPart("Left Arm", PartLocation.LeftArm, 10, 5, 3);
        var rightArm = new TestUnitPart("Right Arm", PartLocation.RightArm, 10, 5, 3);

        sut.Mount(leftArm, [0]);
        sut.Mount(rightArm, [0, 1]);

        sut.IsMounted.ShouldBeTrue();
        sut.MountedOn.ShouldBe([leftArm, rightArm]);
        sut.GetMountedAtLocationSlots(PartLocation.LeftArm).ShouldBe([0]);
        sut.GetMountedAtLocationSlots(PartLocation.RightArm).ShouldBe([0, 1]);
    }

    [Fact]
    public void Mount_ShouldRejectOverflow_WhenSameSlotNumbersUsedOnDifferentParts()
    {
        var sut = new TestComponent("Test Component", 3);
        var leftArm = new TestUnitPart("Left Arm", PartLocation.LeftArm, 10, 5, 3);
        var rightArm = new TestUnitPart("Right Arm", PartLocation.RightArm, 10, 5, 3);

        sut.Mount(leftArm, [0, 1]);

        Should.Throw<ComponentException>(() => sut.Mount(rightArm, [0, 1]))
            .Message.ShouldBe("Component Test Component requires 3 slots.");

        sut.SlotAssignments.ShouldAllBe(a => a.UnitPart == leftArm);
    }

    [Fact]
    public void UnMount_ResetsMountedSlots()
    {
        // Arrange
        var sut = new TestComponent("Test Component");
        var unitPart = new TestUnitPart("Test Part", PartLocation.LeftArm, 10, 5, 10);

        sut.Mount(unitPart,[0]);

        // Act
        sut.UnMount();

        // Assert
        sut.IsMounted.ShouldBeFalse();
    }

    [Fact]
    public void UnMount_ThrowsExceptionForFixedComponents()
    {
        // Arrange
        var sut = new ShoulderActuator();
        var unitPart = new TestUnitPart("Test Part", PartLocation.LeftArm, 10, 5, 10);
        unitPart.TryAddComponent(sut).ShouldBeTrue();
        sut.IsMounted.ShouldBeTrue();

        // Act & Assert
        Should.Throw<ComponentException>(sut.UnMount)
            .Message.ShouldBe($"Shoulder is not removable");
    }

    [Fact]
    public void Hit_SetsIsDestroyedToTrue()
    {
        // Arrange
        var sut = new TestComponent("Test Component");

        // Act
        sut.Hit();

        // Assert
        sut.IsDestroyed.ShouldBeTrue();
        sut.Hits.ShouldBe(1);
    }

    [Fact]
    public void Activate_DeactivateTogglesIsActive()
    {
        // Arrange
        var sut = new TestComponent("Test Component");
        
        // Act & Assert
        sut.IsActive.ShouldBeTrue(); // Default state
        
        sut.Deactivate();
        sut.IsActive.ShouldBeFalse();
        
        sut.Activate();
        sut.IsActive.ShouldBeTrue();
    }

    [Fact]
    public void IsMounted_ReturnsTrueWhenMountedAtSlotsNotEmpty()
    {
        // Arrange
        var sut = new TestComponent("Test Component",2);
        var unitPart = new TestUnitPart("Test Part", PartLocation.LeftArm, 10, 5, 10);
        
        // Act & Assert
        sut.IsMounted.ShouldBeFalse(); // Initially not mounted
        
        sut.Mount(unitPart,[0, 1]);
        sut.IsMounted.ShouldBeTrue(); // Mounted with slots
        
        sut.UnMount();
        sut.IsMounted.ShouldBeFalse(); // Unmounted
    }

    [Fact]
    public void Mount_IgnoresIfAlreadyMounted()
    {
        // Arrange
        var sut = new TestComponent("Test Component",2);
        var unitPart = new TestUnitPart("Test Part", PartLocation.LeftArm, 10, 5, 10);

        sut.Mount(unitPart,[0, 1]);
        var initialSlots = sut.MountedAtFirstLocationSlots;

        // Act
        sut.Mount(unitPart,[2, 3]); // Try to mount again with different slots

        // Assert
        sut.MountedAtFirstLocationSlots.ShouldBeEquivalentTo(initialSlots); // Should keep original slots
    }
    
    [Fact]
    public void Mount_ComponentWithLargerSize_Throws()
    {
        // Arrange
        var sut = new TestComponent("Test Component",2);
        var unitPart = new TestUnitPart("Test Part", PartLocation.LeftArm, 10, 5, 10);
        
        // Act & Assert
        Should.Throw<ComponentException>(() => sut.Mount(unitPart,[2,3,4])) // Try to mount 
           .Message.ShouldBe("Component Test Component requires 2 slots.");
    }

    [Fact]
    public void UnMount_IgnoresIfNotMounted()
    {
        // Arrange
        var sut = new TestComponent("Test Component");

        // Act & Assert - should not throw
        sut.UnMount();
        sut.IsMounted.ShouldBeFalse();
    }

    [Fact]
    public void Status_ReturnsRemoved_WhenNotMounted()
    {
        var sut = new TestComponent("Test");
        sut.Status.ShouldBe(ComponentStatus.Removed);
    }
    
    [Fact]
    public void Status_ReturnsDestroyed_WhenHitsReachedHealthPoints()
    {
        var sut = new TestComponent("Test");
        var unitPart = new TestUnitPart("Test Part", PartLocation.LeftArm, 10, 5, 10);
        sut.Mount(unitPart,[0]);

        sut.Hit();

        sut.Status.ShouldBe(ComponentStatus.Destroyed);
    }

    [Fact]
    public void Status_ReturnsDamaged_WhenHitsLessThanHP()
    {
        var sut = new TestComponent("Test", healthPoints:2);
        var unitPart = new TestUnitPart("Test Part", PartLocation.LeftArm, 10, 5, 10);
        sut.Mount(unitPart,[0]);
        
        sut.Hit();
        
        sut.Status.ShouldBe(ComponentStatus.Damaged);
    }

    [Fact]
    public void Status_ReturnsDeactivated_WhenNotActive()
    {
        var sut = new TestComponent("Test");
        sut.Deactivate();
        var unitPart = new TestUnitPart("Test Part", PartLocation.LeftArm, 10, 5, 10);
        sut.Mount(unitPart,[0]);
        sut.Status.ShouldBe(ComponentStatus.Deactivated);
    }

    [Fact]
    public void Status_ReturnsLost_WhenMountedOnDestroyed()
    {
        var sut = new TestComponent("Test");
        var unitPart = new TestUnitPart("Test Part", PartLocation.LeftArm, 10, 5, 10);
        sut.Mount(unitPart,[0]);
        unitPart.ApplyDamage(20, HitDirection.Front, true);
        sut.Status.ShouldBe(ComponentStatus.Lost);
    }

    [Fact]
    public void Status_ReturnsActive_WhenAllOk()
    {
        var sut = new TestComponent("Test");
        var unitPart = new TestUnitPart("Test Part", PartLocation.LeftArm, 10, 5, 10);
        sut.Mount(unitPart, [0]);
        sut.Status.ShouldBe(ComponentStatus.Active);
    }
    
    [Fact]
    public void Mount_WithUnitPart_ShouldSetMountedOnProperty()
    {
        // Arrange
        var sut = new TestComponent("Test Component", 2);
        var unitPart = new TestUnitPart("Test Part", PartLocation.LeftArm, 10, 5, 10);
        
        // Act
        sut.Mount(unitPart, [0, 1]);
        
        // Assert
        sut.FirstMountPart.ShouldBe(unitPart);
        sut.FirstMountPartLocation.ShouldBe(PartLocation.LeftArm);
        sut.MountedOn.ShouldContain(unitPart);
    }

    [Fact]
    public void Mount_ShouldNotMountComponent_WhenSlotsAreEmpty()
    {
        // Arrange
        var sut = new TestComponent("Test Component");
        var unitPart = new TestUnitPart("Test Part", PartLocation.LeftArm, 10, 5, 10);
        
        // Act
        sut.Mount(unitPart, []);
        
        // Assert
        sut.IsMounted.ShouldBeFalse();
    }
    
    [Fact]
    public void UnMount_ShouldClearMountedOnProperty()
    {
        // Arrange
        var sut = new TestComponent("Test Component", 2);
        var unitPart = new TestUnitPart("Test Part", PartLocation.LeftArm, 10, 5, 10);
        sut.Mount(unitPart,[0, 1]);
        
        // Act
        sut.UnMount();
        
        // Assert
        sut.MountedOn.ShouldBeEmpty();
        sut.FirstMountPartLocation.ShouldBeNull();
    }
    
    [Fact]
    public void TryAddComponent_ShouldSetComponentLocation()
    {
        // Arrange
        var unitPart = new TestUnitPart("Test Part", PartLocation.LeftArm, 10, 5, 10);
        var sut = new TestComponent("Test Component", 2);
        
        // Act
        var result = unitPart.TryAddComponent(sut);
        
        // Assert
        result.ShouldBeTrue();
        sut.MountedOn.ShouldContain(unitPart);
        sut.FirstMountPartLocation.ShouldBe(PartLocation.LeftArm);
    }
    
    [Fact]
    public void RemoveComponent_ShouldUnmountComponent()
    {
        // Arrange
        var unitPart = new TestUnitPart("Test Part", PartLocation.LeftArm, 10, 5, 10);
        var sut = new TestComponent("Test Component", 2);
        unitPart.TryAddComponent(sut).ShouldBeTrue();
        sut.IsMounted.ShouldBeTrue();
        
        // Act
        var result = unitPart.RemoveComponent(sut);
        
        // Assert
        result.ShouldBeTrue();
        sut.IsMounted.ShouldBeFalse();
        sut.MountedOn.ShouldBeEmpty();
        unitPart.Components.ShouldNotContain(sut);
    }
    
    [Fact]
    public void RemoveComponent_ShouldReturnFalse_WhenComponentNotInPart()
    {
        // Arrange
        var unitPart = new TestUnitPart("Test Part", PartLocation.LeftArm, 10, 5, 10);
        var sut = new TestComponent("Test Component", 2);
        
        // Act
        var result = unitPart.RemoveComponent(sut);
        
        // Assert
        result.ShouldBeFalse();
    }
    
    [Fact]
    public void RemoveComponent_WhenComponentAlreadyUnmounted_RemovesWithoutUnmounting()
    {
        // Arrange
        var unitPart = new TestUnitPart("Test Part", PartLocation.LeftArm, 10, 5, 10);
        var sut = new TestComponent("Test Component", 2);
        unitPart.TryAddComponent(sut).ShouldBeTrue();
        sut.UnMount();
        sut.IsMounted.ShouldBeFalse();
        
        // Act
        var result = unitPart.RemoveComponent(sut);
        
        // Assert
        result.ShouldBeTrue();
        sut.MountedOn.ShouldBeEmpty();
        unitPart.Components.ShouldNotContain(sut);
    }
    
    [Fact]
    public void Component_ShouldHaveCorrectLocation_WhenAddedToPart()
    {
        // Arrange
        var unitPart = new TestUnitPart("Test Part", PartLocation.LeftArm, 10, 5, 10);
        var sut = new TestComponent("Fixed Component", 2);
        
        // Act
        var result = unitPart.TryAddComponent(sut);
        
        // Assert
        result.ShouldBeTrue();
        sut.FirstMountPart.ShouldBe(unitPart);
        sut.FirstMountPartLocation.ShouldBe(PartLocation.LeftArm);
    }
    
    [Fact]
    public void CanExplode_DefaultIsFalse()
    {
        // Arrange
        var sut = new TestComponent("Test Component");
        
        // Act & Assert
        sut.CanExplode.ShouldBeFalse();
    }
    
    [Fact]
    public void GetExplosionDamage_DefaultReturnsZero()
    {
        // Arrange
        var sut = new TestComponent("Test Component");
        
        // Act
        var damage = sut.GetExplosionDamage();
        
        // Assert
        damage.ShouldBe(0);
    }
    
    [Fact]
    public void HasExploded_DefaultIsFalse()
    {
        // Arrange
        var sut = new TestComponent("Test Component");
        
        // Act & Assert
        sut.HasExploded.ShouldBeFalse();
    }
    
    [Fact]
    public void Hit_DoesNotChangeHasExploded()
    {
        // Arrange
        var sut = new TestComponent("Test Component");
        
        // Act
        sut.Hit();
        
        // Assert
        sut.HasExploded.ShouldBeFalse();
        sut.IsDestroyed.ShouldBeTrue();
    }
    
        [Fact]
    public void IsSubmerged_ReturnsFalse_WhenNotDeployed()
    {
        // Arrange
        var sut = new JumpJets();
        var parts = CreateBasicPartsData();
        var centerTorso = parts.OfType<CenterTorso>().First();
        centerTorso.TryAddComponent(sut).ShouldBeTrue();

        // Act - not deployed, so no hex

        // Assert
        sut.IsSubmerged.ShouldBeFalse();
    }

    [Fact]
    public void IsSubmerged_ReturnsFalse_WhenOnClearTerrain()
    {
        // Arrange
        var sut = new JumpJets();
        var parts = CreateBasicPartsData();
        var centerTorso = parts.OfType<CenterTorso>().First();
        centerTorso.TryAddComponent(sut).ShouldBeTrue();
        var mech = new Mech("Test", "TST-1A", 50, parts);
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var hex = new Hex(position.Coordinates);
        hex.AddTerrain(new ClearTerrain());
        mech.Deploy(position, hex);

        // Act

        // Assert
        sut.IsSubmerged.ShouldBeFalse();
    }

    [Theory]
    [InlineData(0, false)]   // Water depth 0 < unit height 2 → not submerged
    [InlineData(-1, false)]  // Water depth 1 < unit height 2 → not submerged
    [InlineData(-2, true)]   // Water depth 2 == unit height 2 → submerged
    [InlineData(-3, true)]   // Water depth 3 > unit height 2 → submerged
    public void IsSubmerged_ReturnsExpectedValue_ForWaterDepth(int waterTerrainArg, bool expected)
    {
        // Arrange
        var sut = new JumpJets();
        var parts = CreateBasicPartsData();
        var centerTorso = parts.OfType<CenterTorso>().First();
        centerTorso.TryAddComponent(sut).ShouldBeTrue();
        var mech = new Mech("Test", "TST-1A", 50, parts);
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var hex = new Hex(position.Coordinates);
        hex.AddTerrain(new WaterTerrain(waterTerrainArg));
        mech.Deploy(position, hex);

        // Act & Assert
        sut.IsSubmerged.ShouldBe(expected);
    }

    [Theory]
    [InlineData(0, false)]   // Water depth 0 < leg level 1 → not submerged
    [InlineData(-1, true)]   // Water depth 1 >= leg level 1 → submerged
    [InlineData(-2, true)]   // Water depth 2 >= leg level 1 → submerged
    [InlineData(-3, true)]   // Water depth 3 >= leg level 1 → submerged
    public void IsSubmerged_ReturnsExpectedValue_ForWaterDepth_WhenLegMounted(int waterTerrainArg, bool expected)
    {
        // Arrange
        var sut = new JumpJets();
        var parts = CreateBasicPartsData();
        var leg = parts.OfType<Leg>().First();
        leg.TryAddComponent(sut).ShouldBeTrue();
        var mech = new Mech("Test", "TST-1A", 50, parts);
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var hex = new Hex(position.Coordinates);
        hex.AddTerrain(new WaterTerrain(waterTerrainArg));
        mech.Deploy(position, hex);

        // Act & Assert
        sut.IsSubmerged.ShouldBe(expected);
    }

    [Theory]
    [InlineData(0, false)] // No water -> neither is submerged
    [InlineData(-1, true)] // Level 1 water -> Leg is submerged, Torso is not -> Component is submerged
    [InlineData(-2, true)] // Level 2 water -> Both submerged -> Component is submerged
    public void IsSubmerged_ReturnsExpectedValue_WhenMountedAcrossMultiplePartsWithDifferentLevels(int waterTerrainArg, bool expected)
    {
        // Arrange
        var sut = new TestComponent("Multi-part Component", 2);
        var parts = CreateBasicPartsData();
        var centerTorso = parts.OfType<CenterTorso>().First(); // Level 2
        var leg = parts.OfType<Leg>().First(); // Level 1
        
        sut.Mount(centerTorso, [0]);
        sut.Mount(leg, [0]);
        
        var mech = new Mech("Test", "TST-1A", 50, parts);
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var hex = new Hex(position.Coordinates);
        hex.AddTerrain(new WaterTerrain(waterTerrainArg));
        mech.Deploy(position, hex);

        // Act & Assert
        sut.IsSubmerged.ShouldBe(expected);
    }

    [Fact]
    public void IsFlooded_Default_ReturnsFalse()
    {
        var sut = new TestComponent("Test");
        sut.IsFlooded.ShouldBeFalse();
    }

    [Fact]
    public void Flood_SetsIsFloodedTrue()
    {
        var sut = new TestComponent("Test");
        sut.Flood();
        sut.IsFlooded.ShouldBeTrue();
    }

    [Fact]
    public void Flood_CanBeCalledMultipleTimes()
    {
        var sut = new TestComponent("Test");
        sut.Flood();
        sut.Flood();
        sut.Flood();
        sut.IsFlooded.ShouldBeTrue();
    }

    [Fact]
    public void IsAvailable_ReturnsFalse_WhenFlooded()
    {
        var sut = new TestComponent("Test");
        var part = new Leg("TestLeg", PartLocation.LeftLeg, 10, 5);
        sut.Mount(part, [0]);

        sut.Flood();

        sut.IsAvailable.ShouldBeFalse();
    }

    [Fact]
    public void IsAvailable_ReturnsTrue_WhenNotFlooded()
    {
        var sut = new TestComponent("Test");
        var part = new Leg("TestLeg", PartLocation.LeftLeg, 10, 5);
        sut.Mount(part, [0]);

        sut.IsAvailable.ShouldBeTrue();
    }

    [Fact]
    public void IsFunctional_ReturnsTrue_WhenMountedComponentIsDeactivated()
    {
        var sut = new TestComponent("Test");
        var part = new Leg("TestLeg", PartLocation.LeftLeg, 10, 5);
        sut.Mount(part, [0]);
        sut.Deactivate();

        sut.IsAvailable.ShouldBeFalse();
        sut.IsFunctional.ShouldBeTrue();
    }

    [Fact]
    public void ToData_ShouldIncludeIsFlooded_WhenTrue()
    {
        var sut = new HeatSink();
        sut.Flood();

        var data = sut.ToData();

        data.IsFlooded.ShouldBeTrue();
    }

    [Fact]
    public void ToData_ShouldIncludeIsFlooded_WhenFalse()
    {
        var sut = new HeatSink();

        var data = sut.ToData();

        data.IsFlooded.ShouldBeFalse();
    }

    [Fact]
    public void Constructor_ShouldRestoreIsFlooded_FromComponentData()
    {
        var data = new ComponentData
        {
            Type = MakaMekComponent.HeatSink,
            Assignments = Array.Empty<LocationSlotAssignment>(),
            IsFlooded = true
        };

        var sut = new HeatSink(data);

        sut.IsFlooded.ShouldBeTrue();
    }

    private static List<UnitPart> CreateBasicPartsData()
    {
        var engineData = new ComponentData
        {
            Type = MakaMekComponent.Engine,
            Assignments =
            [
                new LocationSlotAssignment(PartLocation.CenterTorso, 0, 3),
                new LocationSlotAssignment(PartLocation.CenterTorso, 7, 3)
            ],
            SpecificData = new EngineStateData(EngineType.Fusion, 250)
        };
        var centerTorso = new CenterTorso("CenterTorso", 31, 10, 6);
        centerTorso.TryAddComponent(new Engine(engineData), [0, 1, 2, 7, 8, 9]);
        return
        [
            new Head("Head", 9, 3),
            centerTorso,
            new Leg("LeftLeg", PartLocation.LeftLeg, 25, 8)
        ];
    }
}
