using Sanet.Localization;
using Sanet.MakaMek.TestHelpers;
using Sanet.MakaMek.Presentation.Models.Highlights;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.Models.Highlights;

public class AttackReachableHighlightTests
{
    private readonly ILocalizationService _localization = TestLocalizationService.Create();

    [Fact]
    public void ShouldHaveCorrectRenderOrder()
    {
        // Arrange & Act
        var sut = new AttackReachableHighlight([]);

        // Assert
        sut.RenderOrder.ShouldBe(1);
    }

    [Fact]
    public void ShouldHaveCorrectName()
    {
        // Arrange & Act
        var sut = new AttackReachableHighlight([]);

        // Assert
        sut.Name.ShouldBe(nameof(AttackReachableHighlight));
    }

    [Fact]
    public void Render_ShouldJoinWeaponNamesWithComma()
    {
        var sut = new AttackReachableHighlight(["PPC", "ML"]);

        sut.Render(_localization).ShouldBe("PPC, ML");
    }
}