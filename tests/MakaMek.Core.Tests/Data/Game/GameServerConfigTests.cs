using Shouldly;
using Sanet.MakaMek.Core.Data.Game;

namespace Sanet.MakaMek.Core.Tests.Data.Game;

public class GameServerConfigTests
{
    [Fact]
    public void Default_ShouldReturnUnlimitedConfig()
    {
        var result = GameServerConfig.Default;

        result.ShouldBeSameAs(GameServerConfig.Unlimited);
        result.MaxBattleValuePerPlayer.ShouldBeNull();
    }
}
