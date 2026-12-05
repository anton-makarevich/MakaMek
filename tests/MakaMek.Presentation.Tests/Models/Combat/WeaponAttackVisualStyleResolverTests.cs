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
    [InlineData(MakaMekComponent.PPC, WeaponAttackVisualKind.Ppc)]
    [InlineData(MakaMekComponent.LRM10, WeaponAttackVisualKind.Missile)]
    [InlineData(MakaMekComponent.SRM6, WeaponAttackVisualKind.Missile)]
    [InlineData(MakaMekComponent.AC20, WeaponAttackVisualKind.Ballistic)]
    [InlineData(MakaMekComponent.MachineGun, WeaponAttackVisualKind.Ballistic)]
    [InlineData(MakaMekComponent.Flamer, WeaponAttackVisualKind.Flamer)]
    public void ResolveKind_MapsEveryRangedWeapon(
        MakaMekComponent component,
        WeaponAttackVisualKind expected)
    {
        component.ResolveKind().ShouldBe(expected);
    }

    [Theory]
    [InlineData(MakaMekComponent.Hatchet)]
    [InlineData(MakaMekComponent.HeatSink)]
    [InlineData(MakaMekComponent.Engine)]
    public void ResolveKind_ReturnsNull_ForNonRangedComponents(MakaMekComponent component)
    {
        component.ResolveKind().ShouldBeNull();
        component.Resolve().ShouldBeNull();
    }

    [Fact]
    public void Resolve_LaserClassesHaveDistinctColoursAndDurations()
    {
        var small = MakaMekComponent.SmallLaser.Resolve();
        var medium = MakaMekComponent.MediumLaser.Resolve();
        var large = MakaMekComponent.LargeLaser.Resolve();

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
            var style = component.Resolve();
            if (style is null) continue;

            style.ReducedDuration.ShouldBeLessThan(style.Duration);
        }
    }

    [Fact]
    public void Resolve_BallisticStylesCarryTheirFlightTokens()
    {
        foreach (var component in Enum.GetValues<MakaMekComponent>())
        {
            var style = component.Resolve();
            if (style is not { Kind: WeaponAttackVisualKind.Ballistic }) continue;

            style.BallisticSpeed.ShouldBeGreaterThan(0);
            style.BallisticMinFlight.ShouldBeGreaterThan(0);
        }

        MakaMekComponent.MachineGun.Resolve()!.IsBurst.ShouldBeTrue();
        MakaMekComponent.AC20.Resolve()!.IsBurst.ShouldBeFalse();
    }

    [Fact]
    public void Resolve_BallisticStylesShareAOneSecondCap()
    {
        foreach (var component in Enum.GetValues<MakaMekComponent>())
        {
            var style = component.Resolve();
            if (style is not { Kind: WeaponAttackVisualKind.Ballistic }) continue;

            style.Duration.ShouldBe(TimeSpan.FromSeconds(1),
                "ballistic playback is distance-derived; the duration is only a shared cap");
        }
    }

    [Fact]
    public void Resolve_SmallerAutocannonsFireFasterRounds()
    {
        var machineGun = MakaMekComponent.MachineGun.Resolve()!;
        var ac2 = MakaMekComponent.AC2.Resolve()!;
        var ac5 = MakaMekComponent.AC5.Resolve()!;
        var ac10 = MakaMekComponent.AC10.Resolve()!;
        var ac20 = MakaMekComponent.AC20.Resolve()!;

        machineGun.BallisticSpeed.ShouldBeGreaterThan(ac2.BallisticSpeed);
        ac2.BallisticSpeed.ShouldBeGreaterThan(ac5.BallisticSpeed);
        ac5.BallisticSpeed.ShouldBeGreaterThan(ac10.BallisticSpeed);
        ac10.BallisticSpeed.ShouldBeGreaterThan(ac20.BallisticSpeed);
    }

    [Fact]
    public void ResolveSalvoCount_UsesMissileHits_AndCapsTheSalvo()
    {
        MakaMekComponent.LRM20.ResolveSalvoCount(12).ShouldBe(12);
        MakaMekComponent.LRM20.ResolveSalvoCount(0).ShouldBe(1);
        MakaMekComponent.LRM20.ResolveSalvoCount(99).ShouldBe(20);
        MakaMekComponent.MediumLaser.ResolveSalvoCount(12).ShouldBe(1);
    }

    [Fact]
    public void Resolve_MissileStylesCarryTheirFlightTokens()
    {
        foreach (var component in Enum.GetValues<MakaMekComponent>())
        {
            var style = component.Resolve();
            if (style is not { Kind: WeaponAttackVisualKind.Missile }) continue;

            style.MissileSpeed.ShouldBeGreaterThan(0);
            style.MissileMinFlight.ShouldBeGreaterThan(0);
        }

        MakaMekComponent.LRM20.Resolve()!.MissileSpeed
            .ShouldBeLessThan(MakaMekComponent.SRM6.Resolve()!.MissileSpeed,
                "an LRM arcs and is slower than the flatter SRM");
    }
}
