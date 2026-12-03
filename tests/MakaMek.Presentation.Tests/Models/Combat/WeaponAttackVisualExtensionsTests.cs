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
