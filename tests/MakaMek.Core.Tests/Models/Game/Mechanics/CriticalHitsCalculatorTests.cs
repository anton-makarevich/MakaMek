using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Core.Models.Game.Dice;
using Sanet.MakaMek.Core.Models.Game.Mechanics;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Components;
using Sanet.MakaMek.Core.Models.Units.Components.Internal;
using Sanet.MakaMek.Core.Models.Units.Components.Internal.Actuators;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons.Missile;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Sanet.MakaMek.Core.Tests.Models.Units.Components.Weapons;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Core.Utils;
using Shouldly;

namespace Sanet.MakaMek.Core.Tests.Models.Game.Mechanics;

public class CriticalHitsCalculatorTests
{
    private readonly IDiceRoller _mockDiceRoller = Substitute.For<IDiceRoller>();
    private readonly IDamageTransferCalculator _mockDamageTransferCalculator = Substitute.For<IDamageTransferCalculator>();
    private readonly CriticalHitsCalculator _sut;
    private readonly MechFactory _mechFactory;

    public CriticalHitsCalculatorTests()
    {
        // Setup rules provider
        IRulesProvider rules = new TotalWarfareRulesProvider();

        // Setup localization service for unit creation
        var localizationService = Substitute.For<ILocalizationService>();

        // Setup mech factory
        _mechFactory = new MechFactory(
            rules,
            new ClassicBattletechComponentProvider(),
            localizationService);

        // Setup calculator with mock dice roller, damage transfer calculator, and simulation factory
        _sut = new CriticalHitsCalculator(_mockDiceRoller, _mockDamageTransferCalculator, _mechFactory);
    }
    
    // Helper methods for creating test data
    private Unit CreateTestMech()
    {
        var mechData = MechFactoryTests.CreateDummyMechData();
        return _mechFactory.Create(mechData);
    }
    
    private static LocationDamageData CreateLocationDamageData(PartLocation location, int armorDamage,
        int structureDamage)
    {
        return new LocationDamageData(location, armorDamage, structureDamage, false);
    }

    [Fact]
    public void CalculateCriticalHitsForHeatExplosion_ShouldReturnSingleCriticalHit_WhenNoDamage()
    {
        // Arrange
        var testUnit = CreateTestMech();
        var centerTorso = testUnit.Parts[PartLocation.CenterTorso];

        // Add an explodable ammo component
        var ammo = AmmoTests.CreateAmmo(Lrm5.Definition, 24);
        centerTorso.TryAddComponent(ammo, [10]).ShouldBeTrue();

        // Setup structure damage calculator to return damage from explosion
        _mockDamageTransferCalculator.CalculateExplosionDamage(
                Arg.Any<Unit>(),
                Arg.Is<PartLocation>(l => l == PartLocation.CenterTorso),
                Arg.Is<int>(d => d > 0))
            .Returns([
                new LocationDamageData(PartLocation.CenterTorso, 0, 0, false) // no damage to not chain calculations
            ]);

        // Act
        var result = _sut.CalculateCriticalHitsForHeatExplosion(testUnit, ammo).CriticalHits;

        // Assert
        result.Count.ShouldBe(1);
        var locationData = result[0];
        locationData.Location.ShouldBe(PartLocation.CenterTorso);
        locationData.Roll.ShouldBeEmpty(); // No roll for forced critical hit
        locationData.NumCriticalHits.ShouldBe(1); // One forced critical hit
        locationData.HitComponents.ShouldNotBeNull();
        locationData.HitComponents!.Length.ShouldBe(1);
        locationData.HitComponents[0].Slot.ShouldBe(10);
        locationData.HitComponents[0].ExplosionDamageDistribution.ShouldNotBeEmpty();
        locationData.HitComponents[0].ExplosionDamageDistribution.Length.ShouldBe(1);
        locationData.HitComponents[0].ExplosionDamageDistribution[0].Location.ShouldBe(PartLocation.CenterTorso);
        locationData.HitComponents[0].ExplosionDamageDistribution[0].StructureDamage.ShouldBe(0);
    }

    [Fact]
    public void CalculateCriticalHitsForHeatExplosion_ShouldApplyForcedExplosionBeforeResolvingConsequences()
    {
        var testUnit = CreateTestMech();
        var centerTorso = testUnit.Parts[PartLocation.CenterTorso];
        var ammo = AmmoTests.CreateAmmo(Lrm5.Definition, 24);
        centerTorso.TryAddComponent(ammo, [10]).ShouldBeTrue();
        _mockDamageTransferCalculator.CalculateExplosionDamage(
                Arg.Any<Unit>(),
                Arg.Is<PartLocation>(location => location == PartLocation.CenterTorso),
                Arg.Any<int>())
            .Returns([new LocationDamageData(PartLocation.CenterTorso, 0, 1000, false)]);
        _mockDiceRoller.Roll2D6().Returns([new DiceResult(3), new DiceResult(4)]);

        var result = _sut.CalculateCriticalHitsForHeatExplosion(testUnit, ammo);

        result.CriticalHits.Count.ShouldBe(1);
        result.CriticalHits[0].Roll.ShouldBeEmpty();
        result.DestroyedParts.ShouldNotBeNull();
        result.DestroyedParts.ShouldContain(PartLocation.CenterTorso);
        result.UnitDestroyed.ShouldBeTrue();
        testUnit.Parts[PartLocation.CenterTorso].IsDestroyed.ShouldBeFalse();
        _mockDiceRoller.DidNotReceive().Roll2D6();
    }

