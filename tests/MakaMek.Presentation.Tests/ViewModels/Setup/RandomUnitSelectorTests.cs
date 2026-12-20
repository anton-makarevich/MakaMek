using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Presentation.ViewModels.Setup;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels.Setup;

public class RandomUnitSelectorTests
{
    [Fact]
    public void SelectUnits_UsesRandomPicksUntilTheMostExpensiveDesignNoLongerFits()
    {
        var catalogue = Units(("Light", 40), ("Heavy", 60));
        var nextIndex = new Queue<int>([0, 1]);
        var sut = CreateSelector(_ => nextIndex.Dequeue());

        var selected = sut.SelectUnits(catalogue, BattleValues(catalogue), 100);

        selected.Select(s => s.Unit.Model).ShouldBe(["Light", "Heavy"]);
        nextIndex.ShouldBeEmpty("the loop stops as soon as the remaining budget cannot afford 60 BV");
    }

    [Fact]
    public void SelectUnits_AllowsPickingADesignWorthExactlyTheRemainingBudget()
    {
        var catalogue = Units(("Heavy", 60), ("Light", 30));
        var sut = CreateSelector(_ => 1);

        var selected = sut.SelectUnits(catalogue, BattleValues(catalogue), 60);

        selected.Select(s => s.Unit.Model).ShouldBe(["Light", "Light"]);
        selected.Sum(s => s.BattleValue).ShouldBe(60);
    }

    [Fact]
    public void SelectUnits_FinishesWithTheHighestAffordableDesignAndStops()
    {
        var catalogue = Units(("TooExpensive", 60), ("BestFit", 30), ("Cheap", 20));
        var sut = CreateSelector(_ => throw new InvalidOperationException("no random pick is needed"));

        var selected = sut.SelectUnits(catalogue, BattleValues(catalogue), 50);

        selected.Select(s => s.Unit.Model).ShouldBe(["BestFit"]);
    }

    [Fact]
    public void SelectUnits_BreaksFinalFitTiesByCatalogueOrder()
    {
        var catalogue = Units(("First", 30), ("Second", 30), ("TooExpensive", 50));
        var sut = CreateSelector(_ => throw new InvalidOperationException("no random pick is needed"));

        var selected = sut.SelectUnits(catalogue, BattleValues(catalogue), 40);

        selected.Select(s => s.Unit.Model).ShouldBe(["First"]);
    }

    [Fact]
    public void SelectUnits_RepeatsADesignWithAFreshIdForEveryInstance()
    {
        var catalogue = Units(("Repeated", 60));
        var originalId = catalogue[0].Id;
        var sut = CreateSelector(_ => 0);

        var selected = sut.SelectUnits(catalogue, BattleValues(catalogue), 120);

        selected.Count.ShouldBe(2);
        selected.Select(s => s.Unit.Model).ShouldAllBe(model => model == "Repeated");
        selected.Select(s => s.Unit.Id).Distinct().Count().ShouldBe(2);
        selected.ShouldAllBe(s => s.Unit.Id != originalId);
        selected.ShouldAllBe(s => s.BattleValue == 60);
    }

    [Fact]
    public void SelectUnits_WithEmptyCatalogue_ReturnsNothing()
    {
        var sut = CreateSelector(_ => 0);

        sut.SelectUnits([], _ => 10, 1000).ShouldBeEmpty();
    }

    [Fact]
    public void SelectUnits_WhenNoDesignFitsTheBudget_ReturnsNothing()
    {
        var catalogue = Units(("Heavy", 60), ("Medium", 50));
        var sut = CreateSelector(_ => 0);

        sut.SelectUnits(catalogue, BattleValues(catalogue), 40).ShouldBeEmpty();
    }

    [Fact]
    public void SelectUnits_IgnoresNonpositiveBattleValues()
    {
        var catalogue = Units(("Zero", 0), ("Negative", -10), ("Positive", 20));
        var sut = CreateSelector(_ => 0);

        var selected = sut.SelectUnits(catalogue, BattleValues(catalogue), 25);

        selected.Select(s => s.Unit.Model).ShouldBe(["Positive"]);
    }

    [Fact]
    public void SelectUnits_CalculatesEachDesignBattleValueOnce()
    {
        var catalogue = Units(("A", 20), ("B", 30));
        var calls = new List<string>();
        int Calculate(UnitData unit)
        {
            calls.Add(unit.Model);
            return BattleValues(catalogue)(unit);
        }
        var sut = CreateSelector(_ => 1);

        sut.SelectUnits(catalogue, Calculate, 5);

        calls.ShouldBe(["A", "B"]);
    }

    private static RandomUnitSelector CreateSelector(Func<int, int> nextIndex) => new(nextIndex);

    private static IReadOnlyList<UnitData> Units(params (string Model, int BattleValue)[] designs)
    {
        return designs
            .Select(design => MechFactoryTests.CreateDummyMechData() with
            {
                Id = Guid.NewGuid(),
                Chassis = design.Model,
                Model = design.Model,
                Mass = design.BattleValue
            })
            .ToList();
    }

    private static Func<UnitData, int> BattleValues(IReadOnlyList<UnitData> catalogue) =>
        unit => unit.Mass;
}
