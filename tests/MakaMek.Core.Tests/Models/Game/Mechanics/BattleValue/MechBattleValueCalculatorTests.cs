using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Assets.Services.PackageReaders;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Components;
using Sanet.MakaMek.Core.Models.Units.Components.Engines;
using Sanet.MakaMek.Core.Models.Units.Components.Internal;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons.Ballistic;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons.Energy;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons.Missile;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.MovementCosts;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Core.Tests.Models.Game.Mechanics.BattleValue;

public class MechBattleValueCalculatorTests
{
    private const int DefaultArmor = 10;
    private const int DefaultRearArmor = 5;
    private const int DefaultTonnage = 20;
    private const int DefaultEngineRating = 100;

    private readonly TotalWarfareRulesProvider _rulesProvider = new();
    private readonly MechBattleValueCalculator _sut;

    public MechBattleValueCalculatorTests()
    {
        _sut = new MechBattleValueCalculator(_rulesProvider);
    }

    [Fact]
    public void CanCalculate_ReturnsTrueForMechs_AndFalseForOtherUnits()
    {
        var mech = CreateMech();
        var otherUnit = Substitute.For<IUnit>();

        _sut.CanCalculate(mech).ShouldBeTrue();
        _sut.CanCalculate(otherUnit).ShouldBeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CalculateBattleValue_ThrowsForNonMechUnit(bool useCurrentState)
    {
        var otherUnit = Substitute.For<IUnit>();

        var exception = Should.Throw<NotSupportedException>(() =>
        {
            if (useCurrentState)
            {
                _sut.CalculateCurrentBattleValue(otherUnit);
            }
            else
            {
                _sut.CalculateBattleValue(otherUnit);
            }
        });

        exception.Message.ShouldContain("not supported for unit type");
    }

    [Fact]
    public void CalculateBattleValue_IncludesFrontAndRearArmor()
    {
        var mech = CreateMech();

        var breakdown = _sut.CalculateBattleValue(mech);

        breakdown.ArmorPoints.ShouldBe(95);
        breakdown.ArmorBattleValue.ShouldBe(237.5m);
    }

    [Fact]
    public void CalculateCurrentBattleValue_UsesCurrentFrontAndRearArmor()
    {
        var mech = CreateMech();
        mech.Parts[PartLocation.LeftArm].ApplyDamage(4, HitDirection.Front);
        mech.Parts[PartLocation.CenterTorso].ApplyDamage(3, HitDirection.Rear);

        var design = _sut.CalculateBattleValue(mech);
        var current = _sut.CalculateCurrentBattleValue(mech);

        design.ArmorPoints.ShouldBe(95);
        current.ArmorPoints.ShouldBe(88);
        current.ArmorBattleValue.ShouldBe(220m);
    }

    [Fact]
    public void CalculateBattleValue_UsesStandardStructureFactor()
    {
        var mech = CreateMech();

        var breakdown = _sut.CalculateBattleValue(mech);

        breakdown.StructurePoints.ShouldBe(33);
        breakdown.StructureBattleValue.ShouldBe(49.5m);
    }

    [Theory]
    [InlineData(EngineType.Fusion, 1.0)]
    [InlineData(EngineType.Compact, 1.0)]
    [InlineData(EngineType.ICE, 1.0)]
    [InlineData(EngineType.Light, 0.75)]
    [InlineData(EngineType.XLFusion, 0.5)]
    public void CalculateBattleValue_AppliesEngineTypeModifier(EngineType engineType, double expectedModifier)
    {
        var mech = CreateMech(
            engineType: engineType,
            withGyro: false);

        var breakdown = _sut.CalculateBattleValue(mech);

        breakdown.StructureBattleValue.ShouldBe(
            33m * 1.5m * (decimal)expectedModifier);
    }

    [Fact]
    public void CalculateBattleValue_IncludesGyroValue_WhenGyroIsPresent()
    {
        var mech = CreateMech();

        var breakdown = _sut.CalculateBattleValue(mech);

        breakdown.GyroBattleValue.ShouldBe(10m);
    }

    [Fact]
    public void CalculateBattleValue_OmitsGyroValue_WhenGyroIsAbsent()
    {
        var mech = CreateMech(withGyro: false);

        var breakdown = _sut.CalculateBattleValue(mech);

        breakdown.GyroBattleValue.ShouldBe(0m);
    }

    [Fact]
    public void CalculateCurrentBattleValue_OmitsGyroValue_WhenGyroIsDestroyed()
    {
        var mech = CreateMech();
        var gyro = mech.GetAllComponents<Gyro>().Single();
        gyro.Hit();
        gyro.Hit();

        var design = _sut.CalculateBattleValue(mech);
        var current = _sut.CalculateCurrentBattleValue(mech);

        design.GyroBattleValue.ShouldBe(10m);
        current.GyroBattleValue.ShouldBe(0m);
    }

    [Fact]
    public void CalculateBattleValue_ClampsDefensiveSubtotalToAtLeastOne()
    {
        var mech = CreateMech(armor: 1, rearArmor: 0, configure: m =>
        {
            for (var i = 0; i < 6; i++)
            {
                MountAmmoAnywhere(m, MachineGun.Definition, i);
            }
        });

        var breakdown = _sut.CalculateBattleValue(mech);

        breakdown.ExplosiveAmmoPenalty.ShouldBe(90m);
        breakdown.DefensiveSubtotal.ShouldBe(1m);
        breakdown.DefensiveBattleRating.ShouldBe(1.3m);
    }

    [Theory]
    [InlineData(PartLocation.Head)]
    [InlineData(PartLocation.CenterTorso)]
    [InlineData(PartLocation.LeftTorso)]
    [InlineData(PartLocation.RightTorso)]
    [InlineData(PartLocation.LeftArm)]
    [InlineData(PartLocation.RightArm)]
    [InlineData(PartLocation.LeftLeg)]
    [InlineData(PartLocation.RightLeg)]
    public void CalculateBattleValue_Subtracts15PerExplosiveAmmoSlot(PartLocation location)
    {
        var mech = CreateMech(configure: m =>
            Mount(m, location, new Ammo(MachineGun.Definition), 0));

        var breakdown = _sut.CalculateBattleValue(mech);

        breakdown.ExplosiveAmmoPenalty.ShouldBe(15m);
    }

    [Fact]
    public void CalculateBattleValue_CountsMultipleExplosiveAmmoSlots()
    {
        var mech = CreateMech(configure: m =>
        {
            Mount(m, PartLocation.LeftTorso, new Ammo(MachineGun.Definition), 0);
            Mount(m, PartLocation.LeftTorso, new Ammo(MachineGun.Definition), 1);
            Mount(m, PartLocation.RightTorso, new Ammo(MachineGun.Definition), 0);
        });

        var breakdown = _sut.CalculateBattleValue(mech);

        breakdown.ExplosiveAmmoPenalty.ShouldBe(45m);
    }

    [Fact]
    public void CalculateBattleValue_CountsSideTorsoAndArmAmmo_ForXLEngine()
    {
        var mech = CreateMech(
            engineType: EngineType.XLFusion,
            withGyro: false,
            configure: m =>
            {
                Mount(m, PartLocation.LeftTorso, new Ammo(MachineGun.Definition), 0);
                Mount(m, PartLocation.LeftArm, new Ammo(MachineGun.Definition), 1);
            });

        var breakdown = _sut.CalculateBattleValue(mech);

        breakdown.ExplosiveAmmoPenalty.ShouldBe(30m);
    }

    [Fact]
    public void CalculateCurrentBattleValue_IgnoresEmptyAndDestroyedAmmoPenalties()
    {
        var destroyedAmmo = new Ammo(MachineGun.Definition);
        var emptyAmmo = CreateAmmo(MachineGun.Definition, remainingShots: 0);
        var mech = CreateMech(configure: m =>
        {
            Mount(m, PartLocation.LeftTorso, destroyedAmmo, 0);
            Mount(m, PartLocation.RightTorso, emptyAmmo, 0);
        });
        destroyedAmmo.Hit();

        var design = _sut.CalculateBattleValue(mech);
        var current = _sut.CalculateCurrentBattleValue(mech);

        design.ExplosiveAmmoPenalty.ShouldBe(30m);
        current.ExplosiveAmmoPenalty.ShouldBe(0m);
    }

    [Fact]
    public void CalculateBattleValue_UsesRunMovementForTmmAndSpeedFactor()
    {
        var mech = CreateMech();

        var breakdown = _sut.CalculateBattleValue(mech);

        breakdown.TargetMovementModifier.ShouldBe(3);
        breakdown.MovementHeat.ShouldBe(2);
        breakdown.BattleValueMovementPoints.ShouldBe(8);
        breakdown.SpeedFactor.ShouldBe(1.37m);
    }

    [Fact]
    public void CalculateBattleValue_IncludesJumpingMovementInTmmHeatAndSpeedFactor()
    {
        var mech = CreateMech(configure: m => MountJumpJets(m, 8));

        var breakdown = _sut.CalculateBattleValue(mech);

        breakdown.TargetMovementModifier.ShouldBe(4);
        breakdown.MovementHeat.ShouldBe(8);
        breakdown.BattleValueMovementPoints.ShouldBe(12);
        breakdown.SpeedFactor.ShouldBe(1.89m);
        breakdown.HeatEfficiency.ShouldBe(2m);
    }

    [Fact]
    public void CalculateBattleValue_UsesMascForMaximumRunningMovement()
    {
        var mech = CreateMech(configure: m =>
            Mount(m, PartLocation.LeftTorso, new Masc(), 0));

        var design = _sut.CalculateBattleValue(mech);
        var current = _sut.CalculateCurrentBattleValue(mech);

        design.TargetMovementModifier.ShouldBe(4);
        design.BattleValueMovementPoints.ShouldBe(10);
        design.SpeedFactor.ShouldBe(1.63m);
        current.Total.ShouldBe(design.Total);
    }

    [Fact]
    public void CalculateCurrentBattleValue_ExcludesDestroyedMasc_WhileDesignKeepsIt()
    {
        Masc? masc = null;
        var mech = CreateMech(configure: m =>
        {
            masc = new Masc();
            Mount(m, PartLocation.LeftTorso, masc, 0);
        });
        masc!.Hit();

        var design = _sut.CalculateBattleValue(mech);
        var current = _sut.CalculateCurrentBattleValue(mech);

        design.BattleValueMovementPoints.ShouldBe(10);
        design.SpeedFactor.ShouldBe(1.63m);
        current.BattleValueMovementPoints.ShouldBe(8);
        current.SpeedFactor.ShouldBe(1.37m);
    }

    [Fact]
    public void CalculateBattleValue_UsesExpectedSpeedFactorAnchors()
    {
        var cases = new (int EngineRating, int JumpJets, bool WithMasc, int ExpectedMp, decimal ExpectedFactor)[]
        {
            (40, 2, false, 4, 0.88m),
            (60, 0, false, 5, 1.00m),
            (80, 0, false, 6, 1.12m),
            (100, 0, false, 8, 1.37m),
            (100, 0, true, 10, 1.63m),
            (100, 8, false, 12, 1.89m)
        };

        foreach (var testCase in cases)
        {
            var mech = CreateMech(
                engineRating: testCase.EngineRating,
                configure: m =>
                {
                    MountJumpJets(m, testCase.JumpJets);
                    if (testCase.WithMasc)
                    {
                        Mount(m, PartLocation.LeftTorso, new Masc(), 0);
                    }
                });

            var breakdown = _sut.CalculateBattleValue(mech);

            breakdown.BattleValueMovementPoints.ShouldBe(testCase.ExpectedMp);
            breakdown.SpeedFactor.ShouldBe(testCase.ExpectedFactor);
        }
    }

    [Fact]
    public void CalculateCurrentBattleValue_IgnoresHeatAndSpentMovementPoints()
    {
        var mech = CreateMech();
        var initial = _sut.CalculateCurrentBattleValue(mech);
        var start = new HexPosition(new HexCoordinates(0, 0), HexDirection.Top);
        var destination = new HexPosition(new HexCoordinates(1, 0), HexDirection.Top);
        mech.Deploy(start, null);
        mech.Move(
            new MovementPath(
                [new PathSegment(start, destination, [new HexEnterMovementCost { Value = 2 }])],
                MovementType.Run),
            null);
        mech.ApplyHeat(new HeatData
        {
            MovementHeatSources = [],
            WeaponHeatSources = [new WeaponHeatData { WeaponName = "Test", HeatPoints = 5 }],
            ExternalHeatSources = [],
            DissipationData = default
        });

        var afterHeatAndMovement = _sut.CalculateCurrentBattleValue(mech);

        mech.MovementPointsSpent.ShouldBe(2);
        mech.MovementHeatPenalty.ShouldNotBeNull();
        afterHeatAndMovement.BattleValueMovementPoints.ShouldBe(initial.BattleValueMovementPoints);
        afterHeatAndMovement.TargetMovementModifier.ShouldBe(initial.TargetMovementModifier);
        afterHeatAndMovement.SpeedFactor.ShouldBe(initial.SpeedFactor);
        afterHeatAndMovement.Total.ShouldBe(initial.Total);
    }

    [Fact]
    public void CalculateBattleValue_HalvesRearFiringTorsoWeapons()
    {
        var mech = CreateMech(configure: m =>
        {
            Mount(m, PartLocation.CenterTorso, new MediumLaser(), 10);
            Mount(m, PartLocation.LeftTorso, RearMediumLaser(), 0);
        });

        var breakdown = _sut.CalculateBattleValue(mech);

        breakdown.TotalWeaponHeat.ShouldBe(6m);
        GetWeapon(breakdown, "Medium Laser").ArcAdjustedBattleValue.ShouldBe(46m);
        GetWeapon(breakdown, "Medium Laser R").ArcAdjustedBattleValue.ShouldBe(23m);
    }

    [Fact]
    public void CalculateBattleValue_HalvesForwardWeapons_WhenRearBattleValueIsHigher()
    {
        var mech = CreateMech(configure: m =>
        {
            Mount(m, PartLocation.CenterTorso, new SmallLaser(), 10);
            Mount(m, PartLocation.LeftTorso, RearMediumLaser(), 0);
        });

        var breakdown = _sut.CalculateBattleValue(mech);

        GetWeapon(breakdown, "Small Laser").ArcAdjustedBattleValue.ShouldBe(4.5m);
        GetWeapon(breakdown, "Medium Laser R").ArcAdjustedBattleValue.ShouldBe(46m);
    }

    [Fact]
    public void CalculateBattleValue_NeverHalvesArmWeapons()
    {
        var mech = CreateMech(configure: m =>
        {
            Mount(m, PartLocation.CenterTorso, new SmallLaser(), 10);
            Mount(m, PartLocation.LeftTorso, RearMediumLaser(), 0);
            Mount(m, PartLocation.LeftArm, new MediumLaser(), 1);
        });

        var breakdown = _sut.CalculateBattleValue(mech);

        GetWeapon(breakdown, "Small Laser").ArcAdjustedBattleValue.ShouldBe(4.5m);
        GetWeapon(breakdown, "Medium Laser").ArcAdjustedBattleValue.ShouldBe(46m);
        GetWeapon(breakdown, "Medium Laser R").ArcAdjustedBattleValue.ShouldBe(46m);
    }

    [Fact]
    public void CalculateBattleValue_NeverHalvesAmmo()
    {
        var mech = CreateMech(configure: m =>
        {
            Mount(m, PartLocation.CenterTorso, new MediumLaser(), 10);
            Mount(m, PartLocation.LeftTorso, RearLrm5(), 0);
            Mount(m, PartLocation.LeftTorso, new Ammo(Lrm5.Definition), 1);
        });

        var breakdown = _sut.CalculateBattleValue(mech);

        GetWeapon(breakdown, "LRM-5 R").ArcAdjustedBattleValue.ShouldBe(22.5m);
        breakdown.AmmoBattleValue.ShouldBe(6m);
    }

    [Fact]
    public void AmmoDefinitions_HaveExpectedBattleValuePerTon()
    {
        var definitions = new (WeaponDefinition Definition, decimal ExpectedBattleValue)[]
        {
            (MachineGun.Definition, 1m),
            (Ac2.Definition, 5m),
            (Ac5.Definition, 9m),
            (Ac10.Definition, 15m),
            (Ac20.Definition, 22m),
            (Lrm5.Definition, 6m),
            (Lrm10.Definition, 11m),
            (Lrm15.Definition, 17m),
            (Lrm20.Definition, 23m),
            (Srm2.Definition, 3m),
            (Srm4.Definition, 5m),
            (Srm6.Definition, 7m)
        };

        foreach (var (definition, expectedBattleValue) in definitions)
        {
            new Ammo(definition).BattleValue.ShouldBe(expectedBattleValue);
            Ammo.CreateAmmoDefinition(definition).BattleValue.ShouldBe(expectedBattleValue);
        }
    }

    [Fact]
    public void Ammo_HalfTonMachineGun_UsesHalfBattleValueAndHalfRounds()
    {
        var ammo = CreateAmmo(MachineGun.Definition, massMultiplier: 0.5m);

        ammo.BattleValue.ShouldBe(0.5m);
        ammo.FullAmmoShots.ShouldBe(100);
        ammo.RemainingShots.ShouldBe(100);
    }

    [Fact]
    public void CalculateBattleValue_CapsExcessiveAmmoForOneWeaponModel()
    {
        var mech = CreateMech(configure: m =>
        {
            Mount(m, PartLocation.LeftTorso, new MachineGun(), 0);
            MountAmmos(m, MachineGun.Definition, 6);
        });

        var breakdown = _sut.CalculateBattleValue(mech);

        breakdown.AmmoBattleValue.ShouldBe(5m);
    }

    [Fact]
    public void CalculateBattleValue_CapsExcessiveAmmoForGroupedIdenticalWeapons()
    {
        var mech = CreateMech(configure: m =>
        {
            Mount(m, PartLocation.LeftTorso, new MachineGun(), 0);
            Mount(m, PartLocation.LeftTorso, new MachineGun(), 1);
            MountAmmos(m, MachineGun.Definition, 11);
        });

        var breakdown = _sut.CalculateBattleValue(mech);

        breakdown.AmmoBattleValue.ShouldBe(10m);
    }

    [Fact]
    public void CalculateCurrentBattleValue_ScalesAmmoByRemainingShots()
    {
        var mech = CreateMech(configure: m =>
        {
            Mount(m, PartLocation.LeftTorso, new MachineGun(), 0);
            Mount(
                m,
                PartLocation.LeftTorso,
                CreateAmmo(MachineGun.Definition, remainingShots: 100),
                1);
        });

        var design = _sut.CalculateBattleValue(mech);
        var current = _sut.CalculateCurrentBattleValue(mech);

        design.AmmoBattleValue.ShouldBe(1m);
        current.AmmoBattleValue.ShouldBe(0.5m);
    }

    [Fact]
    public void CalculateCurrentBattleValue_IgnoresEmptyAndDestroyedAmmoValue()
    {
        var destroyedAmmo = new Ammo(MachineGun.Definition);
        var emptyAmmo = CreateAmmo(MachineGun.Definition, remainingShots: 0);
        var mech = CreateMech(configure: m =>
        {
            Mount(m, PartLocation.LeftTorso, new MachineGun(), 0);
            Mount(m, PartLocation.RightTorso, destroyedAmmo, 0);
            Mount(m, PartLocation.RightTorso, emptyAmmo, 1);
        });
        destroyedAmmo.Hit();

        var design = _sut.CalculateBattleValue(mech);
        var current = _sut.CalculateCurrentBattleValue(mech);

        design.AmmoBattleValue.ShouldBe(2m);
        current.AmmoBattleValue.ShouldBe(0m);
    }

    [Fact]
    public void CalculateBattleValue_DesignHeatCapacityIgnoresDestroyedSinks_WhileCurrentUsesAvailable()
    {
        var mech = CreateMech(configure: m =>
        {
            Mount(m, PartLocation.LeftTorso, new HeatSink(), 0);
            Mount(m, PartLocation.LeftTorso, new HeatSink(), 1);
        });
        var sink = mech.GetAllComponents<HeatSink>().First();

        var beforeDamage = _sut.CalculateCurrentBattleValue(mech);
        sink.Hit();
        var designAfterDamage = _sut.CalculateBattleValue(mech);
        var currentAfterDamage = _sut.CalculateCurrentBattleValue(mech);

        beforeDamage.HeatSinkCapacity.ShouldBe(6);
        designAfterDamage.HeatSinkCapacity.ShouldBe(6);
        currentAfterDamage.HeatSinkCapacity.ShouldBe(5);
    }

    [Fact]
    public void CalculateBattleValue_UsesHotterOfRunningAndJumpingMovementHeat()
    {
        var mech = CreateMech(configure: m => MountJumpJets(m, 1));

        var breakdown = _sut.CalculateBattleValue(mech);

        breakdown.MovementHeat.ShouldBe(3);
        breakdown.HeatEfficiency.ShouldBe(7m);
    }

    [Fact]
    public void CalculateBattleValue_WeaponsStayFull_WhenTotalHeatFitsHeatEfficiency()
    {
        var mech = CreateMech(configure: m =>
        {
            Mount(m, PartLocation.LeftTorso, new MediumLaser(), 0);
            Mount(m, PartLocation.LeftTorso, new MediumLaser(), 1);
        });

        var breakdown = _sut.CalculateBattleValue(mech);

        breakdown.HeatEfficiency.ShouldBe(8m);
        breakdown.TotalWeaponHeat.ShouldBe(6m);
        breakdown.Weapons.Sum(weapon => weapon.FinalContribution).ShouldBe(92m);
    }

    [Fact]
    public void CalculateBattleValue_WeaponsStayFull_WhenTotalHeatEqualsHeatEfficiency()
    {
        var mech = CreateMech(configure: m =>
            Mount(m, PartLocation.LeftTorso, new LargeLaser(), 0));

        var breakdown = _sut.CalculateBattleValue(mech);

        breakdown.HeatEfficiency.ShouldBe(8m);
        breakdown.TotalWeaponHeat.ShouldBe(8m);
        breakdown.Weapons.Single().FinalContribution.ShouldBe(123m);
    }

    [Fact]
    public void CalculateBattleValue_HalvesWeaponsAfterThresholdCrossingWeapon()
    {
        var mech = CreateMech(configure: m =>
        {
            Mount(m, PartLocation.LeftTorso, new MediumLaser(), 0);
            Mount(m, PartLocation.LeftTorso, new MediumLaser(), 1);
            Mount(m, PartLocation.LeftTorso, new MediumLaser(), 2);
            Mount(m, PartLocation.LeftTorso, new MediumLaser(), 3);
        });

        var breakdown = _sut.CalculateBattleValue(mech);

        breakdown.TotalWeaponHeat.ShouldBe(12m);
        breakdown.Weapons.Count(weapon => weapon.FinalContribution == 46m).ShouldBe(3);
        breakdown.Weapons.Count(weapon => weapon.FinalContribution == 23m).ShouldBe(1);
    }

    [Fact]
    public void CalculateBattleValue_SortsHeatGeneratingWeaponsByDescendingBattleValue()
    {
        var mech = CreateMech(configure: m =>
        {
            Mount(m, PartLocation.LeftTorso, new LargeLaser(), 0);
            Mount(m, PartLocation.LeftTorso, new MediumLaser(), 2);
            Mount(m, PartLocation.LeftTorso, new MediumLaser(), 3);
        });

        var breakdown = _sut.CalculateBattleValue(mech);

        GetWeapon(breakdown, "Large Laser").FinalContribution.ShouldBe(123m);
        breakdown.Weapons
            .Where(weapon => weapon.Name == "Medium Laser")
            .Select(weapon => weapon.FinalContribution)
            .ShouldBe([23m, 23m]);
    }

    [Fact]
    public void CalculateBattleValue_ZeroHeatWeaponsStayFullWhenHeatEfficiencyIsExceeded()
    {
        var mech = CreateMech(configure: m =>
        {
            Mount(m, PartLocation.RightTorso, new MachineGun(), 0);
            Mount(m, PartLocation.LeftTorso, new LargeLaser(), 0);
            Mount(m, PartLocation.LeftTorso, new MediumLaser(), 2);
        });

        var breakdown = _sut.CalculateBattleValue(mech);

        GetWeapon(breakdown, "Machine Gun").FinalContribution.ShouldBe(5m);
        GetWeapon(breakdown, "Large Laser").FinalContribution.ShouldBe(123m);
        GetWeapon(breakdown, "Medium Laser").FinalContribution.ShouldBe(23m);
    }

    [Fact]
    public void CalculateBattleValue_LowerHeatWinsEqualBattleValueTies()
    {
        var lowHeatDefinition = new WeaponDefinition(
            "Low Heat",
            1,
            9,
            new WeaponRange(0, 1, 2, 3),
            WeaponType.Energy,
            50m,
            WeaponComponentType: MakaMekComponent.MediumLaser);
        var highHeatDefinition = new WeaponDefinition(
            "High Heat",
            1,
            10,
            new WeaponRange(0, 1, 2, 3),
            WeaponType.Energy,
            50m,
            WeaponComponentType: MakaMekComponent.MediumLaser);
        var mech = CreateMech(configure: m =>
        {
            Mount(m, PartLocation.LeftTorso, new TestWeapon(lowHeatDefinition), 0);
            Mount(m, PartLocation.LeftTorso, new TestWeapon(highHeatDefinition), 1);
        });

        var breakdown = _sut.CalculateBattleValue(mech);

        GetWeapon(breakdown, "Low Heat").FinalContribution.ShouldBe(50m);
        GetWeapon(breakdown, "High Heat").FinalContribution.ShouldBe(25m);
    }

    [Fact]
    public void CalculateBattleValue_ComputesRatingsAndRoundsHalfUp()
    {
        var mech = CreateMech();

        var breakdown = _sut.CalculateBattleValue(mech);

        breakdown.TonnageBattleValue.ShouldBe(20m);
        breakdown.WeaponBattleRating.ShouldBe(20m);
        breakdown.OffensiveBattleRating.ShouldBe(27.4m);
        breakdown.DefensiveBattleRating.ShouldBe(386.1m);
        breakdown.UnskilledBattleValue.ShouldBe(414);
        breakdown.Total.ShouldBe(414);
    }

    [Fact]
    public void CalculateCurrentBattleValue_ExcludesDestroyedWeapons()
    {
        var laser = new MediumLaser();
        var mech = CreateMech(configure: m =>
            Mount(m, PartLocation.LeftTorso, laser, 0));
        var designBefore = _sut.CalculateBattleValue(mech);

        laser.Hit();
        var designAfter = _sut.CalculateBattleValue(mech);
        var current = _sut.CalculateCurrentBattleValue(mech);

        designAfter.Weapons.Count.ShouldBe(1);
        current.Weapons.ShouldBeEmpty();
        designAfter.Total.ShouldBe(designBefore.Total);
        current.Total.ShouldBeLessThan(designBefore.Total);
    }

    [Fact]
    public void CalculateCurrentBattleValue_ExcludesDestroyedJumpJets()
    {
        var mech = CreateMech(configure: m => MountJumpJets(m, 3));
        var jet = mech.GetAllComponents<JumpJets>().First();

        var designBefore = _sut.CalculateBattleValue(mech);
        jet.Hit();
        var designAfter = _sut.CalculateBattleValue(mech);
        var current = _sut.CalculateCurrentBattleValue(mech);

        designAfter.BattleValueMovementPoints.ShouldBe(designBefore.BattleValueMovementPoints);
        current.BattleValueMovementPoints.ShouldBeLessThan(designBefore.BattleValueMovementPoints);
    }

    [Fact]
    public void CalculateCurrentBattleValue_ExcludesSubmergedJumpJets_WhileDesignKeepsThem()
    {
        var mech = CreateMech(configure: m =>
        {
            MountJumpJets(m, 3);
            var hex = new Hex(new HexCoordinates(1, 1));
            hex.AddTerrain(new WaterTerrain(-2));
            m.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), hex);
        });

