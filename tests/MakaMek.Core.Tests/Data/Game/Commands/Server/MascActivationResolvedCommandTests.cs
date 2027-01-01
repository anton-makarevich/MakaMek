using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.TestHelpers;
using Shouldly;

namespace Sanet.MakaMek.Core.Tests.Data.Game.Commands.Server;

public class MascActivationResolvedCommandTests
{
    private readonly ILocalizationService _localizationService = TestLocalizationService.Create();
    private readonly IGame _game = Substitute.For<IGame>();
    private readonly Guid _gameId = Guid.NewGuid();
    private readonly Guid _unitId = Guid.NewGuid();
    private readonly DateTime _timestamp = new(2021, 1, 1);

    public MascActivationResolvedCommandTests()
    {
        var player = new Player(Guid.NewGuid(), "Player 1", PlayerControlType.Human);
        var mechData = MechFactoryTests.CreateDummyMechData();
        mechData.Id = _unitId;

        var mechFactory = new MechFactory(
            new TotalWarfareRulesProvider(),
            new ClassicBattletechComponentProvider(),
            _localizationService);
        player.AddUnit(mechFactory.Create(mechData));

        _game.Players.Returns(new List<IPlayer> { player });
    }

    private MascActivationResolvedCommand CreateCommand() => new()
    {
        GameOriginId = _gameId,
        UnitId = _unitId,
        Roll = 8,
        Threshold = 2,
        ConsecutiveUseTier = 0,
        IsSuccessful = true,
        WasAutomaticFailure = false,
        Timestamp = _timestamp
    };

    [Theory]
    [InlineData(true, "LCT-1V MASC activation succeeded: rolled 8 (failure on 2 or less, tier 0)")]
    [InlineData(false, "LCT-1V MASC activation failed: rolled 8 (failure on 2 or less, tier 0)")]
    public void Render_ShouldFormatRollOutcome(bool isSuccessful, string expected)
    {
        var command = CreateCommand() with { IsSuccessful = isSuccessful };

        var result = command.Render(_localizationService, _game);

        result.ShouldBe(expected);
        command.Timestamp.ShouldBe(_timestamp);
    }

    [Fact]
    public void Render_ShouldFormatAutomaticFailureAtTier()
    {
        var command = CreateCommand() with
        {
            WasAutomaticFailure = true,
            IsSuccessful = false,
            ConsecutiveUseTier = 4
        };

        command.Render(_localizationService, _game)
            .ShouldBe("LCT-1V MASC automatically failed at tier 4");
    }

    [Fact]
    public void Render_ShouldReturnEmpty_WhenUnitNotFound()
    {
        var command = CreateCommand() with { UnitId = Guid.NewGuid() };

        command.Render(_localizationService, _game).ShouldBeEmpty();
    }
}
