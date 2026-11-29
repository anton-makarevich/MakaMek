using Sanet.MakaMek.Assets.Models.Units;
using Shouldly;

namespace Sanet.MakaMek.Assets.Tests.Models.Units;

public class UnitPartMaskSheetTests
{
    private static UnitPartMaskSheet CreateSheet(
        int cellWidth = 16,
        int cellHeight = 18,
        int padding = 2,
        Dictionary<string, int>? palette = null,
        Dictionary<string, UnitPartMaskAnimation>? animations = null,
        UnitPartMaskCell? staticCell = null) =>
        new()
        {
            CellWidth = cellWidth,
            CellHeight = cellHeight,
            Padding = padding,
            Palette = palette ?? new Dictionary<string, int>
            {
                ["LeftArm"] = 102,
                ["RightArm"] = 119,
                ["LeftLeg"] = 153,
                ["RightLeg"] = 170
            },
            Animations = animations ?? new Dictionary<string, UnitPartMaskAnimation>
            {
                ["Walk"] = new() { Row = 0, Frames = 2 }
            },
            Static = staticCell
        };

    [Fact]
    public void IsValid_IsTrue_ForAnAnimatedSheet()
    {
        CreateSheet().IsValid.ShouldBeTrue();
    }

    [Fact]
    public void IsValid_IsTrue_ForAStaticOnlySheet()
    {
        CreateSheet(animations: [], staticCell: new UnitPartMaskCell { X = 2, Y = 2, Width = 16, Height = 18 })
            .IsValid.ShouldBeTrue();
    }

    [Fact]
    public void IsValid_IsFalse_WithoutAnimationsOrStaticCell()
    {
        CreateSheet(animations: []).IsValid.ShouldBeFalse();
    }

    [Theory]
    [InlineData(0, 18, 2)]
    [InlineData(16, 0, 2)]
    [InlineData(16, 18, -1)]
    public void IsValid_IsFalse_WhenCellGeometryIsInvalid(int cellWidth, int cellHeight, int padding)
    {
        CreateSheet(cellWidth, cellHeight, padding).IsValid.ShouldBeFalse();
    }

    [Theory]
    [InlineData("LeftArm")]
    [InlineData("RightArm")]
    [InlineData("LeftLeg")]
    [InlineData("RightLeg")]
    public void IsValid_IsFalse_WhenARequiredLimbIsMissing(string missing)
    {
        var palette = new Dictionary<string, int>
        {
            ["LeftArm"] = 102,
            ["RightArm"] = 119,
            ["LeftLeg"] = 153,
            ["RightLeg"] = 170
        };
        palette.Remove(missing);

        CreateSheet(palette: palette).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void IsValid_IsCaseInsensitive_ForPaletteNames()
    {
        var palette = new Dictionary<string, int>
        {
            ["leftarm"] = 102,
            ["RIGHTARM"] = 119,
            ["LeftLeg"] = 153,
            ["rightleg"] = 170
        };

        CreateSheet(palette: palette).IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(256)]
    public void IsValid_IsFalse_WhenAPaletteIdIsNotAByte(int id)
    {
        var palette = new Dictionary<string, int>
        {
            ["LeftArm"] = id,
            ["RightArm"] = 119,
            ["LeftLeg"] = 153,
            ["RightLeg"] = 170
        };

        CreateSheet(palette: palette).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void IsValid_IsFalse_WhenThePaletteIsEmpty()
    {
        CreateSheet(palette: []).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void IsValid_IsFalse_WhenThePaletteIsNull()
    {
        var sheet = CreateSheet() with { Palette = null! };

        sheet.IsValid.ShouldBeFalse();
    }

    [Fact]
    public void IsValid_IsFalse_WhenTheAnimationsAreNull()
    {
        var sheet = CreateSheet() with { Animations = null! };

        sheet.IsValid.ShouldBeFalse();
    }

    [Fact]
    public void IsValid_IsFalse_WhenTwoPartsShareAPaletteId()
    {
        var palette = new Dictionary<string, int>
        {
            ["LeftArm"] = 102,
            ["RightArm"] = 102,
            ["LeftLeg"] = 153,
            ["RightLeg"] = 170
        };

        CreateSheet(palette: palette).IsValid.ShouldBeFalse();
    }
}
