using NSubstitute;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Presentation.Models.Assets;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.Models.Assets;

public class UnitDamageSnapshotTests
{
    private static (Mech Mech, CenterTorso CenterTorso, Arm LeftArm) CreateMech()
    {
        var head = new Head("Head", 1, 1);
        var centerTorso = new CenterTorso("CenterTorso", 4, 2, 2);
        var leftTorso = new SideTorso("LeftTorso", PartLocation.LeftTorso, 1, 0, 1);
        var rightTorso = new SideTorso("RightTorso", PartLocation.RightTorso, 1, 0, 1);
        var leftArm = new Arm("LeftArm", PartLocation.LeftArm, 2, 1);
        var rightArm = new Arm("RightArm", PartLocation.RightArm, 1, 1);
        var leftLeg = new Leg("LeftLeg", PartLocation.LeftLeg, 1, 1);
        var rightLeg = new Leg("RightLeg", PartLocation.RightLeg, 1, 1);

        var mech = new Mech("Atlas", "AS7-D", 100,
            [head, centerTorso, leftTorso, rightTorso, leftArm, rightArm, leftLeg, rightLeg]);
        return (mech, centerTorso, leftArm);
    }

    [Fact]
    public void Capture_IsPristine_ForAnUndamagedUnit()
    {
        var (mech, _, _) = CreateMech();

        var snapshot = UnitDamageSnapshot.Capture(mech);

        snapshot.IsPristine.ShouldBeTrue();
        snapshot.Parts.Count.ShouldBe(8);
        snapshot.ShouldBe(UnitDamageSnapshot.Capture(mech));
        snapshot.GetHashCode().ShouldBe(UnitDamageSnapshot.Capture(mech).GetHashCode());
    }

    [Fact]
    public void Capture_IsEmpty_ForAUnitWithoutParts()
    {
        var unit = NSubstitute.Substitute.For<IUnit>();

        var snapshot = UnitDamageSnapshot.Capture(unit);

        snapshot.Parts.ShouldBeEmpty();
        snapshot.IsPristine.ShouldBeTrue();
        snapshot.ShouldBe(UnitDamageSnapshot.Empty);
    }

    [Fact]
    public void Capture_TracksFrontArmorStructureAndRearArmorChangesInEquality()
    {
        var (mech, centerTorso, leftArm) = CreateMech();
        var pristine = UnitDamageSnapshot.Capture(mech);

        leftArm.ApplyDamage(1, HitDirection.Front);
        var frontDamaged = UnitDamageSnapshot.Capture(mech);

        centerTorso.ApplyDamage(1, HitDirection.Rear);
        var rearDamaged = UnitDamageSnapshot.Capture(mech);

        pristine.IsPristine.ShouldBeTrue();
        frontDamaged.IsPristine.ShouldBeFalse();
        rearDamaged.IsPristine.ShouldBeFalse();
        frontDamaged.ShouldNotBe(pristine);
        rearDamaged.ShouldNotBe(frontDamaged);
        rearDamaged.ShouldBe(UnitDamageSnapshot.Capture(mech));
    }

    [Fact]
    public void Capture_DoesNotChange_WhenTheUnitIsDamagedAfterwards()
    {
        var (mech, _, leftArm) = CreateMech();
        var snapshot = UnitDamageSnapshot.Capture(mech);

        leftArm.BlowOff();

        snapshot.IsPristine.ShouldBeTrue();
        snapshot.Parts.ShouldAllBe(part => !part.IsDestroyed);
        UnitDamageSnapshot.Capture(mech).ShouldNotBe(snapshot);
    }

    [Fact]
    public void Capture_IncludesOnlyMappedParts_WhenUnitHasPartialPartSet()
    {
        var leftArm = new Arm("LeftArm", PartLocation.LeftArm, 2, 1);
        var unit = NSubstitute.Substitute.For<IUnit>();
        unit.Parts.Returns(new Dictionary<PartLocation, UnitPart>
        {
            [PartLocation.LeftArm] = leftArm
        });

        var snapshot = UnitDamageSnapshot.Capture(unit);

        snapshot.Parts.Count.ShouldBe(1);
        snapshot.Parts[0].Location.ShouldBe(PartLocation.LeftArm);
        snapshot.Parts[0].MaxArmor.ShouldBe(2);
        snapshot.Parts[0].MaxStructure.ShouldBe(1);
        snapshot.IsPristine.ShouldBeTrue();
    }