    [Fact]
    public void CalculateCriticalHitsForHeatExplosion_ShouldReturnMultipleCriticalHits_WhenExplosionDamageCausedMoreCrits()
    {
        // Arrange
        var testUnit = CreateTestMech();
        var centerTorso = testUnit.Parts[PartLocation.CenterTorso];

        // Add an explodable ammo component
        var ammo = AmmoTests.CreateAmmo(Lrm5.Definition, 24);
        centerTorso.TryAddComponent(ammo, [10]).ShouldBeTrue();

        // Setup structure damage calculator to return damage from explosion
        _mockDamageTransferCalculator.CalculateExplosionDamage(
                Arg.Any<Unit>(),
                Arg.Is<PartLocation>(l => l == PartLocation.CenterTorso),
                Arg.Is<int>(d => d > 0))
            .Returns(
            [new LocationDamageData(PartLocation.CenterTorso, 0, 5, false)],
                [new LocationDamageData(PartLocation.CenterTorso, 0, 0, false)]);
        // Setup dice roller for critical hit checks
        _mockDiceRoller.Roll2D6().Returns([new DiceResult(4), new DiceResult(4)]); // Roll of 8 for 1 crit
        _mockDiceRoller.RollD6().Returns(
            new DiceResult(2), // First group
            new DiceResult(2)  // First slot 
        );

        // Act
        var result = _sut.CalculateCriticalHitsForHeatExplosion(testUnit, ammo).CriticalHits;

        // Assert
        result.Count.ShouldBe(2);
        var initialCrit = result[0];
        initialCrit.Location.ShouldBe(PartLocation.CenterTorso);
        initialCrit.Roll.ShouldBeEmpty(); // No roll for forced critical hit
        initialCrit.NumCriticalHits.ShouldBe(1); // One forced critical hit
        initialCrit.HitComponents.ShouldNotBeNull();
        initialCrit.HitComponents!.Length.ShouldBe(1);
        initialCrit.HitComponents[0].Slot.ShouldBe(10);
        initialCrit.HitComponents[0].ExplosionDamageDistribution.Length.ShouldBe(1);
        initialCrit.HitComponents[0].ExplosionDamageDistribution[0].Location.ShouldBe(PartLocation.CenterTorso);
        initialCrit.HitComponents[0].ExplosionDamageDistribution[0].StructureDamage.ShouldBe(5);
        
        var explosionCrit = result[1];
        explosionCrit.Location.ShouldBe(PartLocation.CenterTorso);
        explosionCrit.Roll.ShouldBe([4, 4]); // Roll of 8 for 1 crit
        explosionCrit.NumCriticalHits.ShouldBe(1); // One crit from the explosion
        explosionCrit.HitComponents.ShouldNotBeNull();
        explosionCrit.HitComponents!.Length.ShouldBe(1);
        explosionCrit.HitComponents[0].Slot.ShouldBe(1);
        explosionCrit.HitComponents[0].ExplosionDamageDistribution.ShouldBeEmpty();
    }
    
    [Fact]
    public void CalculateCriticalHitsForHeatExplosion_ShouldReturnEmptyList_WhenComponentHasNoMountedSlots()
    {
        // Arrange
        var testUnit = CreateTestMech();

        // Create an ammo component not mounted to any part (no slots)
        var ammo = AmmoTests.CreateAmmo(Lrm5.Definition, 24);
        // Don't mount it to any part, so MountedAtSlots will be empty

        // Act
        var result = _sut.CalculateCriticalHitsForHeatExplosion(testUnit, ammo).CriticalHits;

        // Assert
        result.ShouldBeEmpty(); // Should return null when the component has no mounted slots
        _mockDiceRoller.DidNotReceive().Roll2D6(); // Should not roll dice
    }


    
    [Fact]
    public void CalculateCriticalHitsForHeatExplosion_ShouldReturnEmptyList_WhenExplosionDamageIsZero()
    {
        // Arrange
        var testUnit = CreateTestMech();
        var centerTorso = testUnit.Parts[PartLocation.CenterTorso];

        // Ammo with 0 rounds -> zero explosion damage
        var ammo = AmmoTests.CreateAmmo(Lrm5.Definition, 0);
        centerTorso.TryAddComponent(ammo).ShouldBeTrue();

        // Act
        var result = _sut.CalculateCriticalHitsForHeatExplosion(testUnit, ammo).CriticalHits;

        // Assert
        result.ShouldBeEmpty();
        _mockDamageTransferCalculator.DidNotReceive().CalculateExplosionDamage(Arg.Any<Unit>(), Arg.Any<PartLocation>(), Arg.Any<int>());
        _mockDiceRoller.DidNotReceive().Roll2D6();
    }

    [Fact]
    public void CalculateCriticalHitsForHeatExplosion_ShouldReturnNone_WhenForcedSlotHasNoComponentOnTarget()
    {
        // Arrange — the ammo belongs to another unit, so its mount location and slot do not
        // resolve to any component on the target's simulation copy.
        var target = CreateTestMech();
        var otherUnit = CreateTestMech();
        var ammo = AmmoTests.CreateAmmo(Lrm5.Definition, 24);
        otherUnit.Parts[PartLocation.CenterTorso].TryAddComponent(ammo, [10]).ShouldBeTrue();

        // Act
        var result = _sut.CalculateCriticalHitsForHeatExplosion(target, ammo);

        // Assert
        result.CriticalHits.ShouldBeEmpty();
        result.DestroyedParts.ShouldBeNull();
        result.UnitDestroyed.ShouldBeFalse();
        _mockDamageTransferCalculator.DidNotReceive()
            .CalculateExplosionDamage(Arg.Any<Unit>(), Arg.Any<PartLocation>(), Arg.Any<int>());
        _mockDiceRoller.DidNotReceive().Roll2D6();
        _mockDiceRoller.DidNotReceive().RollD6();
        target.Parts[PartLocation.CenterTorso].HitSlots.ShouldBeEmpty();
    }

