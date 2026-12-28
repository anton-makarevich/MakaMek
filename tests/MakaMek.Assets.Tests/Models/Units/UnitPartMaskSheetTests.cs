using Sanet.MakaMek.Assets.Models.Units;
using Shouldly;

namespace Sanet.MakaMek.Assets.Tests.Models.Units;

public class UnitPartMaskSheetTests
{
    private static UnitPartMaskSheet CreateSheet(
        int cellWidth = 16,
        int cellHeight = 18,
        int padding = 2,
        Dictionary<string, UnitPartMaskAnimation>? animations = null,
        UnitPartMaskCell? staticCell = null) =>
        new()
        {
            CellWidth = cellWidth,
            CellHeight = cellHeight,
            Padding = padding,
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

    [Fact]
    public void IsValid_IsFalse_WhenTheAnimationsAreNull()
    {
        var sheet = new UnitPartMaskSheet
        {
            CellWidth = 16,
            CellHeight = 18,
            Padding = 2,
            Animations = null!
        };

        sheet.IsValid.ShouldBeFalse();
    }
}