    [Fact]
    public void Constructor_SortsPartsByLocation_AndComputesPristine()
    {
        var snapshot = new UnitDamageSnapshot(
        [
            new UnitPartDamage(PartLocation.RightLeg, false, 1, 1, 0, 0, 1, 1),
            new UnitPartDamage(PartLocation.Head, false, 1, 1, 0, 0, 1, 1),
            new UnitPartDamage(PartLocation.LeftArm, false, 1, 2, 0, 0, 1, 1)
        ]);

        snapshot.Parts.Select(part => part.Location)
            .ShouldBe([PartLocation.Head, PartLocation.LeftArm, PartLocation.RightLeg]);
        snapshot.IsPristine.ShouldBeFalse();
    }

    [Fact]
    public void GetChangeSignature_TracksArmorDamageAndDestruction()
    {
        var (mech, centerTorso, leftArm) = CreateMech();
        var pristine = UnitDamageSnapshot.GetChangeSignature(mech);

        centerTorso.ApplyDamage(1, HitDirection.Rear);
        var rearDamaged = UnitDamageSnapshot.GetChangeSignature(mech);
        rearDamaged.ShouldNotBe(pristine);

        leftArm.BlowOff();
        UnitDamageSnapshot.GetChangeSignature(mech).ShouldNotBe(rearDamaged);
    }

    [Fact]
    public void Equals_ComparesStructurally_ThroughObjectEquals()
    {
        var (mech, _, leftArm) = CreateMech();
        var first = UnitDamageSnapshot.Capture(mech);
        var copy = UnitDamageSnapshot.Capture(mech);

        leftArm.ApplyDamage(1, HitDirection.Front);
        var damaged = UnitDamageSnapshot.Capture(mech);

        first.Equals((object)copy).ShouldBeTrue();
        first.Equals((object)damaged).ShouldBeFalse();
        first.Equals((object?)null).ShouldBeFalse();
        first.Equals("not a snapshot").ShouldBeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GetChangeSignature_IsZero_ForAUnitWithoutParts(bool useEmptyDictionary)
    {
        var unit = NSubstitute.Substitute.For<IUnit>();
        if (useEmptyDictionary)
        {
            unit.Parts.Returns(new Dictionary<PartLocation, UnitPart>());
        }

        UnitDamageSnapshot.GetChangeSignature(unit).ShouldBe(0);
    }

    [Fact]
    public void Capture_IsEmpty_WhenNoPartHasAMappedLocation()
    {
        var unit = NSubstitute.Substitute.For<IUnit>();
        unit.Parts.Returns(new Dictionary<PartLocation, UnitPart>
        {
            [(PartLocation)99] = new Arm("Unknown", PartLocation.LeftArm, 2, 1)
        });

        var snapshot = UnitDamageSnapshot.Capture(unit);

        snapshot.ShouldBe(UnitDamageSnapshot.Empty);
        snapshot.IsPristine.ShouldBeTrue();
    }

    [Fact]
    public void Capture_TrimsUnmappedLocations_WithoutLeavingEmptySlots()
    {
        var leftArm = new Arm("LeftArm", PartLocation.LeftArm, 2, 1);
        var unit = NSubstitute.Substitute.For<IUnit>();
        unit.Parts.Returns(new Dictionary<PartLocation, UnitPart>
        {
            [PartLocation.LeftArm] = leftArm,
            [(PartLocation)99] = leftArm
        });
        var mappedOnlyUnit = NSubstitute.Substitute.For<IUnit>();
        mappedOnlyUnit.Parts.Returns(new Dictionary<PartLocation, UnitPart>
        {
            [PartLocation.LeftArm] = leftArm
        });

        var snapshot = UnitDamageSnapshot.Capture(unit);

        snapshot.Parts.Count.ShouldBe(1);
        snapshot.Parts[0].Location.ShouldBe(PartLocation.LeftArm);
        snapshot.IsPristine.ShouldBeTrue();
        snapshot.ShouldBe(UnitDamageSnapshot.Capture(mappedOnlyUnit));
        UnitDamageSnapshot.GetChangeSignature(unit)
            .ShouldBe(UnitDamageSnapshot.GetChangeSignature(mappedOnlyUnit));
    }

    [Fact]
    public void GetChangeSignature_IgnoresLocationsOutsideTheEnum()
    {
        var leftArm = new Arm("LeftArm", PartLocation.LeftArm, 2, 1);
        var unit = NSubstitute.Substitute.For<IUnit>();
        unit.Parts.Returns(new Dictionary<PartLocation, UnitPart>
        {
            [(PartLocation)99] = leftArm
        });
        var unitWithOtherUnmappedLocation = NSubstitute.Substitute.For<IUnit>();
        unitWithOtherUnmappedLocation.Parts.Returns(new Dictionary<PartLocation, UnitPart>
        {
            [(PartLocation)100] = leftArm
        });

        var signature = UnitDamageSnapshot.GetChangeSignature(unit);

        signature.ShouldNotBe(0);
        signature.ShouldBe(UnitDamageSnapshot.GetChangeSignature(unitWithOtherUnmappedLocation));
    }
}