    [Fact]
    public void CalculateCriticalHitsForHeatExplosion_ShouldReturnNone_WhenComponentAtForcedSlotCannotExplode()
    {
        // Arrange — the forced slot on the target holds a non-explosive component instead of
        // the ammo whose mount metadata was passed in.
        var target = CreateTestMech();
        target.Parts[PartLocation.CenterTorso].TryAddComponent(new Masc(), [10]).ShouldBeTrue();
        var otherUnit = CreateTestMech();
        var ammo = AmmoTests.CreateAmmo(Lrm5.Definition, 24);
        otherUnit.Parts[PartLocation.CenterTorso].TryAddComponent(ammo, [10]).ShouldBeTrue();

        // Act
        var result = _sut.CalculateCriticalHitsForHeatExplosion(target, ammo);

        // Assert
        result.CriticalHits.ShouldBeEmpty();
        result.DestroyedParts.ShouldBeNull();
        result.UnitDestroyed.ShouldBeFalse();
        _mockDamageTransferCalculator.DidNotReceive()
            .CalculateExplosionDamage(Arg.Any<Unit>(), Arg.Any<PartLocation>(), Arg.Any<int>());
        _mockDiceRoller.DidNotReceive().Roll2D6();
        _mockDiceRoller.DidNotReceive().RollD6();
        target.Parts[PartLocation.CenterTorso].HitSlots.ShouldBeEmpty();
    }

    [Fact]
    public void CalculateCriticalHitsForHeatExplosion_ShouldNotReportPreexistingDestroyedParts()
    {
        var testUnit = CreateTestMech();
        var leftArm = testUnit.Parts[PartLocation.LeftArm];
        leftArm.ApplyDamage(10, HitDirection.Front);
        leftArm.IsDestroyed.ShouldBeTrue();

        var centerTorso = testUnit.Parts[PartLocation.CenterTorso];
        var ammo = AmmoTests.CreateAmmo(Lrm5.Definition, 24);
        centerTorso.TryAddComponent(ammo, [10]).ShouldBeTrue();
        _mockDamageTransferCalculator.CalculateExplosionDamage(
                Arg.Any<Unit>(),
                Arg.Is<PartLocation>(location => location == PartLocation.CenterTorso),
                Arg.Any<int>())
            .Returns([new LocationDamageData(PartLocation.CenterTorso, 0, 0, false)]);

        var result = _sut.CalculateCriticalHitsForHeatExplosion(testUnit, ammo);

        result.CriticalHits.ShouldNotBeEmpty();
        result.DestroyedParts.ShouldBeNull();
        result.UnitDestroyed.ShouldBeFalse();
        testUnit.Parts[PartLocation.LeftArm].IsDestroyed.ShouldBeTrue();
    }

    [Fact]
    public void CalculateForcedCriticalHits_ShouldHitEachIntactLegWithoutDeterminingRoll()
    {
        var testUnit = CreateTestMech();
        _mockDiceRoller.RollD6().Returns(new DiceResult(1)); // slot 0: Hip actuator

        var result = _sut.CalculateForcedCriticalHits(
            testUnit, [PartLocation.LeftLeg, PartLocation.RightLeg]);

        result.ShouldNotBeNull();
        result.CriticalHits.Count.ShouldBe(2);
        result.CriticalHits.Select(hit => hit.Location)
            .ShouldContain(PartLocation.LeftLeg);
        result.CriticalHits.Select(hit => hit.Location)
            .ShouldContain(PartLocation.RightLeg);
        foreach (var hit in result.CriticalHits)
        {
            hit.Roll.ShouldBeEmpty();
            hit.NumCriticalHits.ShouldBe(1);
            hit.IsBlownOff.ShouldBeFalse();
            hit.HitComponents.ShouldNotBeNull();
            hit.HitComponents.Length.ShouldBe(1);
            hit.HitComponents[0].Slot.ShouldBe(0);
            hit.HitComponents[0].Type.ShouldBe(MakaMekComponent.Hip);
        }
        _mockDiceRoller.DidNotReceive().Roll2D6();
        testUnit.GetAllComponents<HipActuator>()
            .ShouldAllBe(hip => !hip.IsDestroyed);
    }

    [Fact]
    public void CalculateForcedCriticalHits_ShouldSkipDestroyedLegs()
    {
        var testUnit = CreateTestMech();
        testUnit.Parts[PartLocation.LeftLeg].ApplyDamage(100, HitDirection.Front);
        testUnit.Parts[PartLocation.LeftLeg].IsDestroyed.ShouldBeTrue();
        _mockDiceRoller.RollD6().Returns(new DiceResult(1));

        var result = _sut.CalculateForcedCriticalHits(
            testUnit, [PartLocation.LeftLeg, PartLocation.RightLeg]);

        result.ShouldNotBeNull();
        result.CriticalHits.Count.ShouldBe(1);
        result.CriticalHits[0].Location.ShouldBe(PartLocation.RightLeg);
    }

    [Fact]
    public void CalculateForcedCriticalHits_ShouldHitMascInLeg()
    {
        var testUnit = CreateTestMech();
        var leftLeg = testUnit.Parts[PartLocation.LeftLeg];
        var masc = new Masc();
        leftLeg.TryAddComponent(masc, [4]).ShouldBeTrue();
        _mockDiceRoller.RollD6().Returns(new DiceResult(5)); // slot 4: MASC

        var result = _sut.CalculateForcedCriticalHits(testUnit, [PartLocation.LeftLeg]);

        result.ShouldNotBeNull();
        result.CriticalHits.Single().HitComponents!.Single().Type.ShouldBe(MakaMekComponent.Masc);
        masc.IsDestroyed.ShouldBeFalse();
    }

