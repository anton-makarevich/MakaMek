using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.TestHelpers;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.Models.Highlights;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.Models.Highlights;

public class MovementReachableHighlightTests
{
    private readonly ILocalizationService _localization = TestLocalizationService.Create();

    [Fact]
    public void ShouldHaveCorrectRenderOrder()
    {
        // Arrange & Act
        var sut = new MovementReachableHighlight(MovementType.Walk);

        // Assert
        sut.RenderOrder.ShouldBe(0);
    }

    [Fact]
    public void ShouldHaveCorrectName()
    {
        // Arrange & Act
        var sut = new MovementReachableHighlight(MovementType.Walk);

        // Assert
        sut.Name.ShouldBe(nameof(MovementReachableHighlight));
    }

    [Theory]
    [InlineData(MovementType.Walk)]
    [InlineData(MovementType.Run)]
    [InlineData(MovementType.Jump)]
    [InlineData((MovementType)0)]
    public void Render_ShouldReturnLocalizedMovementType(MovementType type)
    {
        var sut = new MovementReachableHighlight(type);

        sut.Render(_localization).ShouldBe(type.ToString());
    }

    [Fact]
    public void Render_ShouldResolveLocalizedMovementTypeText()
    {
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString("MovementType_Walk").Returns("Walking");
        var sut = new MovementReachableHighlight(MovementType.Walk);

        sut.Render(localization).ShouldBe("Walking");
    }
}