using Sanet.MakaMek.Assets.Models.Units;
using Shouldly;

namespace Sanet.MakaMek.Assets.Tests.Models.Units;

public class UnitPreviewSheetTests
{
    private static UnitPreviewSheet CreateSheet(
        int canvasWidth = 128,
        int canvasHeight = 128,
        int x = 23,
        int y = 12,
        int width = 82,
        int height = 108) => new()
    {
        Version = 1,
        Canvas = new UnitPreviewCanvas { Width = canvasWidth, Height = canvasHeight },
        UnitRect = new UnitPreviewRect { X = x, Y = y, Width = width, Height = height },
        Pivot = new UnitPreviewPoint { X = 64, Y = 120 },
        ColorSpace = "luminance"
    };

    [Fact]
    public void IsValid_IsTrue_ForAMeasuredRectInsideTheCanvas()
    {
        CreateSheet().IsValid.ShouldBeTrue();
    }

    [Fact]
    public void IsValid_IsTrue_WhenTheRectFillsTheCanvas()
    {
        CreateSheet(x: 0, y: 0, width: 128, height: 128).IsValid.ShouldBeTrue();
    }

    [Fact]
    public void IsValid_IsFalse_WithoutACanvas()
    {
        (CreateSheet() with { Canvas = null }).IsValid.ShouldBeFalse();
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(10, 0)]
    public void IsValid_IsFalse_ForADegenerateCanvas(int width, int height)
    {
        CreateSheet(canvasWidth: width, canvasHeight: height).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void IsValid_IsFalse_WithoutAUnitRect()
    {
        (CreateSheet() with { UnitRect = null }).IsValid.ShouldBeFalse();
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(10, 0)]
    public void IsValid_IsFalse_ForADegenerateUnitRect(int width, int height)
    {
        CreateSheet(width: width, height: height).IsValid.ShouldBeFalse();
    }

    [Theory]
    [InlineData(-1, 0, 10, 10)]
    [InlineData(0, -1, 10, 10)]
    [InlineData(120, 0, 10, 10)]
    [InlineData(0, 120, 10, 10)]
    [InlineData(int.MaxValue, 0, 1, 1)]
    [InlineData(0, int.MaxValue, 1, 1)]
    public void IsValid_IsFalse_WhenTheRectIsOutsideTheCanvas(int x, int y, int width, int height)
    {
        CreateSheet(x: x, y: y, width: width, height: height).IsValid.ShouldBeFalse();
    }
}
