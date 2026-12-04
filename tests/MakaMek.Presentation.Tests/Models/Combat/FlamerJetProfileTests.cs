using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Presentation.Models.Combat;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.Models.Combat;

public class FlamerJetProfileTests
{
    private const double FlamerDuration = 600;

    [Fact]
    public void ResolveFlamerProfile_ReturnsNullForOtherFamilies()
    {
        Visual(MakaMekComponent.MediumLaser, WeaponAttackVisualKind.Laser)
            .ResolveFlamerProfile().ShouldBeNull();
        Visual(MakaMekComponent.AC20, WeaponAttackVisualKind.Ballistic)
            .ResolveFlamerProfile().ShouldBeNull();
        Visual(MakaMekComponent.LRM10, WeaponAttackVisualKind.Missile)
            .ResolveFlamerProfile().ShouldBeNull();
    }

    [Fact]
    public void ResolveFlamerProfile_PointsTheJetAtTheImpact()
    {
        AngleOf(300, 0).ShouldBe(0, 0.001);
        AngleOf(0, 300).ShouldBe(90, 0.001);
        AngleOf(-300, 0).ShouldBe(180, 0.001);
        AngleOf(0, -300).ShouldBe(-90, 0.001);
    }

    [Fact]
    public void ResolveFlamerProfile_IsASustainedCone()
    {
        var profile = Visual(MakaMekComponent.Flamer, distance: 300).ResolveFlamerProfile();

        profile.ShouldNotBeNull();
        profile.EmissionDuration.TotalMilliseconds.ShouldBe(FlamerDuration);
        profile.Spread.ShouldBeInRange(10, 20);
        profile.Fire.Rate.ShouldBeGreaterThan(0);
        profile.Smoke.Rate.ShouldBeGreaterThan(0);
        profile.Fire.SpeedMax.ShouldBeGreaterThan(0);
        profile.Fire.LifetimeMax.ShouldBeGreaterThan(profile.Fire.LifetimeMin);
        profile.Smoke.LifetimeMax.ShouldBeGreaterThan(profile.Fire.LifetimeMax,
            "the smoke lingers after the fire has burned out");
        profile.Fire.Drag.ShouldBeGreaterThan(1,
            "drag is an exponential decay per second, so the jet slows within its short life");
        profile.Smoke.Drag.ShouldBeGreaterThan(1);
        profile.Fire.Gravity.ShouldBeLessThan(0, "flames rise slightly");
        profile.Smoke.Gravity.ShouldBeLessThan(0);
    }

    [Fact]
    public void ResolveFlamerProfile_KeepsTheSmokeSlowerAndLargerThanTheFire()
    {
        var profile = Visual(MakaMekComponent.Flamer, distance: 300).ResolveFlamerProfile();

        profile.ShouldNotBeNull();
        profile.Smoke.SpeedMax.ShouldBeLessThan(profile.Fire.SpeedMax);
        profile.Smoke.SizeTo.ShouldBeGreaterThan(profile.Fire.SizeTo);
    }

    [Fact]
    public void ResolveFlamerProfile_StaysWithinTheMobileParticleBudget()
    {
        var profile = Visual(MakaMekComponent.Flamer, distance: 300).ResolveFlamerProfile();

        profile.ShouldNotBeNull();
        profile.Fire.MaxParticles.ShouldBeLessThanOrEqualTo(150);
        profile.Smoke.MaxParticles.ShouldBeLessThanOrEqualTo(80);
        ((double)profile.Fire.MaxParticles).ShouldBeGreaterThanOrEqualTo(
            profile.Fire.Rate * profile.EmissionDuration.TotalSeconds,
            "the rate must fit inside the fire cap over the emission window");
        ((double)profile.Smoke.MaxParticles).ShouldBeGreaterThanOrEqualTo(
            profile.Smoke.Rate * profile.EmissionDuration.TotalSeconds,
            "the rate must fit inside the smoke cap over the emission window");
    }

    [Fact]
    public void ResolveFlamerProfile_FadesPastTheEmissionWindow()
    {
        var profile = Visual(MakaMekComponent.Flamer, distance: 300).ResolveFlamerProfile();

        profile.ShouldNotBeNull();
        profile.TotalDuration.ShouldBeGreaterThan(profile.EmissionDuration,
            "the smoke must be allowed to die after emission stops");
        profile.TotalDuration.ShouldBeLessThanOrEqualTo(TimeSpan.FromSeconds(1),
            "a single flamer must never hold the ambient layer for long");
    }

    [Fact]
    public void ResolveFlamerProfile_ScalesTheJetSpeedWithDistance()
    {
        var shortShot = Visual(MakaMekComponent.Flamer, distance: 100).ResolveFlamerProfile();
        var longShot = Visual(MakaMekComponent.Flamer, distance: 500).ResolveFlamerProfile();

        shortShot.ShouldNotBeNull();
        longShot.ShouldNotBeNull();
        longShot.Fire.SpeedMax.ShouldBeGreaterThan(shortShot.Fire.SpeedMax);
    }

    [Fact]
    public void ResolveFlamerProfile_AHitLeavesALingeringImpactPuff()
    {
        var hit = Visual(MakaMekComponent.Flamer, distance: 300).ResolveFlamerProfile();
        var miss = Visual(MakaMekComponent.Flamer, distance: 300, isHit: false)
            .ResolveFlamerProfile();

        hit.ShouldNotBeNull();
        miss.ShouldNotBeNull();
        hit.IsHit.ShouldBeTrue();
        miss.IsHit.ShouldBeFalse();
        hit.ImpactDelay.ShouldBeGreaterThan(TimeSpan.Zero);
        hit.ImpactRadius.ShouldBeGreaterThan(miss.ImpactRadius);
    }

    [Fact]
    public void ResolveFlamerProfile_ReducedMotionIsParticleFree()
    {
        var visual = Visual(
            MakaMekComponent.Flamer, distance: 300, reducedMotion: true);
        var profile = visual.ResolveFlamerProfile();

        profile.ShouldNotBeNull();
        profile.IsReducedMotion.ShouldBeTrue();
        profile.Fire.MaxParticles.ShouldBe(0);
        profile.Smoke.MaxParticles.ShouldBe(0);
        profile.EmissionDuration.ShouldBe(visual.Duration);
        profile.TotalDuration.ShouldBe(visual.Duration);
        profile.ImpactDelay.ShouldBe(TimeSpan.Zero);
    }

    private static double AngleOf(double impactX, double impactY)
    {
        var profile = Visual(
            MakaMekComponent.Flamer,
            impact: new WeaponAttackPoint(impactX, impactY)).ResolveFlamerProfile();

        profile.ShouldNotBeNull();
        return profile.Angle;
    }

    private static WeaponAttackVisual Visual(
        MakaMekComponent component,
        WeaponAttackVisualKind kind = WeaponAttackVisualKind.Flamer,
        double distance = 300,
        bool isHit = true,
        bool reducedMotion = false,
        WeaponAttackPoint? impact = null)
    {
        var style = component.Resolve();
        style.ShouldNotBeNull();
        var playback = reducedMotion ? style.ReducedDuration : style.Duration;

        return new WeaponAttackVisual(
            Guid.NewGuid(),
            Guid.NewGuid(),
            component,
            kind,
            "AttackerTint",
            new WeaponAttackPoint(0, 0),
            impact ?? new WeaponAttackPoint(distance, 0),
            isHit,
            1,
            style.ColorResourceKey,
            style.Thickness,
            playback,
            reducedMotion ? TimeSpan.Zero : playback,
            reducedMotion);
    }
}
