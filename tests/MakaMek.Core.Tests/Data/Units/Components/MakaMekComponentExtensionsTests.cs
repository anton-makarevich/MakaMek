using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons.Missile;
using Shouldly;

namespace Sanet.MakaMek.Core.Tests.Data.Units.Components;

public class MakaMekComponentExtensionsTests
{
    [Theory]
    [InlineData(MakaMekComponent.SmallLaser)]
    [InlineData(MakaMekComponent.MediumLaser)]
    [InlineData(MakaMekComponent.LargeLaser)]
    [InlineData(MakaMekComponent.PPC)]
    [InlineData(MakaMekComponent.Flamer)]
    [InlineData(MakaMekComponent.MachineGun)]
    [InlineData(MakaMekComponent.AC2)]
    [InlineData(MakaMekComponent.AC5)]
    [InlineData(MakaMekComponent.AC10)]
    [InlineData(MakaMekComponent.AC20)]
    [InlineData(MakaMekComponent.LRM5)]
    [InlineData(MakaMekComponent.LRM10)]
    [InlineData(MakaMekComponent.LRM15)]
    [InlineData(MakaMekComponent.LRM20)]
    [InlineData(MakaMekComponent.SRM2)]
    [InlineData(MakaMekComponent.SRM4)]
    [InlineData(MakaMekComponent.SRM6)]
    [InlineData(MakaMekComponent.Hatchet)]
    public void ResolveWeaponDefinition_ResolvesEveryWeaponComponent(MakaMekComponent component)
    {
        component.ResolveWeaponDefinition().ShouldNotBeNull();
    }

    [Theory]
    [InlineData(MakaMekComponent.LRM5)]
    [InlineData(MakaMekComponent.LRM10)]
    [InlineData(MakaMekComponent.LRM15)]
    [InlineData(MakaMekComponent.LRM20)]
    [InlineData(MakaMekComponent.SRM2)]
    [InlineData(MakaMekComponent.SRM4)]
    [InlineData(MakaMekComponent.SRM6)]
    public void ResolveWeaponDefinition_ReturnsTheMissileDefinition(MakaMekComponent component)
    {
        var definition = component.ResolveWeaponDefinition();

        definition.ShouldNotBeNull();
        definition.Type.ShouldBe(WeaponType.Missile);
    }

    [Fact]
    public void ResolveWeaponDefinition_ReturnsClusterDataUsedByResolution()
    {
        var definition = MakaMekComponent.LRM20.ResolveWeaponDefinition();

        definition.ShouldNotBeNull();
        definition.ShouldBeSameAs(Lrm20.Definition);
        definition.Clusters.ShouldBe(Lrm20.Definition.Clusters);
        definition.ClusterSize.ShouldBe(Lrm20.Definition.ClusterSize);
    }

    [Fact]
    public void ResolveWeaponDefinition_ReturnsNullForNonWeaponComponents()
    {
        MakaMekComponent.HeatSink.ResolveWeaponDefinition().ShouldBeNull();
        MakaMekComponent.Engine.ResolveWeaponDefinition().ShouldBeNull();
    }
}
