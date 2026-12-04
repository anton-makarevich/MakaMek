using Sanet.MakaMek.Presentation.Models.Combat;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.Models.Combat;

public class MissileSalvoProfileTests
{
    [Fact]
    public void Resolve_FallsBackToTheDurationCap_WhenTheStyleHasNoMissileSpeed()
    {
        var profile = MissileSalvoProfile.Resolve(
            Style(missileSpeed: 0),
            clusterCount: 4,
            clusterSize: 5,
            salvoCount: 20,
            isHit: true,
            distance: 800,
            reducedMotion: false);

        profile.Tracks.Count.ShouldBe(4);
        profile.FlightDuration.ShouldBe(TimeSpan.FromMilliseconds(3000),
            "without a speed the cap is the only flight time left");
    }

    [Fact]
    public void Resolve_CollapsesToZero_WhenTheDurationCapIsZero()
    {
        var profile = MissileSalvoProfile.Resolve(
            Style(durationMilliseconds: 0),
            clusterCount: 4,
            clusterSize: 5,
            salvoCount: 20,
            isHit: true,
            distance: 800,
            reducedMotion: false);

        profile.LaunchInterval.ShouldBe(TimeSpan.Zero);
        profile.FlightDuration.ShouldBe(TimeSpan.Zero);
        profile.SmokeDuration.ShouldBe(TimeSpan.Zero, "there is no budget left for a smoke fade");
        profile.PhaseHoldDuration.ShouldBe(TimeSpan.Zero);
        profile.TotalDuration.ShouldBe(TimeSpan.Zero);
    }

    [Fact]
    public void Resolve_CarriesTheSmokeAndDotSizes()
    {
        var profile = MissileSalvoProfile.Resolve(
            Style(thickness: 3),
            clusterCount: 4,
            clusterSize: 5,
            salvoCount: 20,
            isHit: true,
            distance: 800,
            reducedMotion: false);

        profile.SmokeDuration.ShouldBe(TimeSpan.FromMilliseconds(650),
            "a puff lives past the phase hold but within the duration cap");
        profile.HeadRadius.ShouldBeGreaterThan(0);
        profile.GlowRadius.ShouldBeGreaterThan(profile.HeadRadius);
        profile.SmokeRadius.ShouldBeGreaterThan(profile.GlowRadius);
    }

    private static WeaponAttackVisualStyle Style(
        double missileSpeed = 0.8,
        double missileMinFlight = 180,
        double durationMilliseconds = 3000,
        double thickness = 3) =>
        new(
            WeaponAttackVisualKind.Missile,
            "WeaponAttackMissileBrush",
            thickness,
            TimeSpan.FromMilliseconds(durationMilliseconds),
            TimeSpan.FromMilliseconds(300),
            MissileSpeed: missileSpeed,
            MissileMinFlight: missileMinFlight);
}
