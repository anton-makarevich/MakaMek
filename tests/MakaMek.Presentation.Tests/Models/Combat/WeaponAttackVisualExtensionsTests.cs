using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Presentation.Models.Combat;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.Models.Combat;

public class WeaponAttackVisualExtensionsTests
{
    [Theory]
    [InlineData(MakaMekComponent.SmallLaser)]
    [InlineData(MakaMekComponent.MediumLaser)]
    [InlineData(MakaMekComponent.LargeLaser)]
    [InlineData(MakaMekComponent.PPC)]
    public void ResolveLaserProfile_UsesTheStyleThickness(MakaMekComponent component)
    {
        var style = component.Resolve();
        style.ShouldNotBeNull();

        var profile = Visual(component, style.Thickness).ResolveLaserProfile();

        profile.ShouldNotBeNull();
        profile.GlowThickness.ShouldBeGreaterThanOrEqualTo(style.Thickness);
        profile.HaloThickness.ShouldBeGreaterThan(profile.GlowThickness);
        profile.CoreThickness.ShouldBeLessThan(profile.GlowThickness);
        profile.ImpactRadius.ShouldBeGreaterThan(profile.MuzzleRadius);
    }

    [Fact]
    public void ResolveLaserProfile_KeepsTheLaserClassesVisuallyDistinct()
    {
        var small = Visual(MakaMekComponent.SmallLaser, 2).ResolveLaserProfile();
        var medium = Visual(MakaMekComponent.MediumLaser, 3).ResolveLaserProfile();
        var large = Visual(MakaMekComponent.LargeLaser, 5).ResolveLaserProfile();

        small.ShouldNotBeNull();
        medium.ShouldNotBeNull();
        large.ShouldNotBeNull();
        small.GlowThickness.ShouldBeLessThan(medium.GlowThickness);
        medium.GlowThickness.ShouldBeLessThan(large.GlowThickness);
        small.ImpactRadius.ShouldBeLessThan(medium.ImpactRadius);
        medium.ImpactRadius.ShouldBeLessThan(large.ImpactRadius);
    }

    [Fact]
    public void ResolveLaserProfile_ReturnsNull_ForOtherFamilies()
    {
        Visual(MakaMekComponent.LRM10, 3, WeaponAttackVisualKind.Missile)
            .ResolveLaserProfile().ShouldBeNull();
        Visual(MakaMekComponent.AC20, 2.5, WeaponAttackVisualKind.Ballistic)
            .ResolveLaserProfile().ShouldBeNull();
        Visual(MakaMekComponent.Flamer, 6, WeaponAttackVisualKind.Flamer)
            .ResolveLaserProfile().ShouldBeNull();
    }

    [Fact]
    public void ResolveLaserProfile_HasABoundedFlicker()
    {
        var profile = Visual(MakaMekComponent.MediumLaser, 3).ResolveLaserProfile();

        profile.ShouldNotBeNull();
        profile.FlickerDepth.ShouldBeInRange(0.1, 0.5);
        profile.FlickerDuration.ShouldBeGreaterThan(TimeSpan.Zero);
    }

    [Fact]
    public void ResolveBallisticProfile_ReturnsNull_ForOtherFamilies()
    {
        Visual(MakaMekComponent.MediumLaser, 3)
            .ResolveBallisticProfile().ShouldBeNull();
        Visual(MakaMekComponent.LRM10, 3, WeaponAttackVisualKind.Missile)
            .ResolveBallisticProfile().ShouldBeNull();
        Visual(MakaMekComponent.Flamer, 6, WeaponAttackVisualKind.Flamer)
            .ResolveBallisticProfile().ShouldBeNull();
    }

    [Theory]
    [InlineData(MakaMekComponent.AC2)]
    [InlineData(MakaMekComponent.AC5)]
    [InlineData(MakaMekComponent.AC10)]
    [InlineData(MakaMekComponent.AC20)]
    public void ResolveBallisticProfile_ShowsOneRoundForAutocannons(MakaMekComponent component)
    {
        var style = component.Resolve();
        style.ShouldNotBeNull();

        var profile = BallisticVisual(component, style.Thickness, distance: 400)
            .ResolveBallisticProfile();

        profile.ShouldNotBeNull();
        profile.RoundCount.ShouldBe(1);
        profile.RoundInterval.ShouldBe(TimeSpan.Zero);
        profile.SpreadRadius.ShouldBe(0);
    }

    [Fact]
    public void ResolveBallisticProfile_ShowsAFastBurstForMachineGun()
    {
        var style = MakaMekComponent.MachineGun.Resolve();
        style.ShouldNotBeNull();

        var profile = BallisticVisual(MakaMekComponent.MachineGun, style.Thickness, distance: 400)
            .ResolveBallisticProfile();

        profile.ShouldNotBeNull();
        profile.RoundCount.ShouldBeInRange(3, 5);
        profile.RoundInterval.ShouldBeGreaterThan(TimeSpan.Zero);
        profile.SpreadRadius.ShouldBeGreaterThan(0);
        profile.TracerLength.ShouldBeGreaterThan(profile.TracerWidth);
        profile.MuzzleRadius.ShouldBeGreaterThan(profile.HeadRadius);
    }

