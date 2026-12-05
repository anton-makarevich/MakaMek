using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Presentation.Models.Combat;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.Models.Combat;

public class PpcBoltProfileTests
{
    private const double PpcDuration = 1200;

    [Fact]
    public void ResolvePpcProfile_ReturnsNullForOtherFamilies()
    {
        Visual(MakaMekComponent.MediumLaser, WeaponAttackVisualKind.Laser)
            .ResolvePpcProfile().ShouldBeNull();
        Visual(MakaMekComponent.AC20, WeaponAttackVisualKind.Ballistic)
            .ResolvePpcProfile().ShouldBeNull();
        Visual(MakaMekComponent.LRM10, WeaponAttackVisualKind.Missile)
            .ResolvePpcProfile().ShouldBeNull();
        Visual(MakaMekComponent.Flamer, WeaponAttackVisualKind.Flamer)
            .ResolvePpcProfile().ShouldBeNull();
    }

    [Fact]
    public void ResolvePpcProfile_IsItsOwnVisualFamily()
    {
        MakaMekComponent.PPC.ResolveKind().ShouldBe(WeaponAttackVisualKind.Ppc);
        MakaMekComponent.PPC.Resolve()!.ColorResourceKey.ShouldBe("WeaponAttackPpcBrush");
    }

    [Fact]
    public void ResolvePpcProfile_SpansTheShotAndKeepsTheBoltConnected()
    {
        var visual = Visual(distance: 600);
        var profile = visual.ResolvePpcProfile();

        profile.ShouldNotBeNull();
        profile.Segments.Count.ShouldBeGreaterThanOrEqualTo(6);
        profile.Segments[0].Start.ShouldBe(visual.Origin);
        profile.Segments[^1].End.ShouldBe(visual.Impact);
        profile.Segments[0].StartRatio.ShouldBe(0);
        profile.Segments[^1].EndRatio.ShouldBe(1);

        for (var index = 0; index < profile.Segments.Count - 1; index++)
        {
            profile.Segments[index].End.ShouldBe(profile.Segments[index + 1].Start,
                "the bolt pieces must share their joints");
            profile.Segments[index].EndRatio
                .ShouldBe(profile.Segments[index + 1].StartRatio,
                    "the reveal ratios must be continuous");
        }
    }

    [Fact]
    public void ResolvePpcProfile_LeavesAStraightTrailWithCrackleForks()
    {
        var profile = Visual(distance: 600).ResolvePpcProfile();

        profile.ShouldNotBeNull();
        profile.Segments.ShouldAllBe(
            segment => Math.Abs(segment.Start.Y) < 0.001 && Math.Abs(segment.End.Y) < 0.001,
            "the persistent trail must stay on the straight shot line, like a laser");
        profile.Forks.Any(fork => Math.Abs(fork.End.Y) > 0.5)
            .ShouldBeTrue("the short forks are the only lateral crackle");
        profile.Segments.ShouldAllBe(segment => segment.End.X > segment.Start.X,
            "the bolt only advances straight toward the target");
    }

    [Fact]
    public void ResolvePpcProfile_FliesAtTwiceTheMissileSpeed()
    {
        var style = MakaMekComponent.PPC.Resolve();
        var missile = MakaMekComponent.SRM6.Resolve();

        style.ShouldNotBeNull();
        missile.ShouldNotBeNull();
        style.PpcSpeed.ShouldBeGreaterThan(0);
        style.PpcSpeed.ShouldBe(missile.MissileSpeed * 2, 0.01,
            "the bolt is about twice as fast as a missile");

        var profile = Visual(distance: 500).ResolvePpcProfile();
        profile.ShouldNotBeNull();
        profile.FlightDuration.TotalMilliseconds.ShouldBe(
            500 / style.PpcSpeed, 0.001,
            "the bolt flies straight at a constant speed, like a missile");
    }

    [Fact]
    public void ResolvePpcProfile_AddsForksAnchoredOnTheBolt()
    {
        var profile = Visual(distance: 600).ResolvePpcProfile();

        profile.ShouldNotBeNull();
        profile.Forks.Count.ShouldBeGreaterThanOrEqualTo(4,
            "each fork is two short pieces and the bolt draws two or three forks");
        var joints = profile.Segments.Select(segment => segment.Start).ToHashSet();
        var forkRoots = profile.Forks.Where((_, index) => index % 2 == 0).ToList();
        forkRoots.ShouldAllBe(fork => joints.Contains(fork.Start),
            "each fork must branch off a real joint of the main bolt");
        for (var index = 0; index < profile.Forks.Count; index += 2)
        {
            profile.Forks[index].End.ShouldBe(profile.Forks[index + 1].Start,
                "the two pieces of a fork must share their joint");
        }
        profile.Forks.ShouldAllBe(fork =>
            fork.StartRatio >= 0 && fork.EndRatio <= 1 && fork.EndRatio > fork.StartRatio);
    }

