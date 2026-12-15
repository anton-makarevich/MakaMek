using NSubstitute;
using Sanet.MakaMek.Core.Data.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Models.Units;
using Shouldly;

namespace Sanet.MakaMek.Core.Tests.Models.Game.Mechanics.BattleValue;

public class BattleValueCalculatorTests
{
    private readonly IUnit _unit = Substitute.For<IUnit>();

    [Fact]
    public void CalculateBattleValue_DispatchesToSupportingCalculator()
    {
        var expected = CreateBreakdown(100);
        var calculator = new StubUnitBattleValueCalculator(true, expected);
        var sut = new BattleValueCalculator([calculator]);

        var result = sut.CalculateBattleValue(_unit);

        result.ShouldBe(expected);
        calculator.BattleValueCalls.ShouldBe(1);
    }

    [Fact]
    public void CalculateCurrentBattleValue_DispatchesToSupportingCalculator()
    {
        var expected = CreateBreakdown(150);
        var calculator = new StubUnitBattleValueCalculator(true, expected);
        var sut = new BattleValueCalculator([calculator]);

        var result = sut.CalculateCurrentBattleValue(_unit);

        result.ShouldBe(expected);
        calculator.CurrentBattleValueCalls.ShouldBe(1);
    }

    [Fact]
    public void CalculateBattleValue_IgnoresNonSupportingCalculators()
    {
        var expected = CreateBreakdown(200);
        var nonSupporting = new StubUnitBattleValueCalculator(false, CreateBreakdown(1));
        var supporting = new StubUnitBattleValueCalculator(true, expected);
        var sut = new BattleValueCalculator([nonSupporting, supporting]);

        var result = sut.CalculateBattleValue(_unit);

        result.ShouldBe(expected);
        nonSupporting.BattleValueCalls.ShouldBe(0);
    }

    [Fact]
    public void CalculateBattleValue_ThrowsNotSupportedException_WhenNoCalculatorSupportsUnit()
    {
        var sut = new BattleValueCalculator([
            new StubUnitBattleValueCalculator(false, CreateBreakdown(1))
        ]);

        Should.Throw<NotSupportedException>(() => sut.CalculateBattleValue(_unit));
    }

    [Fact]
    public void CalculateCurrentBattleValue_ThrowsNotSupportedException_WhenNoCalculatorSupportsUnit()
    {
        var sut = new BattleValueCalculator([]);

        Should.Throw<NotSupportedException>(() => sut.CalculateCurrentBattleValue(_unit));
    }

    [Fact]
    public void CalculateBattleValue_ThrowsInvalidOperationException_WhenMultipleCalculatorsSupportUnit()
    {
        var sut = new BattleValueCalculator([
            new StubUnitBattleValueCalculator(true, CreateBreakdown(1)),
            new StubUnitBattleValueCalculator(true, CreateBreakdown(2))
        ]);

        Should.Throw<InvalidOperationException>(() => sut.CalculateBattleValue(_unit));
    }

    [Fact]
    public void CalculateCurrentBattleValue_ThrowsInvalidOperationException_WhenMultipleCalculatorsSupportUnit()
    {
        var sut = new BattleValueCalculator([
            new StubUnitBattleValueCalculator(true, CreateBreakdown(1)),
            new StubUnitBattleValueCalculator(true, CreateBreakdown(2))
        ]);

        Should.Throw<InvalidOperationException>(() => sut.CalculateCurrentBattleValue(_unit));
    }

    private sealed class StubUnitBattleValueCalculator(
        bool canCalculate,
        BattleValueBreakdown result) : IUnitBattleValueCalculator
    {
        public int BattleValueCalls { get; private set; }
        public int CurrentBattleValueCalls { get; private set; }

        public bool CanCalculate(IUnit unit) => canCalculate;

        public BattleValueBreakdown CalculateBattleValue(IUnit unit)
        {
            BattleValueCalls++;
            return result;
        }

        public BattleValueBreakdown CalculateCurrentBattleValue(IUnit unit)
        {
            CurrentBattleValueCalls++;
            return result;
        }
    }

    private static BattleValueBreakdown CreateBreakdown(int total) => new()
    {
        ArmorPoints = 0,
        StructurePoints = 0,
        ArmorBattleValue = 0,
        StructureBattleValue = 0,
        GyroBattleValue = 0,
        DefensiveEquipmentBattleValue = 0,
        ExplosiveAmmoPenalty = 0,
        DefensiveSubtotal = 0,
        TargetMovementModifier = 0,
        DefensiveFactor = 1,
        DefensiveBattleRating = 0,
        HeatSinkCapacity = 0,
        MovementHeat = 0,
        HeatEfficiency = 0,
        TotalWeaponHeat = 0,
        Weapons = [],
        AmmoBattleValue = 0,
        EquipmentBattleValue = 0,
        TonnageBattleValue = 0,
        WeaponBattleRating = 0,
        BattleValueMovementPoints = 0,
        SpeedFactor = 1,
        OffensiveBattleRating = 0,
        PilotSkillMultiplier = 1,
        UnskilledBattleValue = total,
        Total = total
    };
}