    [Fact]
    public void ResolveBallisticProfile_FlightTimeGrowsWithDistance()
    {
        var shortShot = BallisticVisual(MakaMekComponent.AC20, 2.5, distance: 80)
            .ResolveBallisticProfile();
        var longShot = BallisticVisual(MakaMekComponent.AC20, 2.5, distance: 1500)
            .ResolveBallisticProfile();

        shortShot.ShouldNotBeNull();
        longShot.ShouldNotBeNull();
        shortShot.FlightDuration.ShouldBeLessThan(longShot.FlightDuration);
    }

    [Fact]
    public void ResolveBallisticProfile_StaysWithinThePublishedDuration()
    {
        foreach (var component in Enum.GetValues<MakaMekComponent>())
        {
            var style = component.Resolve();
            if (style is not { Kind: WeaponAttackVisualKind.Ballistic }) continue;

            foreach (var distance in new[] { 0d, 1d, 250d, 1000d, 5000d })
            {
                foreach (var reducedMotion in new[] { false, true })
                {
                    var visual = BallisticVisual(
                        component, style.Thickness, distance, reducedMotion: reducedMotion);
                    var profile = visual.ResolveBallisticProfile();

                    profile.ShouldNotBeNull();
                    profile.TotalDuration.TotalMilliseconds
                        .ShouldBeLessThanOrEqualTo(visual.Duration.TotalMilliseconds + 0.001);
                }
            }
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(20)]
    [InlineData(50)]
    [InlineData(100)]
    public void ResolveBallisticProfile_FitsSyntheticShortDurations(double durationMilliseconds)
    {
        var duration = TimeSpan.FromMilliseconds(durationMilliseconds);
        foreach (var component in Enum.GetValues<MakaMekComponent>())
        {
            var style = component.Resolve();
            if (style is not { Kind: WeaponAttackVisualKind.Ballistic }) continue;

            foreach (var reducedMotion in new[] { false, true })
            {
                var profile = BallisticVisual(
                        component, style.Thickness, distance: 500,
                        reducedMotion: reducedMotion, duration: duration)
                    .ResolveBallisticProfile();

                profile.ShouldNotBeNull();
                profile.TotalDuration.TotalMilliseconds
                    .ShouldBeLessThanOrEqualTo(durationMilliseconds + 0.001);
            }
        }
    }

    [Fact]
    public void ResolveBallisticProfile_MachineGunResolvesFasterThanAC20AtLongRange()
    {
        var machineGun = BallisticVisual(MakaMekComponent.MachineGun, 1.5, distance: 3000)
            .ResolveBallisticProfile();
        var autocannon = BallisticVisual(MakaMekComponent.AC20, 2.5, distance: 3000)
            .ResolveBallisticProfile();

        machineGun.ShouldNotBeNull();
        autocannon.ShouldNotBeNull();
        machineGun.FlightDuration.ShouldBeLessThan(autocannon.FlightDuration);
        machineGun.TotalDuration.ShouldBeLessThan(autocannon.TotalDuration);
    }

    [Fact]
    public void ResolveBallisticProfile_ReducedMotionCollapsesTheBurst()
    {
        var profile = BallisticVisual(
                MakaMekComponent.MachineGun, 1.5, distance: 400, reducedMotion: true)
            .ResolveBallisticProfile();

        profile.ShouldNotBeNull();
        profile.RoundCount.ShouldBe(1);
        profile.RoundInterval.ShouldBe(TimeSpan.Zero);
        profile.SpreadRadius.ShouldBe(0);
    }

    [Fact]
    public void ResolveBallisticProfile_UsesAHitOrMissImpactSize()
    {
        var hit = BallisticVisual(MakaMekComponent.AC10, 2.5, distance: 400)
            .ResolveBallisticProfile();
        var miss = BallisticVisual(MakaMekComponent.AC10, 2.5, distance: 400, isHit: false)
            .ResolveBallisticProfile();

        hit.ShouldNotBeNull();
        miss.ShouldNotBeNull();
        hit.ImpactRadius.ShouldBeGreaterThan(miss.ImpactRadius);
    }

    private static WeaponAttackVisual BallisticVisual(
        MakaMekComponent component,
        double thickness,
        double distance,
        bool isHit = true,
        bool reducedMotion = false,
        TimeSpan? duration = null)
    {
        var style = component.Resolve();
        // Mirrors WeaponAttackVisualFactory: reduced motion shortens Duration and drops the phase
        // hold, so the duration budget asserted in these tests is the production one.
        var playback = duration ?? (reducedMotion
            ? style?.ReducedDuration ?? TimeSpan.FromMilliseconds(100)
            : style?.Duration ?? TimeSpan.FromMilliseconds(240));
        return new WeaponAttackVisual(
            Guid.NewGuid(),
            Guid.NewGuid(),
            component,
            WeaponAttackVisualKind.Ballistic,
            "AttackerTint",
            new WeaponAttackPoint(0, 0),
            new WeaponAttackPoint(distance, 0),
            isHit,
            1,
            style?.ColorResourceKey ?? "WeaponAttackBallisticBrush",
            thickness,
            playback,
            reducedMotion ? TimeSpan.Zero : playback,
            reducedMotion);
    }

    private static WeaponAttackVisual Visual(
        MakaMekComponent component,
        double thickness,
        WeaponAttackVisualKind kind = WeaponAttackVisualKind.Laser) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            component,
            kind,
            "AttackerTint",
            new WeaponAttackPoint(0, 0),
            new WeaponAttackPoint(100, 100),
            true,
            1,
            "WeaponAttackLaserMediumBrush",
            thickness,
            TimeSpan.FromMilliseconds(220),
            TimeSpan.FromMilliseconds(220),
            false);
}
