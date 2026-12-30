using Sanet.MakaMek.Presentation.Models.Assets;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.Models.Assets;

public class DestroyedPartMaskStateTests
{
    [Fact]
    public void Equals_ReturnsTrue_ForSameInstance()
    {
        var state = new DestroyedPartMaskState(5, [102, 170]);

        state.Equals(state).ShouldBeTrue();
        state.Equals((object)state).ShouldBeTrue();
    }

    [Fact]
    public void Equals_AndGetHashCode_CompareSignatureAndBlackenedPartIdsStructurally()
    {
        var first = new DestroyedPartMaskState(5, [102, 170]);
        var second = new DestroyedPartMaskState(5, [102, 170]);

        first.Equals(second).ShouldBeTrue();
        first.Equals((object)second).ShouldBeTrue();
        first.GetHashCode().ShouldBe(second.GetHashCode());
        first.HasBlackenedParts.ShouldBeTrue();
    }

    [Theory]
    [InlineData(5, new[] { 102, 170 }, 6, new[] { 102, 170 })]
    [InlineData(5, new[] { 102, 170 }, 5, new[] { 102 })]
    [InlineData(5, new[] { 102, 170 }, 5, new[] { 102, 153 })]
    public void Equals_ReturnsFalse_WhenSignatureOrBlackenedPartIdsDiffer(
        int firstSignature, int[] firstIds, int otherSignature, int[] otherIds)
    {
        var first = new DestroyedPartMaskState(firstSignature, firstIds);
        var other = new DestroyedPartMaskState(otherSignature, otherIds);

        first.Equals(other).ShouldBeFalse();
        first.Equals((object)other).ShouldBeFalse();
        other.Equals(first).ShouldBeFalse();
    }

    [Fact]
    public void Equals_ReturnsFalse_ForNullAndUnrelatedObjects()
    {
        var state = new DestroyedPartMaskState(1, [102]);

        state.Equals((DestroyedPartMaskState?)null).ShouldBeFalse();
        state.Equals((object?)null).ShouldBeFalse();
        state.Equals("102").ShouldBeFalse();
    }
}
