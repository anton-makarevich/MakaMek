using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Presentation.Models.Combat;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.Models.Combat;

public class WeaponAttackVisualStyleResolverTests
{
    [Theory]
    [InlineData(MakaMekComponent.SmallLaser, WeaponAttackVisualKind.Laser)]
    [InlineData(MakaMekComponent.MediumLaser, WeaponAttackVisualKind.Laser)]
    [InlineData(MakaMekComponent.LargeLaser, WeaponAttackVisualKind.Laser)]
    [InlineData(MakaMekComponent.PPC, WeaponAttackVisualKind.Laser)]
    [InlineData(MakaMekComponent.LRM10, WeaponAttackVisualKind.Missile)]
    [InlineData(MakaMekComponent.SRM6, WeaponAttackVisualKind.Missile)]
    [InlineData(MakaMekComponent.AC20, WeaponAttackVisualKind.Ballistic)]
    [InlineData(MakaMekComponent.MachineGun, WeaponAttackVisualKind.Ballistic)]
    [InlineData(MakaMekComponent.Flamer, WeaponAttackVisualKind.Flamer)]
    public void ResolveKind_MapsEveryRangedWeapon(
        MakaMekComponent component,
        WeaponAttackVisualKind expected)
    {
        WeaponAttackVisualStyleResolver.ResolveKind(component).ShouldBe(expected);
    }

    [Theory]
    [InlineData(MakaMekComponent.Hatchet)]
    [InlineData(MakaMekComponent.HeatSink)]
    [InlineData(MakaMekComponent.Engine)]
    public void ResolveKind_ReturnsNull_ForNonRangedComponents(MakaMekComponent component)
    {
        WeaponAttackVisualStyleResolver.ResolveKind(component).ShouldBeNull();
        WeaponAttackVisualStyleResolver.Resolve(component).ShouldBeNull();
    }

    [Fact]
    public void Resolve_LaserClassesHaveDistinctColoursAndDurations()
    {
        var small = WeaponAttackVisualStyleResolver.Resolve(MakaMekComponent.SmallLaser);
        var medium = WeaponAttackVisualStyleResolver.Resolve(MakaMekComponent.MediumLaser);
        var large = WeaponAttackVisualStyleResolver.Resolve(MakaMekComponent.LargeLaser);

        small.ShouldNotBeNull();
        medium.ShouldNotBeNull();
        large.ShouldNotBeNull();
        small.ColorResourceKey.ShouldNotBe(medium.ColorResourceKey);
        medium.ColorResourceKey.ShouldNotBe(large.ColorResourceKey);
        small.Duration.ShouldBeLessThan(medium.Duration);
        medium.Duration.ShouldBeLessThan(large.Duration);
    }

    [Fact]
    public void Resolve_ReducedDurationIsShorterForEveryStyle()
    {
        foreach (var component in Enum.GetValues<MakaMekComponent>())
        {
            var style = WeaponAttackVisualStyleResolver.Resolve(component);
            if (style is null) continue;

            style.ReducedDuration.ShouldBeLessThan(style.Duration);
        }
    }

    [Fact]
    public void ResolveSalvoCount_UsesMissileHits_AndCapsTheSalvo()
    {
        WeaponAttackVisualStyleResolver.ResolveSalvoCount(MakaMekComponent.LRM20, 12).ShouldBe(12);
        WeaponAttackVisualStyleResolver.ResolveSalvoCount(MakaMekComponent.LRM20, 0).ShouldBe(1);
        WeaponAttackVisualStyleResolver.ResolveSalvoCount(MakaMekComponent.LRM20, 99).ShouldBe(20);
        WeaponAttackVisualStyleResolver.ResolveSalvoCount(MakaMekComponent.MediumLaser, 12).ShouldBe(1);
    }
}
