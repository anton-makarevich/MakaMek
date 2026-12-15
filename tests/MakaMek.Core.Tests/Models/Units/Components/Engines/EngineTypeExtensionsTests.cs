using Sanet.MakaMek.Core.Models.Units.Components.Engines;
using Shouldly;

namespace Sanet.MakaMek.Core.Tests.Models.Units.Components.Engines;

public class EngineTypeExtensionsTests
{
    [Theory]
    [InlineData(EngineType.Fusion, 1.0)]
    [InlineData(EngineType.Compact, 1.0)]
    [InlineData(EngineType.ICE, 1.0)]
    [InlineData(EngineType.Light, 0.75)]
    [InlineData(EngineType.XLFusion, 0.5)]
    public void GetBattleValueModifier_ReturnsExpectedModifier(
        EngineType engineType,
        double expectedModifier)
    {
        engineType.GetBattleValueModifier().ShouldBe((decimal)expectedModifier);
    }

    [Fact]
    public void GetBattleValueModifier_ThrowsForUnsupportedEngineType()
    {
        var engineType = (EngineType)999;

        Should.Throw<ArgumentOutOfRangeException>(
            () => engineType.GetBattleValueModifier());
    }
}
