using Sanet.MakaMek.Assets.Models.Units;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.Models.Combat;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.Models.Combat;

public class UnitAttackGeometryTests
{
    [Fact]
    public void HasPartRects_IsTrue_WhenThePackageShippedPartRects()
    {
        var geometry = new UnitAttackGeometry(
            new HexCoordinates(0, 0),
            84,
            86,
            new Dictionary<string, UnitPartMaskCell>
            {
                [nameof(PartLocation.CenterTorso)] = new()
                {
                    X = 40,
                    Y = 30,
                    Width = 20,
                    Height = 20
                }
            },
            0);

        geometry.HasPartRects.ShouldBeTrue();
    }

    [Fact]
    public void HasPartRects_IsFalse_WhenThePackageHasNoPartRects()
    {
        var geometry = new UnitAttackGeometry(
            new HexCoordinates(0, 0),
            84,
            86,
            new Dictionary<string, UnitPartMaskCell>(),
            0);

        geometry.HasPartRects.ShouldBeFalse();
    }
}