    [Fact]
    public void CalculateForcedCriticalHits_ShouldResolveExplosionDamageAndReportNewlyDestroyedParts()
    {
        var testUnit = CreateTestMech();
        var leftLeg = testUnit.Parts[PartLocation.LeftLeg];
        var ammo = AmmoTests.CreateAmmo(Lrm5.Definition, 24);
        leftLeg.TryAddComponent(ammo, [4]).ShouldBeTrue();
        _mockDiceRoller.RollD6().Returns(
            new DiceResult(5), // slot 4 on LeftLeg: ammo
            new DiceResult(1)); // slot 0 on RightLeg during chained critical hit
        _mockDiceRoller.Roll2D6().Returns([new DiceResult(4), new DiceResult(4)]);
        _mockDamageTransferCalculator.CalculateExplosionDamage(
                Arg.Any<Unit>(),
                Arg.Is<PartLocation>(location => location == PartLocation.LeftLeg),
                Arg.Any<int>())
            .Returns([
                new LocationDamageData(PartLocation.RightLeg, 0, 2, false),
                new LocationDamageData(PartLocation.LeftArm, 0, 1000, false)
            ]);

        var result = _sut.CalculateForcedCriticalHits(testUnit, [PartLocation.LeftLeg]);

        result.ShouldNotBeNull();
        result.CriticalHits.Count.ShouldBe(2);
        result.CriticalHits[0].Location.ShouldBe(PartLocation.LeftLeg);
        var ammoHit = result.CriticalHits[0].HitComponents!.Single();
        ammoHit.Type.ShouldBe(ammo.ComponentType);
        ammoHit.ExplosionDamageDistribution.Length.ShouldBe(2);
        result.CriticalHits[1].Location.ShouldBe(PartLocation.RightLeg);
        result.CriticalHits[1].HitComponents!.Single().Type.ShouldBe(MakaMekComponent.Hip);
        result.DestroyedParts.ShouldBe([PartLocation.LeftArm]);
        result.UnitDestroyed.ShouldBeFalse();
        testUnit.Parts[PartLocation.LeftArm].IsDestroyed.ShouldBeFalse();
    }

    // Tests moved from WeaponAttackResolutionPhaseTests - testing critical hits logic directly

    [Fact]
    public void CalculateCriticalHits_ShouldReturnNull_WhenOnlyArmorDamage()
    {
        // Arrange
        var testUnit = CreateTestMech();
        List<LocationDamageData> hitLocationsData = [
            CreateLocationDamageData(PartLocation.CenterTorso, 5, 0) // Only armor damage
        ];

        // Act
        var result = _sut.CalculateCriticalHits(testUnit, hitLocationsData);

        // Assert
        result.ShouldBeNull(); // No critical hits when no structure damage
        _mockDiceRoller.DidNotReceive().Roll2D6(); // Should not roll dice
    }

    [Fact]
    public void CalculateCriticalHits_ShouldReturnCommand_WhenStructureDamageOccurs()
    {
        // Arrange
        var testUnit = CreateTestMech();
        List<LocationDamageData> hitLocationsData = [
            CreateLocationDamageData(PartLocation.CenterTorso, 3, 2) // Structure damage
        ];

        // Setup dice roller for critical hit checks
        _mockDiceRoller.Roll2D6().Returns([new DiceResult(4), new DiceResult(4)]); // Roll of 8
        _mockDiceRoller.RollD6().Returns(new DiceResult(2)); // Slot

        // Act
        var result = _sut.CalculateCriticalHits(testUnit, hitLocationsData);

        // Assert
        result.ShouldNotBeNull();
        result.TargetId.ShouldBe(testUnit.Id);
        result.CriticalHits.Count.ShouldBe(1);
        result.CriticalHits[0].Location.ShouldBe(PartLocation.CenterTorso);
        result.CriticalHits[0].NumCriticalHits.ShouldBe(1);
        testUnit.Events.ShouldBeEmpty("Critical-hit calculation must not mutate the authoritative unit");
        testUnit.Parts[PartLocation.CenterTorso].HitSlots.ShouldBeEmpty(
            "Critical-hit slots must be applied by the server command flow, not during calculation");
        _mockDiceRoller.Received(1).Roll2D6();
    }

    [Fact]
    public void CalculateCriticalHits_WhenPilotWouldDieOnSimulation_ShouldNotDestroyUnitAndLeaveOriginalPilotAlive()
    {
        // Arrange
        var testUnit = CreateTestMech();
        var pilot = new MechWarrior("John", "Doe");
        testUnit.AssignPilot(pilot);
        var capturingFactory = new CapturingMechFactory(_mechFactory);
        var calculator = new CriticalHitsCalculator(
            _mockDiceRoller,
            _mockDamageTransferCalculator,
            capturingFactory);
        List<LocationDamageData> hitLocationsData =
        [
            CreateLocationDamageData(PartLocation.Head, 0, 1)
        ];
        _mockDiceRoller.Roll2D6().Returns([new DiceResult(4), new DiceResult(4)]); // Roll of 8 = 1 critical hit
        _mockDiceRoller.RollD6().Returns(new DiceResult(3)); // Head slot 2 = cockpit

        // Act
        var result = calculator.CalculateCriticalHits(testUnit, hitLocationsData);

        // Assert
        result.ShouldNotBeNull();
        result.UnitDestroyed.ShouldBeFalse("pilot loss makes the unit out of commission, not destroyed");
        result.DestroyedParts.ShouldBeNull("only the pilot died; no location was destroyed");

        var simulationUnit = capturingFactory.CreatedUnits.ShouldHaveSingleItem();
        simulationUnit.Parts[PartLocation.Head].GetComponents<Cockpit>()
            .ShouldHaveSingleItem()
            .IsDestroyed.ShouldBeTrue("the cockpit critical hit should be applied to the simulation unit");
        simulationUnit.Pilot.ShouldNotBeNull();
        simulationUnit.Pilot!.IsDead.ShouldBeTrue("the simulation pilot should die from the cockpit hit");
        simulationUnit.IsOutOfCommission.ShouldBeTrue("pilot loss makes the simulation unit out of commission");

        pilot.IsDead.ShouldBeFalse("calculation must evaluate pilot death on a simulation copy, not the original unit");
        testUnit.IsDestroyed.ShouldBeFalse("critical-hit calculation must not mutate the authoritative unit");
        testUnit.IsOutOfCommission.ShouldBeFalse("the original unit must stay in commission");
    }

