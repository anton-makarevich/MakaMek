using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Presentation.Models.Assets;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.Models.Assets;

public class UnitDamageMaskResolverTests
{
    private static readonly Dictionary<string, int> Palette = new()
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
        Arm LeftArm, Arm RightArm, Leg LeftLeg, Leg RightLeg) CreateMech(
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
    public void Resolve_ReturnsNone_ForAPristineUnit_InBothViews()
    {
        var (mech, _, _, _, _, _, _, _, _) = CreateMech();

        var front = UnitDamageMaskResolver.Resolve(
            UnitDamageSnapshot.Capture(mech), Palette, UnitDamageView.Front);
        var rear = UnitDamageMaskResolver.Resolve(
            UnitDamageSnapshot.Capture(mech), Palette, UnitDamageView.Rear);

        front.HasEffects.ShouldBeFalse();
        rear.HasEffects.ShouldBeFalse();
    }

    [Fact]
    public void Resolve_DarkensSurvivingLocation_ByLostArmorAndStructure_OverCombinedMaxima()
    {
        var (mech, _, _, _, _, leftArm, _, _, _) = CreateMech(armor: 4, structure: 2);
        leftArm.ApplyDamage(2, HitDirection.Front);

        var result = UnitDamageMaskResolver.Resolve(
            UnitDamageSnapshot.Capture(mech), Palette, UnitDamageView.Front);

        result.HiddenPartIds.ShouldBeEmpty();
        result.DamageByPartId[102].ShouldBe(2.0 / 6.0, 0.0001);
    }

    [Fact]
    public void Resolve_IncludesStructureLoss_InTheIntensity()
    {
        var (mech, _, centerTorso, _, _, _, _, _, _) = CreateMech(armor: 4, structure: 2);
        centerTorso.ApplyDamage(5, HitDirection.Front);

        var result = UnitDamageMaskResolver.Resolve(
            UnitDamageSnapshot.Capture(mech), Palette, UnitDamageView.Front);

        result.DamageByPartId[34].ShouldBe(5.0 / 6.0, 0.0001);
    }

    [Fact]
    public void Resolve_RearView_UsesRearTorsoArmor_FrontViewIgnoresRearOnlyDamage()
    {
        var (mech, _, centerTorso, _, _, _, _, _, _) = CreateMech(armor: 10, rearArmor: 5, structure: 4);
        centerTorso.ApplyDamage(2, HitDirection.Rear);
        var snapshot = UnitDamageSnapshot.Capture(mech);

        var front = UnitDamageMaskResolver.Resolve(snapshot, Palette, UnitDamageView.Front);
        var rear = UnitDamageMaskResolver.Resolve(snapshot, Palette, UnitDamageView.Rear);

        front.HasEffects.ShouldBeFalse();
        rear.DamageByPartId[34].ShouldBe(2.0 / 9.0, 0.0001);
    }

    [Fact]
    public void Resolve_RearView_UsesFrontArmor_ForNonTorsoLocations()
    {
        var (mech, _, _, _, _, leftArm, _, _, _) = CreateMech(armor: 4, rearArmor: 2, structure: 2);
        leftArm.ApplyDamage(1, HitDirection.Front);

        var result = UnitDamageMaskResolver.Resolve(
            UnitDamageSnapshot.Capture(mech), Palette, UnitDamageView.Rear);

        result.DamageByPartId[102].ShouldBe(1.0 / 6.0, 0.0001);
    }

    [Fact]
    public void Resolve_TreatsZeroCombinedMaximum_AsNoMeasurableDamage()
    {
        var snapshot = new UnitDamageSnapshot(
        [
            new UnitPartDamage(
                PartLocation.LeftArm,
                IsDestroyed: false,
                CurrentArmor: 0,
                MaxArmor: 0,
                CurrentRearArmor: 0,
                MaxRearArmor: 0,
                CurrentStructure: 0,
                MaxStructure: 0)
        ]);

        var result = UnitDamageMaskResolver.Resolve(snapshot, Palette, UnitDamageView.Front);

        result.HasEffects.ShouldBeFalse();
    }

    [Fact]
    public void Resolve_HidesDestroyedLimbs_AndDoesNotDarkenThem()
    {
        var (mech, _, _, _, _, leftArm, rightArm, leftLeg, rightLeg) = CreateMech();
        leftArm.BlowOff().ShouldBeTrue();
        rightArm.BlowOff().ShouldBeTrue();
        leftLeg.ApplyDamage(100, HitDirection.Front);
        rightLeg.ApplyDamage(100, HitDirection.Front);

        var result = UnitDamageMaskResolver.Resolve(
            UnitDamageSnapshot.Capture(mech), Palette, UnitDamageView.Front);

        result.HiddenPartIds.ShouldBe([102, 119, 153, 170]);
        result.DamageByPartId.ShouldNotContainKey(102);
        result.DamageByPartId.ShouldNotContainKey(119);
        result.DamageByPartId.ShouldNotContainKey(153);
        result.DamageByPartId.ShouldNotContainKey(170);
    }

    [Fact]
    public void Resolve_DarkensDestroyedHeadAndTorsoAtFullIntensity_InsteadOfHidingThem()
    {
        var (mech, head, centerTorso, _, _, _, _, _, _) = CreateMech();
        head.ApplyDamage(100, HitDirection.Front);
        centerTorso.ApplyDamage(100, HitDirection.Front);

        var result = UnitDamageMaskResolver.Resolve(
            UnitDamageSnapshot.Capture(mech), Palette, UnitDamageView.Front);

        result.HiddenPartIds.ShouldNotContain(8);
        result.HiddenPartIds.ShouldNotContain(34);
        result.DamageByPartId[8].ShouldBe(1.0);
        result.DamageByPartId[34].ShouldBe(1.0);
    }

    [Fact]
    public void Resolve_HidesTheArm_WhenItsSideTorsoIsDestroyed()
    {
        var (mech, _, _, leftTorso, _, leftArm, _, _, _) = CreateMech(armor: 1, structure: 1);
        leftTorso.ApplyDamage(2, HitDirection.Front);

        var result = UnitDamageMaskResolver.Resolve(
            UnitDamageSnapshot.Capture(mech), Palette, UnitDamageView.Front);

        result.HiddenPartIds.ShouldBe([102]);
        result.DamageByPartId[17].ShouldBe(1.0);
        leftArm.IsDestroyed.ShouldBeTrue();
    }

    [Fact]
    public void Resolve_IgnoresPaletteLocationsThatAreAbsent()
    {
        var (mech, head, _, _, _, _, _, _, _) = CreateMech();
        head.ApplyDamage(100, HitDirection.Front);
        var limbsOnly = new Dictionary<string, int>
        {
            ["LeftArm"] = 102,
            ["RightArm"] = 119,
            ["LeftLeg"] = 153,
            ["RightLeg"] = 170
        };

        var result = UnitDamageMaskResolver.Resolve(
            UnitDamageSnapshot.Capture(mech), limbsOnly, UnitDamageView.Front);

        result.HasEffects.ShouldBeFalse();
    }

    [Fact]
    public void Resolve_ReturnsNone_WhenPaletteIsEmpty()
    {
        var (mech, _, _, _, _, leftArm, _, _, _) = CreateMech();
        leftArm.BlowOff();

        var result = UnitDamageMaskResolver.Resolve(
            UnitDamageSnapshot.Capture(mech), new Dictionary<string, int>(), UnitDamageView.Front);

        result.ShouldBe(UnitDamageMaskState.None);
    }
}
