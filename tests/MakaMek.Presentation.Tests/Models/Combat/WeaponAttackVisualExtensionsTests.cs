using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Presentation.Models.Combat;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.Models.Combat;

public class WeaponAttackVisualExtensionsTests
{
    [Theory]
    [InlineData(MakaMekComponent.SmallLaser)]
    [InlineData(MakaMekComponent.MediumLaser)]
    [InlineData(MakaMekComponent.LargeLaser)]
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
        Visual(MakaMekComponent.PPC, 6, WeaponAttackVisualKind.Ppc)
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

    [Fact]
    public void ResolveBallisticProfile_ReturnsNull_WhenTheWeaponHasNoVisualStyle()
    {
        Visual(MakaMekComponent.HeatSink, 3, WeaponAttackVisualKind.Ballistic)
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

    [Theory]
    [InlineData(MakaMekComponent.MachineGun)]
    [InlineData(MakaMekComponent.AC2)]
    [InlineData(MakaMekComponent.AC5)]
    [InlineData(MakaMekComponent.AC10)]
    [InlineData(MakaMekComponent.AC20)]
    public void ResolvePlaybackDuration_GrowsWithDistanceForEveryBallisticWeapon(
        MakaMekComponent component)
    {
        var style = component.Resolve();
        style.ShouldNotBeNull();

        var near = BallisticRoundProfile.ResolvePlaybackDuration(
            style, distance: 300, reducedMotion: false);
        var far = BallisticRoundProfile.ResolvePlaybackDuration(
            style, distance: 500, reducedMotion: false);
        var capped = BallisticRoundProfile.ResolvePlaybackDuration(
            style, distance: 5000, reducedMotion: false);

        far.ShouldBeGreaterThan(near, "the round speed, not a fixed duration, decides the playback");
        capped.ShouldBeLessThanOrEqualTo(style.Duration,
            "the style duration is only the upper bound");
    }

    [Fact]
    public void ResolveBallisticProfile_ShowsASustainedBurstForMachineGun()
    {
        var style = MakaMekComponent.MachineGun.Resolve();
        style.ShouldNotBeNull();

        var profile = BallisticVisual(MakaMekComponent.MachineGun, style.Thickness, distance: 400)
            .ResolveBallisticProfile();

        profile.ShouldNotBeNull();
        profile.RoundCount.ShouldBeInRange(13, 17, "machine gun fire is a stream, not one round");
        profile.RoundInterval.ShouldBeGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(50));
        profile.SpreadRadius.ShouldBeGreaterThan(0);
        profile.TracerLength.ShouldBeGreaterThan(profile.TracerWidth);
        profile.MuzzleRadius.ShouldBeGreaterThan(profile.HeadRadius);
        profile.TotalDuration.ShouldBeGreaterThan(TimeSpan.FromMilliseconds(800),
            "the stream keeps firing for roughly a second");
        profile.TotalDuration.ShouldBeLessThanOrEqualTo(style.Duration);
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
    public void ResolveBallisticProfile_MachineGunRoundsFlyFasterThanAC20Rounds()
    {
        var machineGun = BallisticVisual(MakaMekComponent.MachineGun, 1.5, distance: 1000)
            .ResolveBallisticProfile();
        var autocannon = BallisticVisual(MakaMekComponent.AC20, 2.5, distance: 1000)
            .ResolveBallisticProfile();

        machineGun.ShouldNotBeNull();
        autocannon.ShouldNotBeNull();
        machineGun.FlightDuration.ShouldBeLessThan(autocannon.FlightDuration);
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

    [Fact]
    public void ResolveMissileProfile_ReturnsNull_ForOtherFamilies()
    {
        Visual(MakaMekComponent.MediumLaser, 3)
            .ResolveMissileProfile().ShouldBeNull();
        Visual(MakaMekComponent.AC20, 2.5, WeaponAttackVisualKind.Ballistic)
            .ResolveMissileProfile().ShouldBeNull();
        Visual(MakaMekComponent.Flamer, 6, WeaponAttackVisualKind.Flamer)
            .ResolveMissileProfile().ShouldBeNull();
    }

    [Fact]
    public void ResolveMissileProfile_ReturnsNull_WhenTheWeaponHasNoVisualStyle()
    {
        Visual(MakaMekComponent.HeatSink, 3, WeaponAttackVisualKind.Missile)
            .ResolveMissileProfile().ShouldBeNull();
    }

    [Theory]
    [InlineData(MakaMekComponent.LRM5, 5, 1)]
    [InlineData(MakaMekComponent.LRM10, 10, 2)]
    [InlineData(MakaMekComponent.LRM15, 15, 3)]
    [InlineData(MakaMekComponent.LRM20, 20, 4)]
    public void ResolveMissileProfile_ShowsOneDotPerLrmCluster(
        MakaMekComponent component,
        int missilesHit,
        int expectedDots)
    {
        var profile = MissileVisual(component, distance: 800, salvoCount: missilesHit)
            .ResolveMissileProfile();

        profile.ShouldNotBeNull();
        profile.Tracks.Count.ShouldBe(expectedDots, "an LRM cluster of five is one dot");
    }

    [Theory]
    [InlineData(MakaMekComponent.SRM2, 2)]
    [InlineData(MakaMekComponent.SRM4, 4)]
    [InlineData(MakaMekComponent.SRM6, 6)]
    public void ResolveMissileProfile_ShowsEverySrm(
        MakaMekComponent component,
        int missilesHit)
    {
        var profile = MissileVisual(component, distance: 800, salvoCount: missilesHit)
            .ResolveMissileProfile();

        profile.ShouldNotBeNull();
        profile.Tracks.Count.ShouldBe(missilesHit, "every SRM is its own missile");
    }

    [Fact]
    public void ResolveMissileProfile_RoundsAPartialLrmClusterUp()
    {
        var profile = MissileVisual(MakaMekComponent.LRM20, distance: 800, salvoCount: 11)
            .ResolveMissileProfile();

        profile.ShouldNotBeNull();
        profile.Tracks.Count.ShouldBe(3, "eleven hits cover two full clusters and a partial one");
    }

    [Fact]
    public void ResolveMissileProfile_ShowsTheFullVolleyOnAMiss()
    {
        MissileVisual(MakaMekComponent.LRM20, distance: 800, salvoCount: 0, isHit: false)
            .ResolveMissileProfile()!.Tracks.Count.ShouldBe(4);
        MissileVisual(MakaMekComponent.SRM6, distance: 800, salvoCount: 0, isHit: false)
            .ResolveMissileProfile()!.Tracks.Count.ShouldBe(6);
    }

    [Fact]
    public void ResolveMissileProfile_FlightTimeGrowsWithDistance()
    {
        var shortShot = MissileVisual(MakaMekComponent.LRM20, distance: 150, salvoCount: 20)
            .ResolveMissileProfile();
        var longShot = MissileVisual(MakaMekComponent.LRM20, distance: 1500, salvoCount: 20)
            .ResolveMissileProfile();

        shortShot.ShouldNotBeNull();
        longShot.ShouldNotBeNull();
        shortShot.FlightDuration.ShouldBeLessThan(longShot.FlightDuration,
            "the salvo has no fixed playback length");
        shortShot.TotalDuration.ShouldBeLessThan(longShot.TotalDuration);
    }

    [Fact]
    public void ResolveMissileProfile_FlightDurationFollowsTheConstantSpeed()
    {
        var style = MakaMekComponent.LRM20.Resolve();
        style.ShouldNotBeNull();

        var profile = MissileVisual(MakaMekComponent.LRM20, distance: 800, salvoCount: 20)
            .ResolveMissileProfile();

        profile.ShouldNotBeNull();
        profile.FlightDuration.TotalMilliseconds
            .ShouldBe(800 / style.MissileSpeed, 0.001,
                "the shot distance divided by the constant speed is the flight time");
    }

    [Fact]
    public void ResolveMissileProfile_ArcsLrmVolleysHigherThanSrmVolleys()
    {
        const double distance = 800;
        var lrm = MissileVisual(MakaMekComponent.LRM20, distance, salvoCount: 20)
            .ResolveMissileProfile();
        var srm = MissileVisual(MakaMekComponent.SRM6, distance, salvoCount: 6)
            .ResolveMissileProfile();

        lrm.ShouldNotBeNull();
        srm.ShouldNotBeNull();
        lrm.Tracks[0].ArcHeight.ShouldBeGreaterThan(distance * 0.1,
            "an LRM follows a clearly visible lob");
        srm.Tracks[0].ArcHeight.ShouldBeLessThan(distance * 0.02,
            "an SRM flies almost straight");
        lrm.Tracks[0].ArcHeight.ShouldBeGreaterThan(srm.Tracks[0].ArcHeight * 5);
    }

    [Fact]
    public void ResolveMissileProfile_HoldsThePhaseOnlyUntilTheLastImpact()
    {
        foreach (var component in Enum.GetValues<MakaMekComponent>())
        {
            var style = component.Resolve();
            if (style is not { Kind: WeaponAttackVisualKind.Missile }) continue;

            foreach (var distance in new[] { 0d, 250d, 1000d, 5000d })
            {
                var visual = MissileVisual(component, distance, salvoCount: 20);
                var profile = visual.ResolveMissileProfile();

                profile.ShouldNotBeNull();
                profile.PhaseHoldDuration.ShouldBeLessThan(profile.TotalDuration,
                    "the smoke fade must not block the phase");
                profile.PhaseHoldDuration.ShouldBe(profile.FlightDuration
                    + profile.LaunchInterval * Math.Max(0, profile.Tracks.Count - 1)
                    + TimeSpan.FromMilliseconds(120));
            }
        }
    }

    [Fact]
    public void ResolveMissileProfile_UsesTheWeaponDefinitionClusters()
    {
        var provider = new ClassicBattletechComponentProvider();
        var lrmDefinition = provider.GetDefinition(MakaMekComponent.LRM20) as WeaponDefinition;
        var srmDefinition = provider.GetDefinition(MakaMekComponent.SRM6) as WeaponDefinition;

        var lrm = MissileVisual(MakaMekComponent.LRM20, distance: 800, salvoCount: 20)
            .ResolveMissileProfile();
        var srm = MissileVisual(MakaMekComponent.SRM6, distance: 800, salvoCount: 6)
            .ResolveMissileProfile();

        lrmDefinition.ShouldNotBeNull();
        srmDefinition.ShouldNotBeNull();
        lrm.ShouldNotBeNull();
        srm.ShouldNotBeNull();
        lrm.Tracks.Count.ShouldBe(lrmDefinition.Clusters);
        srm.Tracks.Count.ShouldBe(srmDefinition.Clusters);
    }

    [Fact]
    public void ResolveMissileProfile_ReducedMotionIsStaticAndParticleFree()
    {
        var visual = MissileVisual(
            MakaMekComponent.LRM20, distance: 800, salvoCount: 20, reducedMotion: true);
        var profile = visual.ResolveMissileProfile();

        profile.ShouldNotBeNull();
        profile.Tracks.ShouldBeEmpty("reduced motion draws a single line, not missiles");
        profile.SmokePuffsPerMissile.ShouldBe(0);
        profile.TotalDuration.ShouldBe(visual.Duration);
    }

    [Fact]
    public void ResolveMissileProfile_HitTracksConvergeMoreThanAMiss()
    {
        var hit = MissileVisual(MakaMekComponent.LRM20, distance: 800, salvoCount: 20)
            .ResolveMissileProfile();
        var miss = MissileVisual(MakaMekComponent.LRM20, distance: 800, salvoCount: 20, isHit: false)
            .ResolveMissileProfile();

        hit.ShouldNotBeNull();
        miss.ShouldNotBeNull();
        MaxImpactOffset(hit).ShouldBeLessThan(MaxImpactOffset(miss),
            "hits converge on the target while a miss spreads across the hex edge");
        hit.Tracks.ShouldAllBe(track => track.ArcHeight >= 0);
    }

    [Fact]
    public void ResolveMissileProfile_SpreadsTheLaunchPointsOfAMultiMissileSalvo()
    {
        var salvo = MissileVisual(MakaMekComponent.SRM6, distance: 800, salvoCount: 6)
            .ResolveMissileProfile();
        var singleDot = MissileVisual(MakaMekComponent.LRM5, distance: 800, salvoCount: 5)
            .ResolveMissileProfile();

        salvo.ShouldNotBeNull();
        singleDot.ShouldNotBeNull();
        salvo.Tracks.ShouldAllBe(track =>
            track.StartOffset.X * track.StartOffset.X
            + track.StartOffset.Y * track.StartOffset.Y > 0);
        salvo.Tracks.Select(track => track.StartOffset).Distinct().Count().ShouldBe(6,
            "every missile leaves from its own point");
        singleDot.Tracks.ShouldHaveSingleItem().StartOffset
            .ShouldBe(new WeaponAttackPoint(0, 0), "a lone dot leaves from the weapon origin");
    }

    private static double MaxImpactOffset(MissileSalvoProfile profile) =>
        profile.Tracks.Max(track => Math.Sqrt(
            track.ImpactOffset.X * track.ImpactOffset.X
            + track.ImpactOffset.Y * track.ImpactOffset.Y));

    private static WeaponAttackVisual MissileVisual(
        MakaMekComponent component,
        double distance,
        int salvoCount,
        bool isHit = true,
        bool reducedMotion = false)
    {
        var style = component.Resolve();
        style.ShouldNotBeNull();
        var definition = new ClassicBattletechComponentProvider().GetDefinition(component)
            as WeaponDefinition;
        var playback = reducedMotion ? style.ReducedDuration : style.Duration;
        return new WeaponAttackVisual(
            Guid.NewGuid(),
            Guid.NewGuid(),
            component,
            WeaponAttackVisualKind.Missile,
            "AttackerTint",
            new WeaponAttackPoint(0, 0),
            new WeaponAttackPoint(distance, 0),
            isHit,
            salvoCount,
            style.ColorResourceKey,
            style.Thickness,
            playback,
            reducedMotion ? TimeSpan.Zero : playback,
            reducedMotion,
            definition?.ClusterSize ?? 1,
            definition?.Clusters ?? 1);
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