        var design = _sut.CalculateBattleValue(mech);
        var current = _sut.CalculateCurrentBattleValue(mech);

        design.BattleValueMovementPoints.ShouldBe(10);
        current.BattleValueMovementPoints.ShouldBe(8);
    }

    [Fact]
    public void CalculateCurrentBattleValue_UsesDamageReducedWalkingMovement()
    {
        var mech = CreateMech();
        mech.Parts[PartLocation.LeftLeg].ApplyDamage(100, HitDirection.Front);

        var design = _sut.CalculateBattleValue(mech);
        var current = _sut.CalculateCurrentBattleValue(mech);

        design.BattleValueMovementPoints.ShouldBe(8);
        current.BattleValueMovementPoints.ShouldBe(2);
    }

    [Fact]
    public void CalculateCurrentBattleValue_HandlesZeroMovement_WhenBothLegsAreDestroyed()
    {
        var mech = CreateMech();
        mech.Parts[PartLocation.LeftLeg].ApplyDamage(100, HitDirection.Front);
        mech.Parts[PartLocation.RightLeg].ApplyDamage(100, HitDirection.Front);

        var design = _sut.CalculateBattleValue(mech);
        var current = _sut.CalculateCurrentBattleValue(mech);

        design.BattleValueMovementPoints.ShouldBe(8);
        current.BattleValueMovementPoints.ShouldBe(0);
        current.TargetMovementModifier.ShouldBe(0);
        current.MovementHeat.ShouldBe(0);
    }

    [Fact]
    public void CalculateCurrentBattleValue_UsesCurrentStructure()
    {
        var mech = CreateMech();
        mech.Parts[PartLocation.LeftArm].ApplyDamage(12, HitDirection.Front);

        var design = _sut.CalculateBattleValue(mech);
        var current = _sut.CalculateCurrentBattleValue(mech);

        design.StructurePoints.ShouldBe(33);
        current.StructurePoints.ShouldBe(31);
    }

    [Fact]
    public void CalculateCurrentBattleValue_WithNoPilot_UsesBaselineSkills()
    {
        var mech = CreateMech();

        var current = _sut.CalculateCurrentBattleValue(mech);

        current.PilotSkillMultiplier.ShouldBe(1m);
        current.Total.ShouldBe(current.UnskilledBattleValue);
    }

    [Theory]
    [InlineData(4, 5, 1.00)]
    [InlineData(3, 4, 1.32)]
    [InlineData(5, 6, 0.86)]
    [InlineData(2, 3, 1.68)]
    [InlineData(0, 0, 2.42)]
    [InlineData(8, 8, 0.64)]
    public void CalculateCurrentBattleValue_AppliesPilotSkillMultiplier(
        int gunnery,
        int piloting,
        double expectedMultiplier)
    {
        var mech = CreateMech();
        var pilotData = PilotData.CreateDefaultPilot("Test", "Pilot") with
        {
            Gunnery = gunnery,
            Piloting = piloting
        };
        mech.AssignPilot(new MechWarrior(pilotData));

        var design = _sut.CalculateBattleValue(mech);
        var current = _sut.CalculateCurrentBattleValue(mech);
        var expected = Math.Round(
            (decimal)expectedMultiplier,
            2,
            MidpointRounding.AwayFromZero);

        design.PilotSkillMultiplier.ShouldBe(1m);
        current.PilotSkillMultiplier.ShouldBe(expected);
        current.Total.ShouldBe((int)Math.Round(
            current.UnskilledBattleValue * expected,
            MidpointRounding.AwayFromZero));
    }

    [Theory]
    [InlineData(9, 5)]
    [InlineData(-1, 5)]
    [InlineData(4, 9)]
    [InlineData(4, -1)]
    public void CalculateCurrentBattleValue_ThrowsForInvalidPilotSkills(int gunnery, int piloting)
    {
        var mech = CreateMech();
        var pilot = Substitute.For<IPilot>();
        pilot.Gunnery.Returns(gunnery);
        pilot.Piloting.Returns(piloting);
        mech.AssignPilot(pilot);

        Should.Throw<ArgumentOutOfRangeException>(
            () => _sut.CalculateCurrentBattleValue(mech));
    }

    [Fact]
    public void CalculateCurrentBattleValue_PristineUnitWithBaselinePilot_MatchesDesignValue()
    {
        var mech = CreateMech();
        mech.AssignPilot(new MechWarrior(PilotData.CreateDefaultPilot("Test", "Pilot")));

        var design = _sut.CalculateBattleValue(mech);
        var current = _sut.CalculateCurrentBattleValue(mech);

        design.Total.ShouldBe(414);
        current.Total.ShouldBe(design.Total);
    }

    [Fact]
    public async Task CalculateBattleValue_MatchesOfficialValue_ForTdr5S()
    {
        var mech = await LoadMechAsync("TDR-5S.mmux");

        var design = _sut.CalculateBattleValue(mech);
        var current = _sut.CalculateCurrentBattleValue(mech);

        design.Total.ShouldBe(1335);
        current.Total.ShouldBe(1335);
    }

    [Fact]
    public async Task CalculateBattleValue_MatchesOfficialValue_ForAs7D()
    {
        var mech = await LoadMechAsync("AS7-D.mmux");

        var design = _sut.CalculateBattleValue(mech);
        var current = _sut.CalculateCurrentBattleValue(mech);

        design.Total.ShouldBe(1897);
        current.Total.ShouldBe(1897);
    }

    private Mech CreateMech(
        int tonnage = DefaultTonnage,
        int engineRating = DefaultEngineRating,
        EngineType engineType = EngineType.Fusion,
        bool withGyro = true,
        int armor = DefaultArmor,
        int rearArmor = DefaultRearArmor,
        Action<Mech>? configure = null)
    {
        var structure = _rulesProvider.GetStructureValues(tonnage);
        UnitPart centerTorsoPart = withGyro
            ? new CenterTorso(
                "Center Torso",
                armor,
                rearArmor,
                structure[PartLocation.CenterTorso])
            : new PlainCenterTorso(
                "Center Torso",
                armor,
                rearArmor,
                structure[PartLocation.CenterTorso]);
        var parts = new List<UnitPart>
        {
            new Head("Head", armor, structure[PartLocation.Head]),
            centerTorsoPart,
            new SideTorso(
                "Left Torso",
                PartLocation.LeftTorso,
                armor,
                rearArmor,
                structure[PartLocation.LeftTorso]),
            new SideTorso(
                "Right Torso",
                PartLocation.RightTorso,
                armor,
                rearArmor,
                structure[PartLocation.RightTorso]),
            new Arm("Left Arm", PartLocation.LeftArm, armor, structure[PartLocation.LeftArm]),
            new Arm("Right Arm", PartLocation.RightArm, armor, structure[PartLocation.RightArm]),
            new Leg("Left Leg", PartLocation.LeftLeg, armor, structure[PartLocation.LeftLeg]),
            new Leg("Right Leg", PartLocation.RightLeg, armor, structure[PartLocation.RightLeg])
        };

        var centerTorso = parts.Single(part => part.Location == PartLocation.CenterTorso);

        var engineSize = engineType switch
        {
            EngineType.Compact => 3,
            EngineType.Light => 4,
            EngineType.XLFusion => 10,
            _ => 6
        };
        var engineSlots = engineType switch
        {
            EngineType.Compact => new[] { 0, 1, 2 },
            EngineType.Light => new[] { 0, 1, 2, 7 },
            EngineType.XLFusion => Enumerable.Range(0, 10).ToArray(),
            _ => new[] { 0, 1, 2, 7, 8, 9 }
        };
        var engineData = new ComponentData
        {
            Type = MakaMekComponent.Engine,
            Assignments = [new LocationSlotAssignment(PartLocation.CenterTorso, 0, engineSize)],
            SpecificData = new EngineStateData(engineType, engineRating)
        };
        centerTorso.TryAddComponent(new Engine(engineData), engineSlots).ShouldBeTrue();

        var mech = new Mech("Test", "TST-1", tonnage, parts);
        configure?.Invoke(mech);
        return mech;
    }

    private static void Mount(
        Mech mech,
        PartLocation location,
        Component component,
        int startSlot)
    {
        var part = mech.Parts[location];
        for (var candidate = startSlot; candidate <= part.TotalSlots - component.Size; candidate++)
        {
            var slots = Enumerable.Range(candidate, component.Size).ToArray();
            if (part.TryAddComponent(component, slots))
            {
                return;
            }
        }

        throw new InvalidOperationException(
            $"Could not mount {component.Name} at {location} from slot {startSlot}");
    }

    private static MediumLaser RearMediumLaser() =>
        new(RearWeaponData(MakaMekComponent.MediumLaser));

    private static Lrm5 RearLrm5() =>
        new(RearWeaponData(MakaMekComponent.LRM5));

    private static ComponentData RearWeaponData(MakaMekComponent componentType) => new()
    {
        Type = componentType,
        Assignments = [],
        SpecificData = new WeaponStateData(MountingOptions.Rear)
    };

    private static void MountJumpJets(Mech mech, int count)
    {
        var locations = new[]
        {
            PartLocation.LeftTorso,
            PartLocation.RightTorso,
            PartLocation.LeftArm,
            PartLocation.RightArm,
            PartLocation.LeftLeg,
            PartLocation.RightLeg
        };
        var remaining = count;
        var startSlots = locations.ToDictionary(location => location, _ => 0);
        while (remaining > 0)
        {
            var mounted = false;
            foreach (var location in locations)
            {
                var part = mech.Parts[location];
                for (var slot = startSlots[location]; slot < part.TotalSlots; slot++)
                {
                    if (part.GetComponentAtSlot(slot) != null)
                    {
                        continue;
                    }

                    if (!part.TryAddComponent(new JumpJets(), [slot]))
                    {
                        continue;
                    }

                    startSlots[location] = slot + 1;
                    remaining--;
                    mounted = true;
                    break;
                }

                if (remaining == 0)
                {
                    break;
                }
            }

            mounted.ShouldBeTrue("Could not mount all jump jets");
        }
    }

    private static void MountAmmoAnywhere(
        Mech mech,
        WeaponDefinition definition,
        int index)
    {
        var locations = new[]
        {
            PartLocation.Head,
            PartLocation.CenterTorso,
            PartLocation.LeftTorso,
            PartLocation.RightTorso,
            PartLocation.LeftArm,
            PartLocation.RightArm,
            PartLocation.LeftLeg,
            PartLocation.RightLeg
        };

        var freeSlotIndex = 0;
        foreach (var location in locations)
        {
            var part = mech.Parts[location];
            for (var slot = 0; slot < part.TotalSlots; slot++)
            {
                if (part.GetComponentAtSlot(slot) != null)
                {
                    continue;
                }

                if (freeSlotIndex == index)
                {
                    part.TryAddComponent(new Ammo(definition), [slot]).ShouldBeTrue();
                    return;
                }

                freeSlotIndex++;
            }
        }

        throw new InvalidOperationException($"Could not mount ammo {index}");
    }

    private static void MountAmmos(Mech mech, WeaponDefinition definition, int count)
    {
        var remaining = count;
        foreach (var location in new[]
                 {
                     PartLocation.Head,
                     PartLocation.CenterTorso,
                     PartLocation.LeftTorso,
                     PartLocation.RightTorso,
                     PartLocation.LeftArm,
                     PartLocation.RightArm,
                     PartLocation.LeftLeg,
                     PartLocation.RightLeg
                 })
        {
            var part = mech.Parts[location];
            for (var slot = 0; slot < part.TotalSlots && remaining > 0; slot++)
            {
                if (part.GetComponentAtSlot(slot) != null)
                {
                    continue;
                }

                if (part.TryAddComponent(new Ammo(definition), [slot]))
                {
                    remaining--;
                }
            }

            if (remaining == 0)
            {
                break;
            }
        }

        remaining.ShouldBe(0);
    }

    private static Ammo CreateAmmo(
        WeaponDefinition definition,
        int? remainingShots = null,
        decimal massMultiplier = 1m)
    {
        if (remainingShots is null && massMultiplier == 1m)
        {
            return new Ammo(definition);
        }

        return new Ammo(definition, new ComponentData
        {
            Type = definition.AmmoComponentType!.Value,
            Assignments = [],
            SpecificData = new AmmoStateData(remainingShots, massMultiplier)
        });
    }

    private static WeaponBattleValueBreakdown GetWeapon(
        BattleValueBreakdown breakdown,
        string name)
    {
        return breakdown.Weapons.Single(weapon => weapon.Name == name);
    }

    private static async Task<Mech> LoadMechAsync(string fileName)
    {
        var path = FindDataFile(fileName);
        await using var stream = File.OpenRead(path);
        var package = await new MmuxUnitPackageReader().Read(stream);
        var factory = new MechFactory(
            new TotalWarfareRulesProvider(),
            new ClassicBattletechComponentProvider(),
            Substitute.For<ILocalizationService>());
        return factory.Create(package.Data);
    }

    private static string FindDataFile(string fileName)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(
                directory.FullName,
                "data",
                "units",
                "mechs",
                fileName);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException($"Could not find data file {fileName}");
    }

    private sealed class TestWeapon(WeaponDefinition definition) : Weapon(definition);

    private sealed class PlainCenterTorso(
        string name,
        int maxArmor,
        int maxRearArmor,
        int maxStructure) : Torso(
        name,
        PartLocation.CenterTorso,
        maxArmor,
        maxRearArmor,
        maxStructure)
    {
        public override IReadOnlyList<WeaponConfigurationOptions> GetWeaponsConfigurationOptions(
            HexPosition? forwardPosition = null) => [];
    }
}
