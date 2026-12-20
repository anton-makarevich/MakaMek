using Sanet.MakaMek.Map.Generators;
using Shouldly;

namespace Sanet.MakaMek.Map.Tests.Generators;

public class PatchGeneratorTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_WithWidthLessThan1_ThrowsArgumentOutOfRangeException(int width)
    {
        var ex = Should.Throw<ArgumentOutOfRangeException>(() => new PatchGenerator(width, 5, new Random(1)));

        ex.ParamName.ShouldBe("width");
        ex.Message.ShouldStartWith("Width must be at least 1.");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_WithHeightLessThan1_ThrowsArgumentOutOfRangeException(int height)
    {
        var ex = Should.Throw<ArgumentOutOfRangeException>(() => new PatchGenerator(5, height, new Random(1)));

        ex.ParamName.ShouldBe("height");
        ex.Message.ShouldStartWith("Height must be at least 1.");
    }
}