    [Fact]
    public void ResolvePpcProfile_ScalesTheBoltWithTheVisualThickness()
    {
        var thin = Visual(thickness: 3).ResolvePpcProfile();
        var thick = Visual(thickness: 8).ResolvePpcProfile();

        thin.ShouldNotBeNull();
        thick.ShouldNotBeNull();
        thick.CoreThickness.ShouldBeGreaterThan(thin.CoreThickness);
        thick.GlowThickness.ShouldBeGreaterThan(thin.GlowThickness);
        thick.HaloThickness.ShouldBeGreaterThan(thin.HaloThickness);
        thick.HeadRadius.ShouldBeGreaterThan(thin.HeadRadius);
        thick.MuzzleRadius.ShouldBeGreaterThan(thin.MuzzleRadius);
        thick.ImpactRadius.ShouldBeGreaterThan(thin.ImpactRadius);
        thick.HaloThickness.ShouldBeGreaterThan(thick.GlowThickness);
        thick.GlowThickness.ShouldBeGreaterThan(thick.CoreThickness);
    }

    [Fact]
    public void ResolvePpcProfile_FlightGrowsWithDistance_AndStaysInsideTheStyleDuration()
    {
        var shortShot = Visual(distance: 150).ResolvePpcProfile();
        var longShot = Visual(distance: 700).ResolvePpcProfile();

        shortShot.ShouldNotBeNull();
        longShot.ShouldNotBeNull();
        longShot.FlightDuration.ShouldBeGreaterThan(shortShot.FlightDuration,
            "the bolt has to travel instead of flashing a fixed length");
        longShot.TotalDuration.ShouldBeLessThanOrEqualTo(
            TimeSpan.FromMilliseconds(PpcDuration));
    }

    [Fact]
    public void ResolvePpcProfile_KeepsTheImpactBurstInsideTheTail()
    {
        var profile = Visual(distance: 600).ResolvePpcProfile();

        profile.ShouldNotBeNull();
        profile.TailDuration.ShouldBeGreaterThan(TimeSpan.Zero);
        profile.ImpactDuration.ShouldBeGreaterThan(TimeSpan.Zero);
        profile.ImpactDuration.ShouldBeLessThanOrEqualTo(profile.TailDuration,
            "the burst must finish before the effect is disposed");
    }

    [Fact]
    public void ResolvePpcProfile_StaysWithinEverySyntheticDuration()
    {
        foreach (var durationMilliseconds in new[] { 0d, 1d, 20d, 100d, PpcDuration })
        {
            foreach (var reducedMotion in new[] { false, true })
            {
                var visual = Visual(
                    distance: 500,
                    reducedMotion: reducedMotion,
                    duration: TimeSpan.FromMilliseconds(durationMilliseconds));
                var profile = visual.ResolvePpcProfile();

                profile.ShouldNotBeNull();
                profile.TotalDuration.TotalMilliseconds
                    .ShouldBeLessThanOrEqualTo(durationMilliseconds + 0.001);
            }
        }
    }

    [Fact]
    public void ResolvePpcProfile_PlaybackIsTheFlightPlusTail()
    {
        var style = MakaMekComponent.PPC.Resolve();
        style.ShouldNotBeNull();

        var playback = PpcBoltProfile.ResolvePlaybackDuration(style, distance: 500, reducedMotion: false);
        var profile = Visual(distance: 500).ResolvePpcProfile();

        profile.ShouldNotBeNull();
        playback.ShouldBe(profile.TotalDuration,
            "the factory and the renderer must agree on the playback length");
        playback.ShouldBeLessThan(style.Duration,
            "a mid-range shot finishes sooner than the style cap");
        PpcBoltProfile.ResolvePlaybackDuration(style, distance: 500, reducedMotion: true)
            .ShouldBe(style.ReducedDuration);
    }

    [Fact]
    public void ResolvePpcProfile_ReducedMotionIsAStaticBolt()
    {
        var visual = Visual(distance: 400, reducedMotion: true);
        var profile = visual.ResolvePpcProfile();

        profile.ShouldNotBeNull();
        profile.IsReducedMotion.ShouldBeTrue();
        profile.FlightDuration.ShouldBe(TimeSpan.Zero, "nothing travels under reduced motion");
        profile.TotalDuration.ShouldBe(visual.Duration);
        profile.ImpactDuration.ShouldBe(TimeSpan.Zero);
        profile.Segments.ShouldNotBeEmpty("the static bolt still keeps its lightning shape");
        profile.Forks.ShouldNotBeEmpty();
    }

