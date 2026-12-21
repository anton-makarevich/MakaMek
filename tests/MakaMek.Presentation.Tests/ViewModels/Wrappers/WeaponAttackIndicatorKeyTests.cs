using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels.Wrappers;

public class WeaponAttackIndicatorKeyTests
{
    [Fact]
    public void Constructor_ShouldPreserveIdentityFields()
    {
        // Arrange
        var attackerId = Guid.NewGuid();
        var targetId = Guid.NewGuid();

        // Act
        var key = new WeaponAttackIndicatorKey(attackerId, targetId, PartLocation.LeftTorso, 2);

        // Assert
        key.AttackerId.ShouldBe(attackerId);
        key.TargetId.ShouldBe(targetId);
        key.Location.ShouldBe(PartLocation.LeftTorso);
        key.FirstSlot.ShouldBe(2);
    }

    [Fact]
    public void Equality_WhenAnyIdentityFieldDiffers_ShouldNotBeEqual()
    {
        // Arrange
        var attackerId = Guid.NewGuid();
        var targetId = Guid.NewGuid();
        var key = new WeaponAttackIndicatorKey(attackerId, targetId, PartLocation.LeftTorso, 1);

        // Act / Assert
        key.ShouldNotBe(new WeaponAttackIndicatorKey(Guid.NewGuid(), targetId, PartLocation.LeftTorso, 1));
        key.ShouldNotBe(new WeaponAttackIndicatorKey(attackerId, Guid.NewGuid(), PartLocation.LeftTorso, 1));
        key.ShouldNotBe(new WeaponAttackIndicatorKey(attackerId, targetId, PartLocation.RightTorso, 1));
        key.ShouldNotBe(new WeaponAttackIndicatorKey(attackerId, targetId, PartLocation.LeftTorso, 3));
    }
}
