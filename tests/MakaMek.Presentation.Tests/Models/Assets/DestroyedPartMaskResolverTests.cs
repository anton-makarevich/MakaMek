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
        result.HasBlackenedParts.ShouldBeFalse();
        DestroyedPartMaskResolver.GetSignature(mech, new Dictionary<string, int>()).ShouldBe(0);
    }

    [Fact]
    public void Resolve_ReturnsNone_ForAnIntactUnit()
    {
        var (mech, _, _, _, _, _) = CreateMech();

        var result = DestroyedPartMaskResolver.Resolve(mech, Palette);

        result.Signature.ShouldBe(0);
        result.BlackenedPartIds.ShouldBeEmpty();
        result.HasBlackenedParts.ShouldBeFalse();
    }

    [Fact]
    public void Resolve_BlackensABlownOffArm()
    {
        var (mech, leftArm, _, _, _, _) = CreateMech();
        leftArm.BlowOff().ShouldBeTrue();

        var result = DestroyedPartMaskResolver.Resolve(mech, Palette);

        result.BlackenedPartIds.ShouldBe([102]);
        result.Signature.ShouldBe(1); // LeftArm is bit 0
    }

    [Fact]
    public void Resolve_BlackensBothLegs_WithStableBits()
    {
        var (mech, _, _, leftLeg, rightLeg, _) = CreateMech();
        leftLeg.ApplyDamage(2, HitDirection.Front);
        rightLeg.ApplyDamage(2, HitDirection.Front);

        var result = DestroyedPartMaskResolver.Resolve(mech, Palette);

        result.BlackenedPartIds.ShouldBe([153, 170]);
        result.Signature.ShouldBe((1 << 2) | (1 << 3));
    }

    [Fact]
    public void Resolve_BlackensTheArm_WhenTheSideTorsoIsDestroyed()
    {
        var (mech, _, _, _, _, leftTorso) = CreateMech();
        leftTorso.ApplyDamage(2, HitDirection.Front);

        var result = DestroyedPartMaskResolver.Resolve(mech, Palette);

        // The arm reports IsDestroyed through its DamageTransferPart; the torso itself is only darkened, never blackened.
        result.BlackenedPartIds.ShouldBe([102]);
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

        result.BlackenedPartIds.ShouldNotContain(17);
        result.BlackenedPartIds.ShouldNotContain(34);
        result.BlackenedPartIds.ShouldNotContain(51);
    }

    [Fact]
    public void Resolve_IsCaseInsensitive_AndIgnoresUnknownNames()
    {
        var (mech, leftArm, _, _, _, _) = CreateMech();
        leftArm.BlowOff();
        var palette = new Dictionary<string, int> { ["leftarm"] = 7, ["UnknownPart"] = 9 };

        var result = DestroyedPartMaskResolver.Resolve(mech, palette);

        result.BlackenedPartIds.ShouldBe([7]);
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

    private static readonly Dictionary<string, int> DamagePalette = new()
    {
        ["Head"] = 8,
        ["LeftTorso"] = 17,
        ["CenterTorso"] = 34,
        ["RightTorso"] = 51,
        ["LeftArm"] = 102,
        ["RightArm"] = 119,
        ["LeftLeg"] = 153,
        ["RightLeg"] = 170
    };

    private static (Mech Mech, Head Head, CenterTorso CenterTorso, SideTorso LeftTorso, SideTorso RightTorso,
        Arm LeftArm, Arm RightArm, Leg LeftLeg, Leg RightLeg) CreateDamageMech(
        int armor = 4,
        int rearArmor = 2,
        int structure = 2)
    {
        var head = new Head("Head", armor, structure);
        var centerTorso = new CenterTorso("CenterTorso", armor, rearArmor, structure);
        var leftTorso = new SideTorso("LeftTorso", PartLocation.LeftTorso, armor, rearArmor, structure);
        var rightTorso = new SideTorso("RightTorso", PartLocation.RightTorso, armor, rearArmor, structure);
        var leftArm = new Arm("LeftArm", PartLocation.LeftArm, armor, structure);
        var rightArm = new Arm("RightArm", PartLocation.RightArm, armor, structure);
        var leftLeg = new Leg("LeftLeg", PartLocation.LeftLeg, armor, structure);
        var rightLeg = new Leg("RightLeg", PartLocation.RightLeg, armor, structure);

        var mech = new Mech("Atlas", "AS7-D", 100,
            [head, centerTorso, leftTorso, rightTorso, leftArm, rightArm, leftLeg, rightLeg]);

        return (mech, head, centerTorso, leftTorso, rightTorso, leftArm, rightArm, leftLeg, rightLeg);
    }

    [Fact]
    public void ResolveDamage_ReturnsNone_ForAPristineUnit_InBothViews()
    {
        var (mech, _, _, _, _, _, _, _, _) = CreateDamageMech();

        var front = DestroyedPartMaskResolver.ResolveDamage(mech, DamagePalette, UnitDamageView.Front);
        var rear = DestroyedPartMaskResolver.ResolveDamage(mech, DamagePalette, UnitDamageView.Rear);

        front.HasEffects.ShouldBeFalse();
        rear.HasEffects.ShouldBeFalse();
    }

    [Fact]
    public void ResolveDamage_DarkensSurvivingLocation_ByLostArmorAndStructure_OverCombinedMaxima()
    {
        var (mech, _, _, _, _, leftArm, _, _, _) = CreateDamageMech(armor: 4, structure: 2);
        leftArm.ApplyDamage(2, HitDirection.Front);

        var result = DestroyedPartMaskResolver.ResolveDamage(mech, DamagePalette, UnitDamageView.Front);

        result.BlackenedPartIds.ShouldBeEmpty();
        result.DamageByPartId[102].ShouldBe(2.0 / 6.0, 0.0001);
    }

    [Fact]
    public void ResolveDamage_IncludesStructureLoss_InTheIntensity()
    {
        var (mech, _, centerTorso, _, _, _, _, _, _) = CreateDamageMech(armor: 4, structure: 2);
        centerTorso.ApplyDamage(5, HitDirection.Front);

        var result = DestroyedPartMaskResolver.ResolveDamage(mech, DamagePalette, UnitDamageView.Front);

        result.DamageByPartId[34].ShouldBe(5.0 / 6.0, 0.0001);
    }

    [Fact]
    public void ResolveDamage_RearView_UsesRearTorsoArmor_FrontViewIgnoresRearOnlyDamage()
    {
        var (mech, _, centerTorso, _, _, _, _, _, _) = CreateDamageMech(armor: 10, rearArmor: 5, structure: 4);
        centerTorso.ApplyDamage(2, HitDirection.Rear);

        var front = DestroyedPartMaskResolver.ResolveDamage(mech, DamagePalette, UnitDamageView.Front);
        var rear = DestroyedPartMaskResolver.ResolveDamage(mech, DamagePalette, UnitDamageView.Rear);

        front.HasEffects.ShouldBeFalse();
        rear.DamageByPartId[34].ShouldBe(2.0 / 9.0, 0.0001);
    }

    [Fact]
    public void ResolveDamage_RearView_UsesFrontArmor_ForNonTorsoLocations()
    {
        var (mech, _, _, _, _, leftArm, _, _, _) = CreateDamageMech(armor: 4, rearArmor: 2, structure: 2);
        leftArm.ApplyDamage(1, HitDirection.Front);

        var result = DestroyedPartMaskResolver.ResolveDamage(mech, DamagePalette, UnitDamageView.Rear);

        result.DamageByPartId[102].ShouldBe(1.0 / 6.0, 0.0001);
    }

    [Fact]
    public void ResolveDamage_BlackensDestroyedLimbs_AndDoesNotTintThem()
    {
        var (mech, _, _, _, _, leftArm, rightArm, leftLeg, rightLeg) = CreateDamageMech();
        leftArm.BlowOff().ShouldBeTrue();
        rightArm.BlowOff().ShouldBeTrue();
        leftLeg.ApplyDamage(100, HitDirection.Front);
        rightLeg.ApplyDamage(100, HitDirection.Front);

        var result = DestroyedPartMaskResolver.ResolveDamage(mech, DamagePalette, UnitDamageView.Front);

        result.BlackenedPartIds.ShouldBe([102, 119, 153, 170]);
        result.DamageByPartId.ShouldNotContainKey(102);
        result.DamageByPartId.ShouldNotContainKey(119);
        result.DamageByPartId.ShouldNotContainKey(153);
        result.DamageByPartId.ShouldNotContainKey(170);
    }

    [Fact]
    public void ResolveDamage_DarkensDestroyedHeadAndTorsoAtFullIntensity_InsteadOfHidingThem()
    {
        var (mech, head, centerTorso, _, _, _, _, _, _) = CreateDamageMech();
        head.ApplyDamage(100, HitDirection.Front);
        centerTorso.ApplyDamage(100, HitDirection.Front);

        var result = DestroyedPartMaskResolver.ResolveDamage(mech, DamagePalette, UnitDamageView.Front);

        result.BlackenedPartIds.ShouldNotContain(8);
        result.BlackenedPartIds.ShouldNotContain(34);
        result.DamageByPartId[8].ShouldBe(1.0);
        result.DamageByPartId[34].ShouldBe(1.0);
    }

    [Fact]
    public void ResolveDamage_BlackensTheArm_WhenItsSideTorsoIsDestroyed()
    {
        var (mech, _, _, leftTorso, _, leftArm, _, _, _) = CreateDamageMech(armor: 1, structure: 1);
        leftTorso.ApplyDamage(2, HitDirection.Front);

        var result = DestroyedPartMaskResolver.ResolveDamage(mech, DamagePalette, UnitDamageView.Front);

        result.BlackenedPartIds.ShouldBe([102]);
        result.DamageByPartId[17].ShouldBe(1.0);
        leftArm.IsDestroyed.ShouldBeTrue();
    }

    [Fact]
    public void ResolveDamage_IgnoresPaletteLocationsThatAreAbsent()
    {
        var (mech, head, _, _, _, _, _, _, _) = CreateDamageMech();
        head.ApplyDamage(100, HitDirection.Front);
        var limbsOnly = new Dictionary<string, int>
        {
            ["LeftArm"] = 102,
            ["RightArm"] = 119,
            ["LeftLeg"] = 153,
            ["RightLeg"] = 170
        };

        var result = DestroyedPartMaskResolver.ResolveDamage(mech, limbsOnly, UnitDamageView.Front);

        result.HasEffects.ShouldBeFalse();
    }

    [Fact]
    public void ResolveDamage_ReturnsNone_WhenPaletteIsEmpty()
    {
        var (mech, _, _, _, _, leftArm, _, _, _) = CreateDamageMech();
        leftArm.BlowOff();

        var result = DestroyedPartMaskResolver.ResolveDamage(
            mech, new Dictionary<string, int>(), UnitDamageView.Front);

        result.ShouldBe(UnitDamageMaskState.None);
    }

    [Fact]
    public void HasDamage_TracksPartDamageAndDestruction()
    {
        var (mech, _, centerTorso, _, _, _, _, _, _) = CreateDamageMech();

        DestroyedPartMaskResolver.HasDamage(mech).ShouldBeFalse();

        centerTorso.ApplyDamage(1, HitDirection.Rear);
        DestroyedPartMaskResolver.HasDamage(mech).ShouldBeTrue();

        var (blownOffMech, _, _, _, _, leftArm, _, _, _) = CreateDamageMech();
        leftArm.BlowOff();
        DestroyedPartMaskResolver.HasDamage(blownOffMech).ShouldBeTrue();
    }

    [Fact]
    public void HasDamage_ReturnsFalse_ForAUnitWithoutParts()
    {
        var unit = Substitute.For<IUnit>();
        unit.Parts.Returns(new Dictionary<PartLocation, UnitPart>());

        DestroyedPartMaskResolver.HasDamage(unit).ShouldBeFalse();
    }
}
