using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Game;
using Shouldly;

namespace Sanet.MakaMek.Core.Tests.Data.Game.Commands.Server;

public class GameServerConfigUpdatedCommandTests
{
    private readonly ILocalizationService _localizationService = Substitute.For<ILocalizationService>();
    private readonly IGame _game = Substitute.For<IGame>();

    [Fact]
    public void Render_ShouldReturnTheLocalizedConfigUpdatedMessage()
    {
        _localizationService.GetString("Command_GameServerConfigUpdated")
            .Returns("Server configuration updated.");
        var command = new GameServerConfigUpdatedCommand
        {
            GameOriginId = Guid.NewGuid(),
            Config = new GameServerConfig { MaxBattleValuePerPlayer = 4000 }
        };

        var result = command.Render(_localizationService, _game);

        result.ShouldBe("Server configuration updated.");
        _localizationService.Received(1).GetString("Command_GameServerConfigUpdated");
    }
}