    [Fact]
    public void CalculateCriticalHits_ShouldCalculateForMultipleLocations_WhenMultipleStructureDamage()
    {
        // Arrange
        var testUnit = CreateTestMech();
        List<LocationDamageData> hitLocationsData = [
            CreateLocationDamageData(PartLocation.CenterTorso, 3, 2), // Structure damage
            CreateLocationDamageData(PartLocation.LeftArm, 2, 1)     // Structure damage
        ];

        // Setup dice roller for critical hit checks
        _mockDiceRoller.Roll2D6().Returns(
            [new DiceResult(4), new DiceResult(4)], // First location
            [new DiceResult(3), new DiceResult(3)]  // Second location
        );
        _mockDiceRoller.RollD6().Returns(
            new DiceResult(2), // First slot
            new DiceResult(1)  // Second slot
        );

        // Act
        var result = _sut.CalculateCriticalHits(testUnit, hitLocationsData);

        // Assert
        result.ShouldNotBeNull();
        result.CriticalHits.Count.ShouldBe(2);
        result.CriticalHits.ShouldContain(ch => ch.Location == PartLocation.CenterTorso);
        result.CriticalHits.ShouldContain(ch => ch.Location == PartLocation.LeftArm);
        _mockDiceRoller.Received(2).Roll2D6();
    }

    [Fact]
    public void CalculateCriticalHits_ShouldNotProcessExplosionDamage_WhenStructureDamageIsZero()
    {
        // Arrange
        var testUnit = CreateTestMech();
        List<LocationDamageData> hitLocationsData = [
            CreateLocationDamageData(PartLocation.CenterTorso, 3, 2) // Structure damage
        ];

        // Setup dice roller and explosion damage with zero structure damage
        _mockDiceRoller.Roll2D6().Returns([new DiceResult(4), new DiceResult(4)]);
        _mockDiceRoller.RollD6().Returns(new DiceResult(2));

        // Setup explosion damage with zero structure damage
        var explosionDamage = new LocationDamageData(PartLocation.LeftTorso, 0, 0, false);
        _mockDamageTransferCalculator.CalculateExplosionDamage(
                Arg.Any<Unit>(),
                Arg.Any<PartLocation>(),
                Arg.Any<int>())
            .Returns([explosionDamage]);

        // Act
        var result = _sut.CalculateCriticalHits(testUnit, hitLocationsData);

        // Assert
        result.ShouldNotBeNull();
        result.CriticalHits.Count.ShouldBe(1); // Only initial critical hit, no explosion processing
        result.CriticalHits[0].Location.ShouldBe(PartLocation.CenterTorso);
    }

    [Fact]
    public void CalculateCriticalHits_ShouldProcessExplosionDamage_WhenCriticalHitCausesExplosion()
    {
        // Arrange
        var testUnit = CreateTestMech();
        var centerTorso = testUnit.Parts[PartLocation.CenterTorso];

        // Add an explodable ammo component
        var ammo = AmmoTests.CreateAmmo(Lrm5.Definition, 24);
        centerTorso.TryAddComponent(ammo, [10]).ShouldBeTrue();

        List<LocationDamageData> hitLocationsData = [
            CreateLocationDamageData(PartLocation.CenterTorso, 3, 2) // Structure damage
        ];

        // Setup dice roller to hit the ammo component
        _mockDiceRoller.Roll2D6().Returns(
            [new DiceResult(4), new DiceResult(4)], // Initial critical hit
            [new DiceResult(4), new DiceResult(4)]  // Explosion critical hit
        );
        _mockDiceRoller.RollD6().Returns(
            new DiceResult(5), // Second group
            new DiceResult(5), // Hit ammo slot (10 -> slot 5 in 6-sided die)
            new DiceResult(2)  // Explosion critical hit slot
        );

        // Setup explosion damage
        var explosionDamage = new LocationDamageData(PartLocation.LeftTorso, 0, 2, false);
        _mockDamageTransferCalculator.CalculateExplosionDamage(
                Arg.Any<Unit>(),
                Arg.Is<PartLocation>(l => l == PartLocation.CenterTorso),
                Arg.Is<int>(d => d > 0))
            .Returns([explosionDamage]);

        // Act
        var result = _sut.CalculateCriticalHits(testUnit, hitLocationsData);

        // Assert
        result.ShouldNotBeNull();
        result.CriticalHits.Count.ShouldBe(2); 
        result.CriticalHits.ShouldContain(ch => ch.Location == PartLocation.CenterTorso);
        result.CriticalHits.ShouldContain(ch => ch.Location == PartLocation.LeftTorso);
        _mockDiceRoller.Received(2).Roll2D6(); 
    }

