using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.Map.Models;
using Shouldly;

namespace Sanet.MakaMek.Core.Tests.Models.Units.Mechs;

public class MechProneMovementExtensionsTests
{
    [Fact]
    public void GetProneRotationPaths_ForAnUndeployedMech_ReturnsNoPaths()
    {
        var mech = CreateMech();

        var paths = mech.GetProneRotationPaths(3);

        paths.ShouldBeEmpty();
    }

    [Fact]
    public void GetProneRotationPaths_ForADeployedMech_ReturnsBothDirectionsWithCosts()
    {
        var mech = CreateMech();
        mech.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);

        var paths = mech.GetProneRotationPaths(2);

        paths[HexDirection.TopRight].TotalCost.ShouldBe(1);
        paths[HexDirection.TopLeft].TotalCost.ShouldBe(1);
        paths[HexDirection.BottomRight].TotalCost.ShouldBe(2);
        paths[HexDirection.BottomLeft].TotalCost.ShouldBe(2);
        paths.ContainsKey(HexDirection.Bottom).ShouldBeFalse("the opposite facing needs 3 steps");
    }

    private static Mech CreateMech()
    {
        var rulesProvider = new TotalWarfareRulesProvider();
        return new MechFactory(
                rulesProvider,
                new ClassicBattletechComponentProvider(),
                Substitute.For<ILocalizationService>())
            .Create(MechFactoryTests.CreateDummyMechData());
    }
}
