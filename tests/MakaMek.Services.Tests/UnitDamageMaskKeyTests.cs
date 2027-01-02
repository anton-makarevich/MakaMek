using Shouldly;

namespace Sanet.MakaMek.Services.Tests;

public class UnitDamageMaskKeyTests
{
    [Fact]
    public void EmptyKey_IsEmpty_AndEqualsDefault()
    {
        var key = new UnitDamageMaskKey([], new Dictionary<int, double>());

        key.IsEmpty.ShouldBeTrue();
        key.ShouldBe(default);
        key.GetHashCode().ShouldBe(default(UnitDamageMaskKey).GetHashCode());
    }

    [Fact]
    public void Key_IgnoresCollectionOrdering()
    {
        var first = new UnitDamageMaskKey(
            [10, 20],
            new Dictionary<int, double> { [34] = 0.25, [51] = 0.5 });
        var second = new UnitDamageMaskKey(
            [20, 10],
            new Dictionary<int, double> { [51] = 0.5, [34] = 0.25 });

        first.ShouldBe(second);
        first.GetHashCode().ShouldBe(second.GetHashCode());
    }

    [Fact]
    public void Key_DistinguishesBlackenedFromDamage_AndDifferentIntensities()
    {
        var blackened = new UnitDamageMaskKey([34], new Dictionary<int, double>());
        var damaged = new UnitDamageMaskKey([], new Dictionary<int, double> { [34] = 1.0 });
        var light = new UnitDamageMaskKey([], new Dictionary<int, double> { [34] = 0.25 });
        var heavy = new UnitDamageMaskKey([], new Dictionary<int, double> { [34] = 0.75 });

        blackened.ShouldNotBe(damaged);
        light.ShouldNotBe(heavy);
    }

    [Fact]
    public void Key_SupportsMoreThanEightParts()
    {
        var blackened = Enumerable.Range(1, 12).ToArray();
        var damage = Enumerable.Range(20, 12).ToDictionary(id => id, id => id / 40d);

        var first = new UnitDamageMaskKey(blackened, damage);
        var second = new UnitDamageMaskKey(blackened.Reverse().ToArray(), damage);

        first.IsEmpty.ShouldBeFalse();
        first.ShouldBe(second);
        first.GetHashCode().ShouldBe(second.GetHashCode());
    }
}