    [Fact]
    public void CalculateCriticalHits_ShouldProcessChainedExplosions_WhenExplosionCausesAnotherExplosion()
    {
        // Arrange
        var testUnit = CreateTestMech();
        var centerTorso = testUnit.Parts[PartLocation.CenterTorso];
        var leftTorso = testUnit.Parts[PartLocation.LeftTorso];

        // Add explodable ammo components
        var ammo1 = AmmoTests.CreateAmmo(Lrm5.Definition, 24);
        centerTorso.TryAddComponent(ammo1, [10]).ShouldBeTrue();
        var ammo2 = AmmoTests.CreateAmmo(Lrm5.Definition, 24);
        leftTorso.TryAddComponent(ammo2, [8]).ShouldBeTrue();

        List<LocationDamageData> hitLocationsData = [
            CreateLocationDamageData(PartLocation.CenterTorso, 3, 2) // Initial structure damage
        ];

        // Setup dice roller for chained explosions
        _mockDiceRoller.Roll2D6().Returns(
            [new DiceResult(4), new DiceResult(4)], // Initial critical hit
            [new DiceResult(4), new DiceResult(4)], // First explosion critical hit
            [new DiceResult(4), new DiceResult(4)]  // Second explosion critical hit
        );
        _mockDiceRoller.RollD6().Returns(
            new DiceResult(5), // second group
            new DiceResult(5), // Hit first ammo
            new DiceResult(5), // Second group
            new DiceResult(3), // Hit second ammo
            new DiceResult(1)  // Final critical hit slot
        );

        // Setup explosion damages
        var firstExplosionDamage = new LocationDamageData(PartLocation.LeftTorso, 0, 2, false);
        var secondExplosionDamage = new LocationDamageData(PartLocation.RightTorso, 0, 2, false);

        _mockDamageTransferCalculator.CalculateExplosionDamage(
                Arg.Any<Unit>(),
                Arg.Is<PartLocation>(l => l == PartLocation.CenterTorso),
                Arg.Any<int>())
            .Returns([firstExplosionDamage]);

        _mockDamageTransferCalculator.CalculateExplosionDamage(
                Arg.Any<Unit>(),
                Arg.Is<PartLocation>(l => l == PartLocation.LeftTorso),
                Arg.Any<int>())
            .Returns([secondExplosionDamage]);

        // Act
        var result = _sut.CalculateCriticalHits(testUnit, hitLocationsData);

        // Assert
        result.ShouldNotBeNull();
        result.CriticalHits.Count.ShouldBe(3); 
        result.CriticalHits.ShouldContain(ch => ch.Location == PartLocation.CenterTorso);
        result.CriticalHits.ShouldContain(ch => ch.Location == PartLocation.LeftTorso);
        result.CriticalHits.ShouldContain(ch => ch.Location == PartLocation.RightTorso);
        _mockDiceRoller.Received(3).Roll2D6(); 
    }

    [Fact]
    public void CalculateCriticalHits_ShouldProcessMultipleExplosionsFromSameLocation_WhenMultipleComponentsExplode()
    {
        // Arrange
        var testUnit = CreateTestMech();
        var centerTorso = testUnit.Parts[PartLocation.CenterTorso];

        // Add multiple explodable ammo components
        var ammo1 = AmmoTests.CreateAmmo(Lrm5.Definition, 24);
        centerTorso.TryAddComponent(ammo1, [10]).ShouldBeTrue();
        var ammo2 = AmmoTests.CreateAmmo(Lrm5.Definition, 24);
        centerTorso.TryAddComponent(ammo2, [11]).ShouldBeTrue();

        List<LocationDamageData> hitLocationsData = [
            CreateLocationDamageData(PartLocation.CenterTorso, 3, 2) // Structure damage
        ];

        // Setup dice roller for multiple explosions
        _mockDiceRoller.Roll2D6().Returns(
            [new DiceResult(5), new DiceResult(5)], // Initial critical hit (2 crits)
            [new DiceResult(3), new DiceResult(3)], // First explosion critical hit
            [new DiceResult(2), new DiceResult(3)]  // Second explosion critical hit
        );
        _mockDiceRoller.RollD6().Returns(
            new DiceResult(5), // Second group
            new DiceResult(5), // Hit first ammo
            new DiceResult(5), // Second group
            new DiceResult(6), // Hit second ammo
            new DiceResult(1), // First explosion slot
            new DiceResult(2)  // Second explosion slot
        );

        // Setup explosion damages
        var firstExplosionDamage = new LocationDamageData(PartLocation.LeftTorso, 0, 2, false);
        var secondExplosionDamage = new LocationDamageData(PartLocation.RightTorso, 0, 2, false);

        _mockDamageTransferCalculator.CalculateExplosionDamage(
                Arg.Any<Unit>(),
                Arg.Is<PartLocation>(l => l == PartLocation.CenterTorso),
                Arg.Any<int>())
            .Returns([firstExplosionDamage], [secondExplosionDamage]);

        // Act
        var result = _sut.CalculateCriticalHits(testUnit, hitLocationsData);

        // Assert
        result.ShouldNotBeNull();
        result.CriticalHits.Count.ShouldBe(3); // Initial + 2 explosion
        result.CriticalHits.ShouldContain(ch => ch.Location == PartLocation.CenterTorso);
        result.CriticalHits.ShouldContain(ch => ch.Location == PartLocation.LeftTorso);
        result.CriticalHits.ShouldContain(ch => ch.Location == PartLocation.RightTorso);
        _mockDiceRoller.Received(3).Roll2D6(); 
    }

