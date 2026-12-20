using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests;

public class HexRenderConfigurationTests
{
    [Fact]
    public void Default_ReturnsTrueForShowLabelsAndShowOutline()
    {
        // Act & Assert
        var sut = HexRenderConfiguration.Default;
        sut.ShowLabels.ShouldBeTrue();
        sut.ShowOutline.ShouldBeTrue();
        sut.ShowHighlightLabels.ShouldBeFalse();
    }
}