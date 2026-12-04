using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Presentation.Models.Combat;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.Models.Combat;

public class FlamerJetProfileTests
{
    private const double FlamerDuration = 800;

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
    public void ResolveFlamerProfile_WithNoDistance_DefaultsTheJetToTheRight()
    {
        var profile = Visual(
            MakaMekComponent.Flamer,
            impact: new WeaponAttackPoint(0, 0)).ResolveFlamerProfile();

        profile.ShouldNotBeNull();
        profile.Distance.ShouldBe(0);
        profile.Angle.ShouldBe(0, 0.001, "a degenerate shot points along the default axis");
    }

    [Fact]
    public void ResolveFlamerProfile_ScalesTheMuzzleWithTheVisualThickness()
    {
        var thin = Visual(MakaMekComponent.Flamer, thickness: 4).ResolveFlamerProfile();
        var thick = Visual(MakaMekComponent.Flamer, thickness: 8).ResolveFlamerProfile();

        thin.ShouldNotBeNull();
        thick.ShouldNotBeNull();
        thick.MuzzleRadius.ShouldBeGreaterThan(thin.MuzzleRadius);
        thick.ImpactRadius.ShouldBeGreaterThan(thin.ImpactRadius);
    }

    [Fact]
    public void ResolveFlamerProfile_IsASustainedCone()
    {
        var profile = Visual(MakaMekComponent.Flamer, distance: 300).ResolveFlamerProfile();

        profile.ShouldNotBeNull();
        profile.EmissionDuration.TotalMilliseconds.ShouldBe(FlamerDuration);
        profile.Spread.ShouldBeInRange(10, 20);
        profile.Fire.Rate.ShouldBeGreaterThan(0);
        profile.Core.Rate.ShouldBeGreaterThan(0);
        profile.Distance.ShouldBe(300, "the jet spans the muzzle-to-impact distance");
        profile.MuzzleRadius.ShouldBeGreaterThan(0);
        profile.MuzzleRadius.ShouldBeLessThan(profile.ImpactRadius,
            "the muzzle flash is tighter than the impact flame");
        profile.Fire.SpeedMax.ShouldBeGreaterThan(0);
        profile.Core.SpeedMax.ShouldBeGreaterThan(0);
        profile.Fire.Spread.ShouldBe(profile.Spread,
            "the outer flame opens to the profile's cone");
        profile.Core.Spread.ShouldBeLessThan(profile.Fire.Spread,
            "the hot core is a narrower column inside the flame");
        profile.Fire.SpeedMin.ShouldBeLessThan(profile.Fire.SpeedMax);
        profile.Core.SpeedMin.ShouldBeLessThan(profile.Core.SpeedMax);
        profile.Fire.Flutter.ShouldBeGreaterThan(0, "flame tongues flicker");
        profile.Core.Flutter.ShouldBeGreaterThan(profile.Fire.Flutter,
            "the core flickers faster than the outer flame");
        profile.Fire.SizeTo.ShouldBeGreaterThan(profile.Fire.SizeFrom,
            "flame particles grow as they cool");
        profile.Core.SizeTo.ShouldBeGreaterThan(profile.Core.SizeFrom);
        profile.Core.SizeTo.ShouldBeLessThan(profile.Fire.SizeTo,
            "the core burns smaller than the outer flame");
        profile.Fire.LifetimeMax.ShouldBeGreaterThan(profile.Fire.LifetimeMin);
        profile.Core.LifetimeMax.ShouldBeGreaterThan(profile.Core.LifetimeMin);
        profile.Core.EmissionMilliseconds.ShouldBeLessThan(profile.EmissionDuration.TotalMilliseconds,
            "the hot core is a short muzzle burst, not a second full-length jet");
        profile.Fire.Drag.ShouldBeGreaterThan(1,
            "drag is an exponential decay per second, so the jet slows within its short life");
        profile.Fire.Gravity.ShouldBeLessThan(0, "flames rise slightly");
        profile.Core.Gravity.ShouldBeLessThan(0);
    }

    [Fact]
    public void ResolveFlamerProfile_StaysWithinTheMobileParticleBudget()
    {
        var profile = Visual(MakaMekComponent.Flamer, distance: 300).ResolveFlamerProfile();

        profile.ShouldNotBeNull();
        profile.Fire.MaxParticles.ShouldBeLessThanOrEqualTo(150);
        profile.Core.MaxParticles.ShouldBeLessThanOrEqualTo(150);
        (profile.Fire.MaxParticles + profile.Core.MaxParticles).ShouldBeLessThanOrEqualTo(150,
            "the two flame layers share the mobile fire budget");
        ((double)profile.Fire.MaxParticles).ShouldBeGreaterThanOrEqualTo(
            profile.Fire.Rate * profile.Fire.LifetimeMax / 1000,
            "the fire cap must hold the longest-lived particles the rate can spawn");
        ((double)profile.Core.MaxParticles).ShouldBeGreaterThanOrEqualTo(
            profile.Core.Rate * profile.Core.LifetimeMax / 1000,
            "the core cap must hold the longest-lived particles the rate can spawn");
    }

    [Fact]
    public void ResolveFlamerProfile_FadesPastTheEmissionWindow()
    {
        var profile = Visual(MakaMekComponent.Flamer, distance: 300).ResolveFlamerProfile();

        profile.ShouldNotBeNull();
        profile.TotalDuration.ShouldBeGreaterThan(profile.EmissionDuration,
            "the fire must be allowed to die after emission stops");
        profile.TotalDuration.ShouldBeLessThanOrEqualTo(TimeSpan.FromSeconds(2),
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
        longShot.Core.SpeedMax.ShouldBeGreaterThan(shortShot.Core.SpeedMax);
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
    public void ResolveFlamerProfile_StartsTheImpactWhenTheFlameFrontArrives()
    {
        var profile = Visual(MakaMekComponent.Flamer, distance: 300).ResolveFlamerProfile();

        profile.ShouldNotBeNull();
        var speed = (profile.Fire.SpeedMin + profile.Fire.SpeedMax) / 2;
        var reach = speed * 1000 / profile.Fire.Drag;
        var arrival = -(1000 / profile.Fire.Drag) * Math.Log(1 - profile.Distance / reach);

        profile.ImpactDelay.TotalMilliseconds.ShouldBe(arrival, 1,
            "the puff must wait for the drag-slowed flame front instead of the straight-line estimate");
    }

    [Fact]
    public void ResolveFlamerProfile_FlamesReachTheTargetBeforeTheyDie()
    {
        var profile = Visual(MakaMekComponent.Flamer, distance: 300).ResolveFlamerProfile();

        profile.ShouldNotBeNull();
        var reach = profile.Fire.SpeedMin * 1000 / profile.Fire.Drag
                    * (1 - Math.Exp(-profile.Fire.Drag * profile.Fire.LifetimeMax / 1000));

        reach.ShouldBeGreaterThanOrEqualTo(profile.Distance,
            "even the slowest flame tongue has to touch the target before it fades");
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
        profile.Core.MaxParticles.ShouldBe(0);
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
        WeaponAttackPoint? impact = null,
        double? thickness = null)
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
            thickness ?? style.Thickness,
            playback,
            reducedMotion ? TimeSpan.Zero : playback,
            reducedMotion);
    }
}