    [Fact]
    public void CalculateCriticalHits_ShouldHandleMixedDamageScenarios_WhenSomeLocationsHaveStructureDamage()
    {
        // Arrange
        var testUnit = CreateTestMech();
        List<LocationDamageData> hitLocationsData = [
            CreateLocationDamageData(PartLocation.CenterTorso, 5, 0), // Only armor damage
            CreateLocationDamageData(PartLocation.LeftArm, 3, 2),     // Structure damage
            CreateLocationDamageData(PartLocation.RightArm, 4, 0),    // Only armor damage
            CreateLocationDamageData(PartLocation.LeftLeg, 4, 3)      // Structure damage
        ];

        // Setup dice roller for locations with structure damage
        _mockDiceRoller.Roll2D6().Returns(
            [new DiceResult(4), new DiceResult(4)], // LeftArm critical hit
            [new DiceResult(4), new DiceResult(4)]  // LeftLeg critical hit
        );
        _mockDiceRoller.RollD6().Returns(
            new DiceResult(2), // LeftArm slot
            new DiceResult(3)  // LeftLeg slot
        );

        // Act
        var result = _sut.CalculateCriticalHits(testUnit, hitLocationsData);

        // Assert
        result.ShouldNotBeNull();
        result.CriticalHits.Count.ShouldBe(2); // Only locations with structure damage
        result.CriticalHits.ShouldContain(ch => ch.Location == PartLocation.LeftArm);
        result.CriticalHits.ShouldContain(ch => ch.Location == PartLocation.LeftLeg);
        result.CriticalHits.ShouldNotContain(ch => ch.Location == PartLocation.CenterTorso);
        result.CriticalHits.ShouldNotContain(ch => ch.Location == PartLocation.RightArm);
        _mockDiceRoller.Received(2).Roll2D6(); // Only for locations with structure damage
    }

    [Fact]
    public void CalculateCriticalHits_ShouldReturnCommandWithZeroCritEntry_WhenNoCriticalHitsOccur()
    {
        // Arrange
        var testUnit = CreateTestMech();
        List<LocationDamageData> hitLocationsData = [
            CreateLocationDamageData(PartLocation.CenterTorso, 3, 2) // Structure damage
        ];

        // Setup dice roller to return no critical hits
        _mockDiceRoller.Roll2D6().Returns([new DiceResult(1), new DiceResult(1)]); // Roll of 2 (no crits)

        // Act
        var result = _sut.CalculateCriticalHits(testUnit, hitLocationsData);

        // Assert
        result.ShouldNotBeNull(); // Public method returns command even with no crits
        result.CriticalHits.Count.ShouldBe(1); // Public API still creates location data even with no crits
        result.CriticalHits[0].NumCriticalHits.ShouldBe(0); // But the location has 0 critical hits
        _mockDiceRoller.Received(1).Roll2D6(); // Should have rolled dice
    }

    [Fact]
    public void CalculateCriticalHits_ShouldNotCalculateCriticalHits_ForAlreadyDestroyedLocation()
    {
        // Arrange
        var testUnit = CreateTestMech();
        // Destroy the left arm before the critical hits resolution
        testUnit.Parts[PartLocation.LeftArm].ApplyDamage(10, HitDirection.Front);
        testUnit.Parts[PartLocation.LeftArm].IsDestroyed.ShouldBeTrue();

        List<LocationDamageData> hitLocationsData = [
            CreateLocationDamageData(PartLocation.LeftArm, 0, 2),  // Structure damage on already destroyed location
            CreateLocationDamageData(PartLocation.CenterTorso, 3, 2) // Structure damage on intact location
        ];

        // Setup dice roller for the intact location critical hit check
        _mockDiceRoller.Roll2D6().Returns([new DiceResult(4), new DiceResult(4)]); // Roll of 8 for 1 crit
        _mockDiceRoller.RollD6().Returns(new DiceResult(2)); // Hit engine slot

        // Act
        var result = _sut.CalculateCriticalHits(testUnit, hitLocationsData);

        // Assert
        result.ShouldNotBeNull();
        result.CriticalHits.Count.ShouldBe(1); // Only the intact location gets critical hits
        result.CriticalHits[0].Location.ShouldBe(PartLocation.CenterTorso);
        result.DestroyedParts.ShouldBeNull(); // No new parts destroyed
    }

    [Fact]
    public void CalculateCriticalHits_ShouldReportNewlyDestroyedParts_WhenExplosionDestroysLocation()
    {
        // Arrange
        var testUnit = CreateTestMech();
        var centerTorso = testUnit.Parts[PartLocation.CenterTorso];

        // Add an explodable ammo component
        var ammo = AmmoTests.CreateAmmo(Lrm5.Definition, 24);
        centerTorso.TryAddComponent(ammo, [10]).ShouldBeTrue();

        List<LocationDamageData> hitLocationsData = [
            CreateLocationDamageData(PartLocation.CenterTorso, 3, 2) // Structure damage
        ];

        // Setup dice roller to hit the ammo component
        _mockDiceRoller.Roll2D6().Returns([new DiceResult(4), new DiceResult(4)]); // Roll of 8 for 1 crit
        _mockDiceRoller.RollD6().Returns(new DiceResult(5)); // Hit ammo slot (10)

        // Setup explosion damage large enough to destroy the left torso
        _mockDamageTransferCalculator.CalculateExplosionDamage(
                Arg.Any<Unit>(),
                Arg.Is<PartLocation>(l => l == PartLocation.CenterTorso),
                Arg.Is<int>(d => d > 0))
            .Returns([new LocationDamageData(PartLocation.LeftTorso, 0, 5, false)]);

        // Act
        var result = _sut.CalculateCriticalHits(testUnit, hitLocationsData);

        // Assert
        result.ShouldNotBeNull();
        result.DestroyedParts.ShouldNotBeNull();
        result.DestroyedParts!.ShouldContain(PartLocation.LeftTorso);
        result.UnitDestroyed.ShouldBeFalse();
        // The authoritative unit must be left untouched; the destruction is reported, not applied.
        testUnit.Parts[PartLocation.LeftTorso].IsDestroyed.ShouldBeFalse();
    }

