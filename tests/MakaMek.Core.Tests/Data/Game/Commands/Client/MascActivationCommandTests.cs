using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.TestHelpers;
using Shouldly;

namespace Sanet.MakaMek.Core.Tests.Data.Game.Commands.Client;

public class MascActivationCommandTests
{
    private readonly ILocalizationService _localizationService = TestLocalizationService.Create();
    private readonly IGame _game = Substitute.For<IGame>();
    private readonly Guid _gameId = Guid.NewGuid();
    private readonly Guid _playerId = Guid.NewGuid();
    private readonly Guid _unitId = Guid.NewGuid();
    private readonly DateTime _timestamp = new(2021, 1, 1);

    public MascActivationCommandTests()
    {
        var player = new Player(_playerId, "Player 1", PlayerControlType.Human);
        var mechData = MechFactoryTests.CreateDummyMechData();
        mechData.Id = _unitId;

        var mechFactory = new MechFactory(
            new TotalWarfareRulesProvider(),
            new ClassicBattletechComponentProvider(),
            _localizationService);
        player.AddUnit(mechFactory.Create(mechData));

        _game.Players.Returns(new List<IPlayer> { player });
    }

    private MascActivationCommand CreateCommand() => new()
    {
        GameOriginId = _gameId,
        PlayerId = _playerId,
        UnitId = _unitId,
        Timestamp = _timestamp
    };

    [Fact]
    public void Render_ShouldFormatPlayerAndUnitModel()
    {
        var command = CreateCommand();

        var result = command.Render(_localizationService, _game);

        result.ShouldBe("Player 1 activates MASC on LCT-1V");
        command.Timestamp.ShouldBe(_timestamp);
    }

    [Fact]
    public void Render_ShouldReturnEmpty_WhenPlayerNotFound()
    {
        var command = CreateCommand() with { PlayerId = Guid.NewGuid() };

        command.Render(_localizationService, _game).ShouldBeEmpty();
    }

    [Fact]
    public void Render_ShouldReturnEmpty_WhenUnitNotFound()
    {
        var command = CreateCommand() with { UnitId = Guid.NewGuid() };

        command.Render(_localizationService, _game).ShouldBeEmpty();
    }
}
