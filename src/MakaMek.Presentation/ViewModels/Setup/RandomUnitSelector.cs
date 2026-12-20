using Sanet.MakaMek.Core.Data.Units;

namespace Sanet.MakaMek.Presentation.ViewModels.Setup;

/// <summary>
/// Fills the remaining design-BV budget with randomly chosen catalogue entries. Every generated
/// instance receives its own id, so a design may be repeated without sharing unit identity.
/// </summary>
public sealed class RandomUnitSelector
{
    private readonly Func<int, int> _nextIndex;

    public RandomUnitSelector() : this(count => Random.Shared.Next(count))
    {
    }

    internal RandomUnitSelector(Func<int, int> nextIndex)
    {
        _nextIndex = nextIndex;
    }

    /// <summary>
    /// Chooses units while the remaining budget can afford the most expensive design, then finishes
    /// with the highest-BV design that still fits. Nonpositive design BVs are ignored.
    /// </summary>
    public IReadOnlyList<UnitData> SelectUnits(
        IReadOnlyList<UnitData> catalogue,
        Func<UnitData, int> calculateBattleValue,
        int remainingBattleValue)
    {
        var candidates = new List<(UnitData Unit, int BattleValue)>();
        foreach (var unit in catalogue)
        {
            var battleValue = calculateBattleValue(unit);
            if (battleValue > 0)
            {
                candidates.Add((unit, battleValue));
            }
        }

        if (candidates.Count == 0) return [];

        var maxBattleValue = candidates.Max(candidate => candidate.BattleValue);
        var selected = new List<UnitData>();
        var remaining = remainingBattleValue;

        while (remaining >= maxBattleValue)
        {
            var candidate = candidates[_nextIndex(candidates.Count)];
            selected.Add(candidate.Unit with { Id = Guid.NewGuid() });
            remaining -= candidate.BattleValue;
        }

        var bestFit = candidates
            .Where(candidate => candidate.BattleValue <= remaining)
            .OrderByDescending(candidate => candidate.BattleValue)
            .Select(candidate => (UnitData?)candidate.Unit)
            .FirstOrDefault();
        if (bestFit.HasValue)
        {
            selected.Add(bestFit.Value with { Id = Guid.NewGuid() });
        }

        return selected;
    }
}
