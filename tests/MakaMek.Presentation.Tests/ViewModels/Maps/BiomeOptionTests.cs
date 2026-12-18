using Sanet.MakaMek.Presentation.ViewModels.Maps;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels.Maps;

public class BiomeOptionTests
{
    [Theory]
    [InlineData("makamek.biomes.grasslands", "Grasslands", true)]
    [InlineData("makamek.biomes.desert", "Desert", false)]
    public void ToString_ReturnsDisplayName(string id, string name, bool isAvailable)
    {
        var sut = new BiomeOption(id, name, isAvailable);

        sut.ToString().ShouldBe(name);
    }
}