    [Fact]
    public void ResolvePpcProfile_HitBurstsBiggerThanAMiss()
    {
        var hit = Visual(distance: 400).ResolvePpcProfile();
        var miss = Visual(distance: 400, isHit: false).ResolvePpcProfile();

        hit.ShouldNotBeNull();
        miss.ShouldNotBeNull();
        hit.ImpactRadius.ShouldBeGreaterThan(miss.ImpactRadius);
    }

    [Fact]
    public void ResolvePpcProfile_ReportsWhetherTheShotHit()
    {
        var hit = Visual(distance: 400).ResolvePpcProfile();
        var miss = Visual(distance: 400, isHit: false).ResolvePpcProfile();

        hit.ShouldNotBeNull();
        miss.ShouldNotBeNull();
        hit.IsHit.ShouldBeTrue();
        miss.IsHit.ShouldBeFalse();
    }

    [Fact]
    public void ResolvePpcProfile_ZeroDistanceShot_FallsBackToAStableAxis()
    {
        var profile = Visual(distance: 0).ResolvePpcProfile();

        profile.ShouldNotBeNull();
        profile.Segments.Count.ShouldBe(6);
        profile.Segments.ShouldAllBe(segment =>
                !double.IsNaN(segment.Start.X) && !double.IsNaN(segment.Start.Y)
                && !double.IsNaN(segment.End.X) && !double.IsNaN(segment.End.Y),
            "a degenerate shot must not divide by a zero distance");
        profile.Forks.ShouldNotBeEmpty();
        profile.Forks.Any(fork => Math.Abs(fork.End.Y) > 0.5)
            .ShouldBeTrue("the fallback axis still lets the forks branch sideways");
    }

    [Fact]
    public void ResolvePlaybackDuration_WithoutPpcSpeed_FallsBackToTheDefaultFlightTokens()
    {
        var laserStyle = MakaMekComponent.MediumLaser.Resolve();
        laserStyle.ShouldNotBeNull("a laser style exists but carries no PPC tokens");
        laserStyle.PpcSpeed.ShouldBe(0);

        var visual = Visual(
            component: MakaMekComponent.MediumLaser,
            kind: WeaponAttackVisualKind.Ppc,
            distance: 500,
            duration: laserStyle.Duration);
        var profile = visual.ResolvePpcProfile();
        var playback = PpcBoltProfile.ResolvePlaybackDuration(
            laserStyle, distance: 500, reducedMotion: false);
        var defaultSpeed = MakaMekComponent.PPC.Resolve()!.PpcSpeed;

        profile.ShouldNotBeNull();
        playback.ShouldBe(profile.TotalDuration,
            "the factory fallback and the renderer fallback must agree");
        profile.FlightDuration.TotalMilliseconds.ShouldBe(500 / defaultSpeed, 0.001,
            "a style without PPC tokens uses the default bolt speed");
    }

    [Fact]
    public void ResolvePpcProfile_ComponentWithoutRangedStyle_FallsBackToTheDefaultFlightTokens()
    {
        var visual = new WeaponAttackVisual(
            Guid.NewGuid(),
            Guid.NewGuid(),
            MakaMekComponent.HeatSink,
            WeaponAttackVisualKind.Ppc,
            "AttackerTint",
            new WeaponAttackPoint(0, 0),
            new WeaponAttackPoint(500, 0),
            true,
            1,
            "WeaponAttackPpcBrush",
            6,
            TimeSpan.FromMilliseconds(PpcDuration),
            TimeSpan.FromMilliseconds(PpcDuration),
            false);
        var defaultSpeed = MakaMekComponent.PPC.Resolve()!.PpcSpeed;

        var profile = visual.ResolvePpcProfile();

        profile.ShouldNotBeNull();
        profile.FlightDuration.TotalMilliseconds.ShouldBe(500 / defaultSpeed, 0.001,
            "a component without a ranged style still gets the default bolt speed");
    }

    private static WeaponAttackVisual Visual(
        MakaMekComponent component = MakaMekComponent.PPC,
        WeaponAttackVisualKind kind = WeaponAttackVisualKind.Ppc,
        double distance = 600,
        bool isHit = true,
        bool reducedMotion = false,
        double? thickness = null,
        TimeSpan? duration = null)
    {
        var style = component.Resolve();
        style.ShouldNotBeNull();
        var playback = duration ?? (reducedMotion ? style.ReducedDuration : style.Duration);

        return new WeaponAttackVisual(
            Guid.NewGuid(),
            Guid.NewGuid(),
            component,
            kind,
            "AttackerTint",
            new WeaponAttackPoint(0, 0),
            new WeaponAttackPoint(distance, 0),
            isHit,
            1,
            style.ColorResourceKey,
            thickness ?? style.Thickness,
            playback,
            reducedMotion ? TimeSpan.Zero : playback,
            reducedMotion);
    }
}
