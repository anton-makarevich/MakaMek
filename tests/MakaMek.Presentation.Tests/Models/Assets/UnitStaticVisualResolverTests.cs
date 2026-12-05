using NSubstitute;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Presentation.Models.Assets;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.Models.Assets;

public class UnitStaticVisualResolverTests
{
    private static Mech CreateMech()
    {
        var head = new Head("Head", 1, 1);
        var centerTorso = new CenterTorso("CenterTorso", 1, 0, 1);
        var leftTorso = new SideTorso("LeftTorso", PartLocation.LeftTorso, 1, 0, 1);
        var rightTorso = new SideTorso("RightTorso", PartLocation.RightTorso, 1, 0, 1);
        var leftArm = new Arm("LeftArm", PartLocation.LeftArm, 1, 1);
        var rightArm = new Arm("RightArm", PartLocation.RightArm, 1, 1);
        var leftLeg = new Leg("LeftLeg", PartLocation.LeftLeg, 1, 1);
        var rightLeg = new Leg("RightLeg", PartLocation.RightLeg, 1, 1);

        return new Mech("Atlas", "AS7-D", 100,
            [head, centerTorso, leftTorso, rightTorso, leftArm, rightArm, leftLeg, rightLeg]);
    }

    [Fact]
    public void ShouldUseProneImage_IsTrue_ForAProneMechWithTheImage()
    {
        var mech = CreateMech();
        mech.SetProne();

        UnitStaticVisualResolver.ShouldUseProneImage(mech, hasProneImage: true).ShouldBeTrue();
    }

    [Fact]
    public void ShouldKeepAuthoritativeStill_IsTrue_ForAProneMech()
    {
        var mech = CreateMech();
        mech.SetProne();

        mech.ShouldKeepAuthoritativeStill().ShouldBeTrue();
    }

    [Fact]
    public void ShouldKeepAuthoritativeStill_IsTrue_ForADestroyedMech()
    {
        var mech = CreateMech();
        mech.MarkDestroyed();

        mech.ShouldKeepAuthoritativeStill().ShouldBeTrue();
    }

    [Fact]
    public void ShouldKeepAuthoritativeStill_IsTrue_ForAnyDestroyedUnit()
    {
        var unit = Substitute.For<IUnit>();
        unit.IsDestroyed.Returns(true);

        unit.ShouldKeepAuthoritativeStill().ShouldBeTrue();
    }

    [Fact]
    public void ShouldKeepAuthoritativeStill_IsFalse_ForAStandingMech()
    {
        var mech = CreateMech();

        mech.ShouldKeepAuthoritativeStill().ShouldBeFalse();
    }

    [Fact]
    public void ShouldKeepAuthoritativeStill_IsFalse_ForAStandingNonMech()
    {
        var unit = Substitute.For<IUnit>();
        unit.IsDestroyed.Returns(false);

        unit.ShouldKeepAuthoritativeStill().ShouldBeFalse();
    }

    [Fact]
    public void ShouldUseProneImage_IsTrue_ForADestroyedMechWithTheImage()
    {
        var mech = CreateMech();
        mech.MarkDestroyed();

        UnitStaticVisualResolver.ShouldUseProneImage(mech, hasProneImage: true).ShouldBeTrue();
    }

    [Fact]
    public void ShouldUseProneImage_IsFalse_ForAStandingMech()
    {
        var mech = CreateMech();

        UnitStaticVisualResolver.ShouldUseProneImage(mech, hasProneImage: true).ShouldBeFalse();
    }

    [Fact]
    public void ShouldUseProneImage_IsFalse_ForADestroyedMechWithoutTheImage()
    {
        var mech = CreateMech();
        mech.MarkDestroyed();

        UnitStaticVisualResolver.ShouldUseProneImage(mech, hasProneImage: false).ShouldBeFalse();
    }

    [Fact]
    public void ShouldUseProneImage_IsFalse_WhenThePackageHasNoProneImage()
    {
        var mech = CreateMech();
        mech.SetProne();

        UnitStaticVisualResolver.ShouldUseProneImage(mech, hasProneImage: false).ShouldBeFalse();
    }
}
