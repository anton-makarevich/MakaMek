using NSubstitute;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Presentation.Models.Assets;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.Models.Assets;

public class DestroyedPartMaskResolverTests
{
    private static readonly Dictionary<string, int> Palette = new()
    {
        ["LeftTorso"] = 17,
        ["CenterTorso"] = 34,
        ["RightTorso"] = 51,
        ["LeftArm"] = 102,
        ["RightArm"] = 119,
        ["LeftLeg"] = 153,
        ["RightLeg"] = 170
    };

    private static (Mech Mech, Arm LeftArm, Arm RightArm, Leg LeftLeg, Leg RightLeg, SideTorso LeftTorso) CreateMech()
    {
        var head = new Head("Head", 1, 1);
        var centerTorso = new CenterTorso("CenterTorso", 1, 0, 1);
        var leftTorso = new SideTorso("LeftTorso", PartLocation.LeftTorso, 1, 0, 1);
        var rightTorso = new SideTorso("RightTorso", PartLocation.RightTorso, 1, 0, 1);
        var leftArm = new Arm("LeftArm", PartLocation.LeftArm, 1, 1);
        var rightArm = new Arm("RightArm", PartLocation.RightArm, 1, 1);
        var leftLeg = new Leg("LeftLeg", PartLocation.LeftLeg, 1, 1);
        var rightLeg = new Leg("RightLeg", PartLocation.RightLeg, 1, 1);

        var mech = new Mech("Atlas", "AS7-D", 100,
            [head, centerTorso, leftTorso, rightTorso, leftArm, rightArm, leftLeg, rightLeg]);

        return (mech, leftArm, rightArm, leftLeg, rightLeg, leftTorso);
    }

    [Fact]
    public void Resolve_ReturnsNone_WhenPaletteIsEmpty()
    {
        var (mech, leftArm, _, _, _, _) = CreateMech();
        leftArm.BlowOff();

        var result = DestroyedPartMaskResolver.Resolve(mech, new Dictionary<string, int>());

        result.ShouldBe(DestroyedPartMaskState.None);
        result.HasHiddenParts.ShouldBeFalse();
        DestroyedPartMaskResolver.GetSignature(mech, new Dictionary<string, int>()).ShouldBe(0);
    }

    [Fact]
    public void Resolve_ReturnsNone_ForAnIntactUnit()
    {
        var (mech, _, _, _, _, _) = CreateMech();

        var result = DestroyedPartMaskResolver.Resolve(mech, Palette);

        result.Signature.ShouldBe(0);
        result.HiddenPartIds.ShouldBeEmpty();
        result.HasHiddenParts.ShouldBeFalse();
    }

    [Fact]
    public void Resolve_HidesABlownOffArm()
    {
        var (mech, leftArm, _, _, _, _) = CreateMech();
        leftArm.BlowOff().ShouldBeTrue();

        var result = DestroyedPartMaskResolver.Resolve(mech, Palette);

        result.HiddenPartIds.ShouldBe([102]);
        result.Signature.ShouldBe(1); // LeftArm is bit 0
    }

    [Fact]
    public void Resolve_HidesBothLegs_WithStableBits()
    {
        var (mech, _, _, leftLeg, rightLeg, _) = CreateMech();
        leftLeg.ApplyDamage(2, HitDirection.Front);
        rightLeg.ApplyDamage(2, HitDirection.Front);

        var result = DestroyedPartMaskResolver.Resolve(mech, Palette);

        result.HiddenPartIds.ShouldBe([153, 170]);
        result.Signature.ShouldBe((1 << 2) | (1 << 3));
    }

    [Fact]
    public void Resolve_HidesTheArm_WhenTheSideTorsoIsDestroyed()
    {
        var (mech, _, _, _, _, leftTorso) = CreateMech();
        leftTorso.ApplyDamage(2, HitDirection.Front);

        var result = DestroyedPartMaskResolver.Resolve(mech, Palette);

        // The arm reports IsDestroyed through its DamageTransferPart; the torso itself is never erased.
        result.HiddenPartIds.ShouldBe([102]);
    }

    [Fact]
    public void Resolve_ReturnsNone_WhenUnitHasNoErasableParts()
    {
        // Non-mech units (and partial part sets) have no arm/leg entries, so an otherwise valid
        // palette must not make the resolver report a destruction.
        var unit = Substitute.For<IUnit>();
        unit.Parts.Returns(new Dictionary<PartLocation, UnitPart>());

        var result = DestroyedPartMaskResolver.Resolve(unit, Palette);

        result.ShouldBe(DestroyedPartMaskState.None);
        DestroyedPartMaskResolver.GetSignature(unit, Palette).ShouldBe(0);
    }

    [Fact]
    public void Resolve_IgnoresPaletteEntriesThatAreNotErasableParts()
    {
        var (mech, _, _, _, _, leftTorso) = CreateMech();
        leftTorso.ApplyDamage(2, HitDirection.Front);

        var result = DestroyedPartMaskResolver.Resolve(mech, Palette);

        result.HiddenPartIds.ShouldNotContain(17);
        result.HiddenPartIds.ShouldNotContain(34);
        result.HiddenPartIds.ShouldNotContain(51);
    }

    [Fact]
    public void Resolve_IsCaseInsensitive_AndIgnoresUnknownNames()
    {
        var (mech, leftArm, _, _, _, _) = CreateMech();
        leftArm.BlowOff();
        var palette = new Dictionary<string, int> { ["leftarm"] = 7, ["UnknownPart"] = 9 };

        var result = DestroyedPartMaskResolver.Resolve(mech, palette);

        result.HiddenPartIds.ShouldBe([7]);
    }

    [Fact]
    public void GetSignature_MatchesResolve_ForEveryErasablePart()
    {
        var (mech, leftArm, rightArm, leftLeg, rightLeg, _) = CreateMech();

        DestroyedPartMaskResolver.GetSignature(mech, Palette).ShouldBe(0);

        leftArm.BlowOff();
        rightArm.BlowOff();
        leftLeg.ApplyDamage(2, HitDirection.Front);
        rightLeg.ApplyDamage(2, HitDirection.Front);

        var resolved = DestroyedPartMaskResolver.Resolve(mech, Palette);
        DestroyedPartMaskResolver.GetSignature(mech, Palette).ShouldBe(resolved.Signature);
        resolved.Signature.ShouldBe((1 << 4) - 1);
    }
}
