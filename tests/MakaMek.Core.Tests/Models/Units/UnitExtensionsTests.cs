using System.Text.Json;
using NSubstitute;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Mechanics.PhysicalAttacks;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons.Energy;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons.Missile;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Core.Utils;
using Sanet.Localization;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.MovementCosts;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Core.Tests.Models.Units;

public class UnitExtensionsTests
{
    private readonly MechFactory _mechFactory;
    private readonly UnitData _originalUnitData;
    private readonly IRulesProvider _rulesProvider = new TotalWarfareRulesProvider();
    private readonly IComponentProvider _componentProvider = new ClassicBattletechComponentProvider();

    public UnitExtensionsTests()
    {
        _originalUnitData = MechFactoryTests.CreateDummyMechData();
        _originalUnitData.Id = Guid.NewGuid();
        _mechFactory = new MechFactory(_rulesProvider, _componentProvider, Substitute.For<ILocalizationService>());
    }

    [Fact]
    public void HasFinishedPhaseAction_Deployment_IsTrueOnceTheUnitIsDeployed()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);

        // Act + Assert
        mech.HasFinishedPhaseAction(PhaseNames.Deployment).ShouldBeFalse();
        mech.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        mech.HasFinishedPhaseAction(PhaseNames.Deployment).ShouldBeTrue();
    }

    [Fact]
    public void HasFinishedPhaseAction_Movement_IsTrueOnlyAfterACompletedMove()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        mech.Deploy(start, null);
        var path = new MovementPath([
            new PathSegment(start, new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom),
                [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }])
        ], MovementType.Walk);

        // Act + Assert - a move held open by a fall is not finished yet
        mech.HasFinishedPhaseAction(PhaseNames.Movement).ShouldBeFalse();
        mech.Move(path, null, isCompleted: false);
        mech.HasFinishedPhaseAction(PhaseNames.Movement).ShouldBeFalse();
        mech.Move(path, null);
        mech.HasFinishedPhaseAction(PhaseNames.Movement).ShouldBeTrue();
    }

    [Fact]
    public void HasFinishedPhaseAction_WeaponsAttack_IsTrueAfterAnyDeclaration_IncludingNoAttack()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);
        mech.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);

        // Act + Assert
        mech.HasFinishedPhaseAction(PhaseNames.WeaponsAttack).ShouldBeFalse();
        mech.DeclareWeaponAttack([]);
        mech.HasFinishedPhaseAction(PhaseNames.WeaponsAttack).ShouldBeTrue();
    }

    [Fact]
    public void HasFinishedPhaseAction_PhysicalAttack_IsTrueAfterASkip()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);
        mech.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);

        // Act + Assert
        mech.HasFinishedPhaseAction(PhaseNames.PhysicalAttack).ShouldBeFalse();
        mech.SkipPhysicalAttack();
        mech.HasFinishedPhaseAction(PhaseNames.PhysicalAttack).ShouldBeTrue();
    }

    [Fact]
    public void HasFinishedPhaseAction_PhysicalAttack_IsTrueAfterADeclaredAttack()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);
        mech.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);

        // Act
        mech.DeclarePhysicalAttack(new PhysicalAttackDeclarationData
        {
            AttackType = PhysicalAttackType.Punch,
            AttackerLimbs = [PartLocation.RightArm],
            TargetId = Guid.NewGuid()
        });

        // Assert
        mech.HasFinishedPhaseAction(PhaseNames.PhysicalAttack).ShouldBeTrue();
    }

    [Theory]
    [InlineData(PhaseNames.Start)]
    [InlineData(PhaseNames.Initiative)]
    [InlineData(PhaseNames.WeaponAttackResolution)]
    [InlineData(PhaseNames.PhysicalAttackResolution)]
    [InlineData(PhaseNames.Heat)]
    [InlineData(PhaseNames.End)]
    public void HasFinishedPhaseAction_IsFalse_ForAPhaseWithoutAUnitAction(PhaseNames phase)
    {
        // Arrange - a unit that has finished every phase with a unit action
        var mech = _mechFactory.Create(_originalUnitData);
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        mech.Deploy(start, null);
        mech.Move(MovementPath.CreateSingleSegmentPath(start), null);
        mech.DeclareWeaponAttack([]);
        mech.SkipPhysicalAttack();

        // Act + Assert
        mech.HasFinishedPhaseAction(phase).ShouldBeFalse();
    }

    [Fact]
    public void IsStillToActIn_IsFalse_ForAUnitPutOutOfAction()
    {
        // Arrange - a unit destroyed mid-phase can never send its action
        var mech = _mechFactory.Create(_originalUnitData);
        mech.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        mech.IsStillToActIn(PhaseNames.Movement).ShouldBeTrue();

        // Act
        var centerTorso = mech.Parts[PartLocation.CenterTorso];
        centerTorso.ApplyDamage(centerTorso.CurrentArmor + centerTorso.CurrentStructure + 10, HitDirection.Front);
        mech.UpdateDestroyedStatus();

        // Assert
        mech.IsStillToActIn(PhaseNames.Movement).ShouldBeFalse();
    }

    [Fact]
    public void GetMountedWeaponClusters_ReturnsTheFiringWeaponsDefinitionData()
    {
        var equipment = new List<ComponentData>
        {
            new()
            {
                Type = MakaMekComponent.LRM10,
                Assignments = [new LocationSlotAssignment(PartLocation.RightArm, 1, 1)]
            }
        };
        var mech = _mechFactory.Create(MechFactoryTests.CreateDummyMechData(equipment));

        var (clusterSize, clusterCount) = mech.GetMountedWeaponClusters(PartLocation.RightArm, 1);

        clusterSize.ShouldBe(Lrm10.Definition.ClusterSize);
        clusterCount.ShouldBe(Lrm10.Definition.Clusters);
    }

    [Fact]
    public void GetMountedWeaponClusters_FallsBackToASingleProjectile_WhenNoWeaponIsMounted()
    {
        var mech = _mechFactory.Create(_originalUnitData);

        var (clusterSize, clusterCount) = mech.GetMountedWeaponClusters(PartLocation.RightArm, 5);

        clusterSize.ShouldBe(1);
        clusterCount.ShouldBe(1);
    }

    [Fact]
    public void ToData_ConvertsMechToUnitData_WithSameBasicProperties()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);

        // Act
        var convertedUnitData = mech.ToData();

        // Assert
        convertedUnitData.Chassis.ShouldBe(_originalUnitData.Chassis);
        convertedUnitData.Model.ShouldBe(_originalUnitData.Model);
        convertedUnitData.Mass.ShouldBe(_originalUnitData.Mass);
        convertedUnitData.EngineRating.ShouldBe(_originalUnitData.EngineRating);
        convertedUnitData.EngineType.ShouldBe(_originalUnitData.EngineType);
        convertedUnitData.Name.ShouldBe(mech.Name);
        convertedUnitData.State?.Position.ShouldBeNull();
    }

    [Fact]
    public void ToData_WithProneFact_SerializesIsProne()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);
        mech.SetProne();

        // Act
        var convertedUnitData = mech.ToData();

        // Assert
        convertedUnitData.State?.IsProne.ShouldBeTrue();
    }

    [Fact]
    public void ToData_WithShutdown_SerializesShutdownData()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);
        var shutdownData = new ShutdownData { Reason = ShutdownReason.Heat, Turn = 3 };
        mech.Shutdown(shutdownData);

        // Act
        var convertedUnitData = mech.ToData();

        // Assert
        convertedUnitData.State?.ShutdownData.ShouldBe(shutdownData);
    }

    [Fact]
    public void ToData_WithDestroyedOutright_SerializesDestroyedOutright()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);
        mech.MarkDestroyed();

        // Act
        var convertedUnitData = mech.ToData();

        // Assert
        convertedUnitData.State?.IsDestroyedOutright.ShouldBeTrue();
    }

    [Fact]
    public void ToData_SerializesCurrentHeat()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);
        mech.ApplyHeat(new HeatData
        {
            MovementHeatSources = [],
            WeaponHeatSources = [new WeaponHeatData { WeaponName = "Test", HeatPoints = 7 }],
            ExternalHeatSources = [],
            DissipationData = default
        });

        // Act
        var convertedUnitData = mech.ToData();

        // Assert
        convertedUnitData.State?.CurrentHeat.ShouldBe(7);
    }

    [Fact]
    public void ToData_WithNoSpecialFacts_LeavesFactFieldsClear()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);

        // Act
        var convertedUnitData = mech.ToData();

        // Assert
        convertedUnitData.State?.IsProne.ShouldBeFalse();
        convertedUnitData.State?.ShutdownData.ShouldBeNull();
        convertedUnitData.State?.IsDestroyedOutright.ShouldBeFalse();
        convertedUnitData.State?.CurrentHeat.ShouldBe(0);
    }

    [Fact]
    public void ToData_DoesNotSerializeStatus()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);
        mech.SetProne();

        // Act
        var convertedUnitData = mech.ToData();
        var json = JsonSerializer.Serialize(convertedUnitData);

        // Assert
        typeof(UnitStateData).GetProperty("StatusFlags").ShouldBeNull();
        json.ShouldNotContain("StatusFlags");
    }
    
    [Fact]
    public void ToData_ConvertsPosition_WhenDeployed()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        mech.Deploy(position, null);

        // Act
        var convertedUnitData = mech.ToData();

        // Assert
        convertedUnitData.State?.Position.ShouldNotBeNull();
        convertedUnitData.State?.Position?.Coordinates.Q.ShouldBe(1);
        convertedUnitData.State?.Position?.Coordinates.R.ShouldBe(1);
        convertedUnitData.State?.Position?.Facing.ShouldBe(3);
    }

    [Fact]
    public void ToData_ConvertsMechToUnitData_WithSameArmorValues()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);

        // Act
        var convertedUnitData = mech.ToData();

        // Assert
        // Verify that all armor locations match
        foreach (var location in _originalUnitData.ArmorValues.Keys)
        {
            convertedUnitData.ArmorValues.ContainsKey(location).ShouldBeTrue();
            
            var originalArmor = _originalUnitData.ArmorValues[location];
            var convertedArmor = convertedUnitData.ArmorValues[location];
            
            convertedArmor.FrontArmor.ShouldBe(originalArmor.FrontArmor);
            convertedArmor.RearArmor.ShouldBe(originalArmor.RearArmor);
        }
    }

    [Fact]
    public void ToData_ConvertsMechToUnitData_WithSameEquipment()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);

        // Act
        var convertedUnitData = mech.ToData();

        // Assert
        // Verify that all locations have the same equipment
        foreach (var originalComponent in _originalUnitData.Equipment)
        {
            var convertedComponent = convertedUnitData.Equipment.FirstOrDefault(cd =>
                cd.Type == originalComponent.Type
                && cd.Assignments.SequenceEqual(originalComponent.Assignments));
            convertedComponent.ShouldNotBeNull();
        }
    }
    
    [Fact]
    public void ToData_ConvertsMechToUnitData_WithEngine()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);

        // Act
        var convertedUnitData = mech.ToData();

        // Assert
        convertedUnitData.EngineRating.ShouldBe(_originalUnitData.EngineRating);
        convertedUnitData.EngineType.ShouldBe(_originalUnitData.EngineType);
        
        // Verify that the engine is in the center torso
        var engineComponent = convertedUnitData.Equipment.FirstOrDefault(cd => cd.Type == MakaMekComponent.Engine);
        engineComponent.ShouldNotBeNull();
        engineComponent.Assignments.Count.ShouldBe(2);
        engineComponent.Assignments[0].Location.ShouldBe(PartLocation.CenterTorso);
        engineComponent.Assignments[0].FirstSlot.ShouldBe(0);
        engineComponent.Assignments[0].Length.ShouldBe(3);
        engineComponent.Assignments[1].Location.ShouldBe(PartLocation.CenterTorso);
        engineComponent.Assignments[1].FirstSlot.ShouldBe(7);
        engineComponent.Assignments[1].Length.ShouldBe(3);
    }
    
    [Fact]
    public void ToData_ConvertsMechToOriginalUnitData()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);

        // Act
        var convertedUnitData = mech.ToData();

        // Assert - Compare properties directly instead of comparing JSON strings
        // This ignores the order of dictionary keys
        
        // Compare basic properties
        convertedUnitData.Id.ShouldBe(_originalUnitData.Id);
        convertedUnitData.Chassis.ShouldBe(_originalUnitData.Chassis);
        convertedUnitData.Model.ShouldBe(_originalUnitData.Model);
        convertedUnitData.Mass.ShouldBe(_originalUnitData.Mass);
        convertedUnitData.EngineRating.ShouldBe(_originalUnitData.EngineRating);
        convertedUnitData.EngineType.ShouldBe(_originalUnitData.EngineType);
        
        // Compare ArmorValues
        foreach (var location in _originalUnitData.ArmorValues.Keys)
        {
            convertedUnitData.ArmorValues.ContainsKey(location).ShouldBeTrue();
            
            var originalArmor = _originalUnitData.ArmorValues[location];
            var convertedArmor = convertedUnitData.ArmorValues[location];
            
            convertedArmor.FrontArmor.ShouldBe(originalArmor.FrontArmor);
            convertedArmor.RearArmor.ShouldBe(originalArmor.RearArmor);
        }
        
        // Compare LocationEquipment - check that both dictionaries have the same keys
        _originalUnitData.Equipment.Count.ShouldBe(convertedUnitData.Equipment.Count);
        foreach (var originalComponent in _originalUnitData.Equipment)
        {
            var convertedComponent = convertedUnitData.Equipment.FirstOrDefault(cd =>
                cd.Type == originalComponent.Type
                && cd.Assignments.SequenceEqual(originalComponent.Assignments));
            convertedComponent.ShouldNotBeNull();
        }
        
        // Check AdditionalAttributes and Quirks
        convertedUnitData.AdditionalAttributes.Count.ShouldBe(_originalUnitData.AdditionalAttributes.Count);
        convertedUnitData.Quirks.Count.ShouldBe(_originalUnitData.Quirks.Count);
    }

    [Fact]
    public void ToData_WithCustomName_PreservesName()
    {
        // Arrange
        var unitDataWithName = _originalUnitData with { Name = "Custom Name" };
        var mech = _mechFactory.Create(unitDataWithName);

        // Act
        var convertedUnitData = mech.ToData();

        // Assert
        convertedUnitData.Name.ShouldBe("Custom Name");
    }
    
    [Fact]
    public void ToData_WithNoCustomName_NameMatchesFallback()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);

        // Act
        var convertedUnitData = mech.ToData();

        // Assert
        convertedUnitData.Name.ShouldBe("Locust LCT-1V");
    }

    [Fact]
    public void ToData_WithCustomName_RoundTripsThroughFactory()
    {
        // Arrange
        var unitDataWithName = _originalUnitData with { Name = "My Awesome Mech" };
        var mech = _mechFactory.Create(unitDataWithName);

        // Act
        var data = mech.ToData();
        var restoredMech = _mechFactory.Create(data);

        // Assert
        restoredMech.Name.ShouldBe("My Awesome Mech");
    }

    [Fact]
    public void ToData_WithNoCustomName_RoundTripsWithFallback()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);

        // Act
        var data = mech.ToData();
        var restoredMech = _mechFactory.Create(data);

        // Assert
        restoredMech.Name.ShouldBe("Locust LCT-1V");
    }

    [Fact]
    public void ToData_WithNoDamage_ShouldNotIncludePartStates()
    {
        // Arrange - Create a pristine mech
        var mech = _mechFactory.Create(_originalUnitData);

        // Act
        var serializedData = mech.ToData();

        // Assert
        serializedData.State?.UnitPartStates.ShouldBeNull();
    }

    [Fact]
    public void ToData_WithBlownOffArm_ShouldSerializePartState()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);
        
        // Blow off the right arm
        var rightArm = mech.Parts[PartLocation.RightArm];
        rightArm.BlowOff();

        // Act
        var serializedData = mech.ToData();

        // Assert
        serializedData.State?.UnitPartStates.ShouldNotBeNull();
        serializedData.State?.UnitPartStates?.Count.ShouldBe(1);
        
        var armState = serializedData.State?.UnitPartStates?.First(s => s.Location == PartLocation.RightArm);
        armState?.IsBlownOff.ShouldBeTrue();
    }

    [Fact]
    public void ToData_WithDestroyedArmNoStructure_ShouldSerializePartState()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);
        
        // Destroy the left arm completely (deplete all armor and structure)
        var leftArm = mech.Parts[PartLocation.LeftArm];
        var totalDamage = leftArm.MaxArmor + leftArm.MaxStructure;
        leftArm.ApplyDamage(totalDamage, HitDirection.Front);

        // Act
        var serializedData = mech.ToData();

        // Assert
        serializedData.State?.UnitPartStates.ShouldNotBeNull();
        serializedData.State?.UnitPartStates?.Count.ShouldBe(1);
        
        var armState = serializedData.State?.UnitPartStates?.First(s => s.Location == PartLocation.LeftArm);
        armState?.CurrentFrontArmor.ShouldBe(0);
        armState?.CurrentStructure.ShouldBe(0);
        armState?.IsBlownOff.ShouldBeFalse();
    }

    [Fact]
    public void ToData_WithRearArmorDamageOnSideTorso_ShouldSerializePartState()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);
        
        // Damage rear armor on left torso
        var leftTorso = (SideTorso)mech.Parts[PartLocation.LeftTorso];
        var rearArmorDamage = 5;
        leftTorso.ApplyDamage(rearArmorDamage, HitDirection.Rear);

        // Act
        var serializedData = mech.ToData();

        // Assert
        serializedData.State?.UnitPartStates.ShouldNotBeNull();
        serializedData.State?.UnitPartStates?.Count.ShouldBe(1);
        
        var torsoState = serializedData.State?.UnitPartStates?.First(s => s.Location == PartLocation.LeftTorso);
        torsoState?.CurrentRearArmor.ShouldBe(leftTorso.CurrentRearArmor);
        torsoState?.CurrentFrontArmor.ShouldBe(leftTorso.MaxArmor); // Front armor untouched
    }

    [Fact]
    public void ToData_WithFrontArmorDamageOnSideTorso_ShouldSerializePartState()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);
        
        // Damage front armor on right torso
        var rightTorso = (SideTorso)mech.Parts[PartLocation.RightTorso];
        var frontArmorDamage = 8;
        rightTorso.ApplyDamage(frontArmorDamage, HitDirection.Front);

        // Act
        var serializedData = mech.ToData();

        // Assert
        serializedData.State?.UnitPartStates.ShouldNotBeNull();
        serializedData.State?.UnitPartStates?.Count.ShouldBe(1);
        
        var torsoState = serializedData.State?.UnitPartStates?.First(s => s.Location == PartLocation.RightTorso);
        torsoState?.CurrentFrontArmor.ShouldBe(rightTorso.CurrentArmor);
        torsoState?.CurrentRearArmor.ShouldBe(rightTorso.MaxRearArmor); // Rear armor untouched
    }

    [Fact]
    public void ToData_WithArmorDepletedAndStructureDamage_ShouldSerializePartState()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);
        
        // Deplete armor and damage structure on the center torso
        var centerTorso = (CenterTorso)mech.Parts[PartLocation.CenterTorso];
        var damage = centerTorso.MaxArmor + 5; // Deplete armor and damage 5 structure
        centerTorso.ApplyDamage(damage, HitDirection.Front);

        // Act
        var serializedData = mech.ToData();

        // Assert
        serializedData.State?.UnitPartStates.ShouldNotBeNull();
        serializedData.State?.UnitPartStates?.Count.ShouldBe(1);
        
        var torsoState = serializedData.State?.UnitPartStates?.First(s => s.Location == PartLocation.CenterTorso);
        torsoState?.CurrentFrontArmor.ShouldBe(0);
        torsoState?.CurrentStructure.ShouldBe(centerTorso.CurrentStructure);
    }

    [Fact]
    public void ToData_WithMultipleDamagedParts_ShouldSerializeAllPartStates()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);
        
        // Damage multiple parts in different ways
        // 1. Blow off right arm
        mech.Parts[PartLocation.RightArm].BlowOff();
        
        // 2. Destroy the left arm (no structure left)
        var leftArm = mech.Parts[PartLocation.LeftArm];
        leftArm.ApplyDamage(leftArm.MaxArmor + leftArm.MaxStructure, HitDirection.Front);
        
        // 3. Damage rear armor on left torso
        var leftTorso = (SideTorso)mech.Parts[PartLocation.LeftTorso];
        leftTorso.ApplyDamage(5, HitDirection.Rear);
        
        // 4. Damage front armor on right torso
        var rightTorso = (SideTorso)mech.Parts[PartLocation.RightTorso];
        rightTorso.ApplyDamage(8, HitDirection.Front);
        
        // 5. Deplete armor and damage structure on the center torso
        var centerTorso = (CenterTorso)mech.Parts[PartLocation.CenterTorso];
        centerTorso.ApplyDamage(centerTorso.MaxArmor + 5, HitDirection.Front);

        // Act
        var serializedData = mech.ToData();

        // Assert
        serializedData.State?.UnitPartStates.ShouldNotBeNull();
        serializedData.State?.UnitPartStates?.Count.ShouldBe(5);
        
        // Verify each part's state
        var rightArmState = serializedData.State?.UnitPartStates?.First(s => s.Location == PartLocation.RightArm);
        rightArmState?.IsBlownOff.ShouldBeTrue();
        
        var leftArmState = serializedData.State?.UnitPartStates?.First(s => s.Location == PartLocation.LeftArm);
        leftArmState?.CurrentFrontArmor.ShouldBe(0);
        leftArmState?.CurrentStructure.ShouldBe(0);
        
        var leftTorsoState = serializedData.State?.UnitPartStates?.First(s => s.Location == PartLocation.LeftTorso);
        leftTorsoState?.CurrentRearArmor.ShouldBe(leftTorso.CurrentRearArmor);
        
        var rightTorsoState = serializedData.State?.UnitPartStates?.First(s => s.Location == PartLocation.RightTorso);
        rightTorsoState?.CurrentFrontArmor.ShouldBe(rightTorso.CurrentArmor);
        
        var centerTorsoState = serializedData.State?.UnitPartStates?.First(s => s.Location == PartLocation.CenterTorso);
        centerTorsoState?.CurrentFrontArmor.ShouldBe(0);
        centerTorsoState?.CurrentStructure.ShouldBe(centerTorso.CurrentStructure);
    }
    
    [Fact]
    public void ToData_WithoutMovementPath_ShouldNotSerializeMovementPath()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);
        
        // Act
        var serializedData = mech.ToData();
        
        // Assert
        serializedData.State?.MovementPathSegments.ShouldBeNull();
    }

    [Fact]
    public void ToData_WithMovementPath_ShouldSerializeMovementPath()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);

        // Move the mech
        var startPos = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var endPos = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);
        var path = new MovementPath(
        [
            new PathSegment(startPos, endPos,
                [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }])
        ], MovementType.Walk);
        mech.Deploy(startPos, null);
        mech.Move(path, null);

        // Act
        var serializedData = mech.ToData();

        // Assert
        serializedData.State?.MovementPathSegments.ShouldNotBeNull();
        serializedData.State?.MovementPathSegments?.Count.ShouldBe(1);
        var cost = serializedData.State!.Value.MovementPathSegments![0].Costs
            .ShouldHaveSingleItem()
            .ShouldBeOfType<TerrainMovementCost>();
        cost.Value.ShouldBe(1);
        cost.TerrainId.ShouldBe(MakaMekTerrains.Clear);
    }

    [Fact]
    public void ToData_WithWeaponTargets_ShouldSerializeWeaponTargets()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);
        mech.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        
        // Set weapon targets
        var weapon = new MediumLaser();
        var rightArm = mech.Parts[PartLocation.RightArm];
        rightArm.TryAddComponent(weapon).ShouldBeTrue();
        var targetId = Guid.NewGuid();
        mech.DeclareWeaponAttack([
            new WeaponTargetData
            {
                Weapon = weapon.ToData(),
                TargetId = targetId,
                IsPrimaryTarget = true
            }
        ]);

        // Act
        var serializedData = mech.ToData();

        // Assert
        serializedData.State?.DeclaredWeaponTargets.ShouldNotBeNull();
        serializedData.State?.DeclaredWeaponTargets?.Count.ShouldBe(1);
    }

    [Fact]
    public void Create_RoundTripsProneShutdownAndCurrentHeat()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);
        mech.SetProne();
        var shutdownData = new ShutdownData { Reason = ShutdownReason.Heat, Turn = 3 };
        mech.Shutdown(shutdownData);
        mech.ApplyHeat(new HeatData
        {
            MovementHeatSources = [],
            WeaponHeatSources = [new WeaponHeatData { WeaponName = "Test", HeatPoints = 7 }],
            ExternalHeatSources = [],
            DissipationData = default
        });

        // Act
        var restored = _mechFactory.Create(mech.ToData());

        // Assert
        restored.IsProne.ShouldBeTrue();
        restored.IsShutdown.ShouldBeTrue();
        restored.CurrentShutdownData.ShouldBe(shutdownData);
        restored.CurrentHeat.ShouldBe(7);
    }

    [Fact]
    public void Create_RoundTripsDestroyedOutright()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);
        mech.MarkDestroyed();

        // Act
        var restored = _mechFactory.Create(mech.ToData());

        // Assert
        restored.IsDestroyedOutright.ShouldBeTrue();
        restored.IsDestroyed.ShouldBeTrue();
        restored.Status.ShouldBe(UnitStatus.Destroyed);
    }

    [Fact]
    public void Create_DoesNotRestorePositionOrPilot()
    {
        // Arrange
        var mech = _mechFactory.Create(_originalUnitData);
        mech.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        mech.AssignPilot(new MechWarrior("John", "Doe"));
        var data = mech.ToData();
        data.State?.Position.ShouldNotBeNull();

        // Act
        var restored = _mechFactory.Create(data);

        // Assert
        restored.Position.ShouldBeNull();
        restored.IsDeployed.ShouldBeFalse();
        restored.Pilot.ShouldBeNull();
        restored.Status.ShouldBe(UnitStatus.NotDeployed);
    }

    [Fact]
    public void CloneUnit_ThenDeployAndAssignPilot_HasSameStatusAsOriginal()
    {
        // Arrange
        var original = _mechFactory.Create(_originalUnitData);
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        original.Deploy(position, null);
        original.AssignPilot(new MechWarrior("John", "Doe"));
        original.SetProne();
        original.Shutdown(new ShutdownData { Reason = ShutdownReason.Heat, Turn = 2 });

        // Act
        var clone = original.CloneUnit(_mechFactory);
        clone.Status.ShouldBe(UnitStatus.NotDeployed);
        clone.Deploy(position, null);
        clone.AssignPilot(new MechWarrior("Jane", "Roe"));

        // Assert
        clone.Status.ShouldBe(original.Status);
        clone.IsProne.ShouldBeTrue();
        clone.IsShutdown.ShouldBeTrue();
    }

    [Fact]
    public void CloneUnit_CreatesCopyWithSameBasicProperties()
    {
        // Arrange
        var originalMech = _mechFactory.Create(_originalUnitData);

        // Act
        var clonedMech = originalMech.CloneUnit(_mechFactory);

        // Assert
        clonedMech.ShouldNotBeNull();
        clonedMech.ShouldNotBeSameAs(originalMech); // Should be a different instance
        clonedMech.Id.ShouldBe(originalMech.Id);
        clonedMech.Chassis.ShouldBe(originalMech.Chassis);
        clonedMech.Model.ShouldBe(originalMech.Model);
        clonedMech.Tonnage.ShouldBe(originalMech.Tonnage);
    }

    [Fact]
    public void CloneUnit_CreatesCopyWithSameArmorValues()
    {
        // Arrange
        var originalMech = _mechFactory.Create(_originalUnitData);

        // Act
        var clonedMech = originalMech.CloneUnit(_mechFactory);

        // Assert
        foreach (var location in originalMech.Parts.Keys)
        {
            var originalPart = originalMech.Parts[location];
            var clonedPart = clonedMech.Parts[location];

            clonedPart.CurrentArmor.ShouldBe(originalPart.CurrentArmor);
            clonedPart.CurrentStructure.ShouldBe(originalPart.CurrentStructure);

            if (originalPart is Torso originalTorso && clonedPart is Torso clonedTorso)
            {
                clonedTorso.CurrentRearArmor.ShouldBe(originalTorso.CurrentRearArmor);
            }
        }
    }

    [Fact]
    public void CloneUnit_CreatesCopyWithDamagedState()
    {
        // Arrange
        var originalMech = _mechFactory.Create(_originalUnitData);
        
        // Damage the original mech
        var centerTorso = originalMech.Parts[PartLocation.CenterTorso];
        centerTorso.ApplyDamage(10, HitDirection.Front);

        // Act
        var clonedMech = originalMech.CloneUnit(_mechFactory);

        // Assert
        var clonedCenterTorso = clonedMech.Parts[PartLocation.CenterTorso];
        clonedCenterTorso.CurrentArmor.ShouldBe(centerTorso.CurrentArmor);
        clonedCenterTorso.CurrentStructure.ShouldBe(centerTorso.CurrentStructure);
    }

    [Fact]
    public void CloneUnit_CreatesIndependentCopy()
    {
        // Arrange
        var originalMech = _mechFactory.Create(_originalUnitData);
        var clonedMech = originalMech.CloneUnit(_mechFactory);

        // Get original armor values
        var originalCenterTorso = originalMech.Parts[PartLocation.CenterTorso];
        var originalArmor = originalCenterTorso.CurrentArmor;

        // Act - Damage the cloned mech
        var clonedCenterTorso = clonedMech.Parts[PartLocation.CenterTorso];
        clonedCenterTorso.ApplyDamage(5, HitDirection.Front);

        // Assert - Original should be unchanged
        originalCenterTorso.CurrentArmor.ShouldBe(originalArmor);
        clonedCenterTorso.CurrentArmor.ShouldBe(originalArmor - 5);
    }

    [Fact]
    public void CloneUnit_PreservesBlownOffState()
    {
        // Arrange
        var originalMech = _mechFactory.Create(_originalUnitData);
        
        // Blow off the right arm
        originalMech.Parts[PartLocation.RightArm].BlowOff();

        // Act
        var clonedMech = originalMech.CloneUnit(_mechFactory);

        // Assert
        var clonedRightArm = clonedMech.Parts[PartLocation.RightArm];
        clonedRightArm.IsBlownOff.ShouldBeTrue();
    }

    [Fact]
    public void CloneUnit_PreservesDestroyedState()
    {
        // Arrange
        var originalMech = _mechFactory.Create(_originalUnitData);
        
        // Destroy the left arm
        var leftArm = originalMech.Parts[PartLocation.LeftArm];
        leftArm.ApplyDamage(leftArm.MaxArmor + leftArm.MaxStructure, HitDirection.Front);

        // Act
        var clonedMech = originalMech.CloneUnit(_mechFactory);

        // Assert
        var clonedLeftArm = clonedMech.Parts[PartLocation.LeftArm];
        clonedLeftArm.IsDestroyed.ShouldBeTrue();
        clonedLeftArm.CurrentArmor.ShouldBe(0);
        clonedLeftArm.CurrentStructure.ShouldBe(0);
    }
    
    [Fact]
    public void GetTacticalRole_WhenUnitHas20PlusLRMTubes_ReturnsLrmBoat()
    {
        // Arrange
        var unit = Substitute.For<IUnit>();
        
        // Let's rely on creating real objects since they are data classes mostly.
        var lrm20 = new Lrm20();
        unit.GetAvailableComponents<Weapon>().Returns([lrm20]);
        
        // Act
        var result = unit.GetTacticalRole();

        // Assert
        result.ShouldBe(UnitTacticalRole.LrmBoat);
    }

    [Fact]
    public void GetTacticalRole_WhenUnitHasHighWalkMP_ReturnsScout()
    {
        // Arrange
        var unit = Substitute.For<IUnit>();
        unit.GetAvailableComponents<Weapon>().Returns([]);
        unit.GetMovementPoints(MovementType.Walk).Returns(6);

        // Act
        var result = unit.GetTacticalRole();

        // Assert
        result.ShouldBe(UnitTacticalRole.Scout);
    }
    
    [Fact]
    public void GetTacticalRole_WhenUnitHasTwoLrm10_ReturnsLrmBoat()
    {
        // Arrange
        var unit = Substitute.For<IUnit>();
        var lrm101 = new Lrm10();
        var lrm102 = new Lrm10();
        unit.GetAvailableComponents<Weapon>().Returns([lrm101, lrm102]);

        // Act
        var result = unit.GetTacticalRole();

        // Assert
        result.ShouldBe(UnitTacticalRole.LrmBoat);
    }

    [Fact]
    public void GetTacticalRole_WhenMissileTubesAreNotLrmLaunchers_DoesNotReturnLrmBoat()
    {
        // Arrange: 24 SRM tubes reach the LRM-boat threshold by count, but they are not LRM
        // launchers, and the laser does not count at all, so the LRM-boat rule must not match.
        var unit = Substitute.For<IUnit>();
        unit.GetAvailableComponents<Weapon>().Returns(
            [new Srm6(), new Srm6(), new Srm6(), new Srm6(), new MediumLaser()]);
        unit.GetMovementPoints(MovementType.Walk).Returns(4);
        unit.GetMovementPoints(MovementType.Jump).Returns(0);

        // Act
        var result = unit.GetTacticalRole();

        // Assert
        result.ShouldBe(UnitTacticalRole.Trooper);
    }

    [Fact]
    public void GetTacticalRole_WhenUnitHasLowWalkMP_ReturnsBrawler()
    {
        // Arrange
        var unit = Substitute.For<IUnit>();
        unit.GetAvailableComponents<Weapon>().Returns([]);
        unit.GetMovementPoints(MovementType.Walk).Returns(3);

        // Act
        var result = unit.GetTacticalRole();

        // Assert
        result.ShouldBe(UnitTacticalRole.Brawler);
    }
    
    [Fact]
    public void GetTacticalRole_WhenUnitHasJumpJets_ReturnsJumper()
    {
        // Arrange
        var unit = Substitute.For<IUnit>();
        unit.GetAvailableComponents<Weapon>().Returns([]);
        unit.GetMovementPoints(MovementType.Walk).Returns(4); // Not Scout (>6), Not Brawler (<4)
        unit.GetMovementPoints(MovementType.Jump).Returns(4); // Has Jump MP

        // Act
        var result = unit.GetTacticalRole();

        // Assert
        result.ShouldBe(UnitTacticalRole.Jumper);
    }

    [Fact]
    public void GetTacticalRole_WhenUnitHasAverageWalkMP_ReturnsTrooper()
    {
        // Arrange
        var unit = Substitute.For<IUnit>();
        unit.GetAvailableComponents<Weapon>().Returns([]);
        unit.GetMovementPoints(MovementType.Walk).Returns(4); // Not Scout (>6), Not Brawler (<4)
        unit.GetMovementPoints(MovementType.Jump).Returns(0); // No Jump

        // Act
        var result = unit.GetTacticalRole();

        // Assert
        result.ShouldBe(UnitTacticalRole.Trooper);
    }

    [Fact]
    public void GetAttackDirection_WhenAttackerIsInTheFrontArc_ReturnsFront()
    {
        // Arrange
        var target = CreateUnitAt(new HexCoordinates(0, 0), HexDirection.Top);
        var attacker = CreateUnitAt(new HexCoordinates(0, -1), HexDirection.Top);

        // Act
        var result = target.GetAttackDirection(attacker);

        // Assert
        result.ShouldBe(HitDirection.Front);
    }

    [Fact]
    public void GetAttackDirection_WhenAttackerIsInTheLeftArc_ReturnsLeft()
    {
        // Arrange
        var target = CreateUnitAt(new HexCoordinates(0, 0), HexDirection.Top);
        var attacker = CreateUnitAt(new HexCoordinates(-2, 0), HexDirection.Top);

        // Act
        var result = target.GetAttackDirection(attacker);

        // Assert
        result.ShouldBe(HitDirection.Left);
    }

    [Fact]
    public void GetAttackDirection_WhenAttackerIsInTheRightArc_ReturnsRight()
    {
        // Arrange
        var target = CreateUnitAt(new HexCoordinates(0, 0), HexDirection.Top);
        var attacker = CreateUnitAt(new HexCoordinates(2, 0), HexDirection.Top);

        // Act
        var result = target.GetAttackDirection(attacker);

        // Assert
        result.ShouldBe(HitDirection.Right);
    }

    [Fact]
    public void GetAttackDirection_WhenAttackerIsInTheRearArc_ReturnsRear()
    {
        // Arrange
        var target = CreateUnitAt(new HexCoordinates(0, 0), HexDirection.Top);
        var attacker = CreateUnitAt(new HexCoordinates(0, 1), HexDirection.Top);

        // Act
        var result = target.GetAttackDirection(attacker);

        // Assert
        result.ShouldBe(HitDirection.Rear);
    }

    [Fact]
    public void GetAttackDirection_WhenAttackerHasNoPosition_ReturnsFront()
    {
        // Arrange
        var target = CreateUnitAt(new HexCoordinates(0, 0), HexDirection.Top);
        var attacker = Substitute.For<IUnit>();
        attacker.Position.Returns((HexPosition?)null);

        // Act
        var result = target.GetAttackDirection(attacker);

        // Assert
        result.ShouldBe(HitDirection.Front);
    }

    [Fact]
    public void GetAttackDirection_WhenTargetHasNoPosition_ReturnsFront()
    {
        // Arrange
        var target = Substitute.For<IUnit>();
        target.Position.Returns((HexPosition?)null);
        var attacker = CreateUnitAt(new HexCoordinates(0, 0), HexDirection.Top);

        // Act
        var result = target.GetAttackDirection(attacker);

        // Assert
        result.ShouldBe(HitDirection.Front);
    }

    [Fact]
    public void GetAttackDirection_WhenThereIsNoAttacker_ReturnsFront()
    {
        // Arrange
        var target = CreateUnitAt(new HexCoordinates(0, 0), HexDirection.Top);

        // Act
        var result = target.GetAttackDirection(null);

        // Assert
        result.ShouldBe(HitDirection.Front);
    }

    [Fact]
    public void GetAttackDirectionFrom_WhenTheOriginIsInTheLeftArc_ReturnsLeft()
    {
        // Arrange
        var target = CreateUnitAt(new HexCoordinates(0, 0), HexDirection.Top);

        // Act
        var result = target.GetAttackDirectionFrom(new HexCoordinates(-2, 0));

        // Assert
        result.ShouldBe(HitDirection.Left);
    }

    [Fact]
    public void GetAttackDirectionFrom_WhenTheOriginIsTheUnitsOwnHex_ReturnsFront()
    {
        // Arrange: an attack cannot come from the target's own hex.
        var target = CreateUnitAt(new HexCoordinates(0, 0), HexDirection.Top);

        // Act
        var result = target.GetAttackDirectionFrom(new HexCoordinates(0, 0));

        // Assert
        result.ShouldBe(HitDirection.Front);
    }

    [Fact]
    public void GetAttackDirectionFrom_WhenTheUnitHasNoPosition_ReturnsFront()
    {
        // Arrange
        var target = Substitute.For<IUnit>();
        target.Position.Returns((HexPosition?)null);

        // Act
        var result = target.GetAttackDirectionFrom(new HexCoordinates(0, 0));

        // Assert
        result.ShouldBe(HitDirection.Front);
    }

    private static IUnit CreateUnitAt(HexCoordinates coordinates, HexDirection facing)
    {
        var unit = Substitute.For<IUnit>();
        unit.Position.Returns(new HexPosition(coordinates, facing));
        return unit;
    }
}