    [Fact]
    public void CalculateCriticalHits_ShouldReportUnitDestroyed_WhenExplosionDestroysUnit()
    {
        var testUnit = CreateTestMech();
        var centerTorso = testUnit.Parts[PartLocation.CenterTorso];
        var ammo = AmmoTests.CreateAmmo(Lrm5.Definition, 24);
        centerTorso.TryAddComponent(ammo, [10]).ShouldBeTrue();

        List<LocationDamageData> hitLocationsData = [
            CreateLocationDamageData(PartLocation.CenterTorso, 3, 2)
        ];

        _mockDiceRoller.Roll2D6().Returns([new DiceResult(4), new DiceResult(4)]);
        _mockDiceRoller.RollD6().Returns(new DiceResult(5));
        _mockDamageTransferCalculator.CalculateExplosionDamage(
                Arg.Any<Unit>(),
                Arg.Is<PartLocation>(l => l == PartLocation.CenterTorso),
                Arg.Is<int>(d => d > 0))
            .Returns([new LocationDamageData(PartLocation.CenterTorso, 0, 1000, false)]);

        var result = _sut.CalculateCriticalHits(testUnit, hitLocationsData);

        result.ShouldNotBeNull();
        result.UnitDestroyed.ShouldBeTrue();
        result.DestroyedParts.ShouldNotBeNull();
        result.DestroyedParts.ShouldContain(PartLocation.CenterTorso);
        testUnit.IsDestroyed.ShouldBeFalse();
        testUnit.Parts[PartLocation.CenterTorso].IsDestroyed.ShouldBeFalse();
    }

    [Fact]
    public void CalculateCriticalHits_ShouldReturnNull_WhenNoLocationProducesCriticalHitsData()
    {
        // Arrange — the only location carrying structure damage is already destroyed, so no location
        // yields critical-hit data. (This used to stub IUnit.CalculateCriticalHitsData on a mock, which
        // no longer works: the calculator resolves against a clone, so the stub is never consulted.)
        var testUnit = CreateTestMech();
        testUnit.Parts[PartLocation.LeftArm].ApplyDamage(10, HitDirection.Front);
        testUnit.Parts[PartLocation.LeftArm].IsDestroyed.ShouldBeTrue();

        List<LocationDamageData> hitLocationsData = [
            CreateLocationDamageData(PartLocation.LeftArm, 0, 2)
        ];

        // Act
        var result = _sut.CalculateCriticalHits(testUnit, hitLocationsData);

        // Assert
        result.ShouldBeNull();
        _mockDiceRoller.DidNotReceive().Roll2D6(); // Should not roll dice for a destroyed location
    }

    [Fact]
    public void CalculateCriticalHits_ShouldReturnNull_WhenMechProvidesNoCriticalHitsData()
    {
        var testUnit = CreateTestMech();
        var simulationSource = (Mech)CreateTestMech();
        var simulationUnit = new NullCriticalHitsMech(simulationSource);
        var mechFactory = Substitute.For<IMechFactory>();
        mechFactory.Create(Arg.Any<UnitData>()).Returns(simulationUnit);
        var calculator = new CriticalHitsCalculator(
            _mockDiceRoller,
            _mockDamageTransferCalculator,
            mechFactory);
        List<LocationDamageData> hitLocationsData = [
            CreateLocationDamageData(PartLocation.CenterTorso, 0, 2)
        ];

        var result = calculator.CalculateCriticalHits(testUnit, hitLocationsData);

        result.ShouldBeNull();
        _mockDiceRoller.DidNotReceive().Roll2D6();
    }

    [Fact]
    public void CalculateCriticalHits_ShouldOnlyProcessStructureDamageLocations_WhenMultipleHitLocations()
    {
        // Arrange
        var testUnit = CreateTestMech();
        List<LocationDamageData> hitLocationsData = [
            CreateLocationDamageData(PartLocation.CenterTorso, 5, 0), // No structure damage
            CreateLocationDamageData(PartLocation.LeftArm, 3, 1),     // Structure damage
            CreateLocationDamageData(PartLocation.RightArm, 2, 0),    // No structure damage
            CreateLocationDamageData(PartLocation.LeftLeg, 4, 3)      // Structure damage
        ];

        // Setup dice roller for locations with structure damage
        _mockDiceRoller.Roll2D6().Returns(
            [new DiceResult(3), new DiceResult(4)], // LeftArm critical hit
            [new DiceResult(5), new DiceResult(6)]  // LeftLeg critical hit
        );
        _mockDiceRoller.RollD6().Returns(
            new DiceResult(2), // LeftArm slot
            new DiceResult(3)  // LeftLeg slot
        );

        // Act
        var result = _sut.CalculateCriticalHits(testUnit, hitLocationsData);

        // Assert
        result.ShouldNotBeNull();
        result.CriticalHits.Count.ShouldBe(2); // Only locations with structure damage
        result.CriticalHits.ShouldContain(ch => ch.Location == PartLocation.LeftArm);
        result.CriticalHits.ShouldContain(ch => ch.Location == PartLocation.LeftLeg);
        result.CriticalHits.ShouldNotContain(ch => ch.Location == PartLocation.CenterTorso);
        result.CriticalHits.ShouldNotContain(ch => ch.Location == PartLocation.RightArm);
        _mockDiceRoller.Received(2).Roll2D6(); // Only for locations with structure damage
    }

    private sealed class CapturingMechFactory(IMechFactory inner) : IMechFactory
    {
        public List<Mech> CreatedUnits { get; } = [];

        public Mech Create(UnitData unitData)
        {
            var mech = inner.Create(unitData);
            CreatedUnits.Add(mech);
            return mech;
        }
    }

    private sealed class NullCriticalHitsMech : Mech
    {
        public NullCriticalHitsMech(Mech source)
            : base(source.Chassis, source.Model, source.Tonnage, source.Parts.Values, id: source.Id, name: source.Name)
        {
        }

        public override LocationCriticalHitsData? CalculateCriticalHitsData(
            PartLocation location,
            IDiceRoller diceRoller,
            IDamageTransferCalculator damageTransferCalculator) => null;
    }
}
