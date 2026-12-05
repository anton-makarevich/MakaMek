using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Presentation.Models.Presentation;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.Models.Presentation;

public class InitiativeTrackerTests
{
    private readonly InitiativeTracker _sut = new();
    private readonly Player _first = CreatePlayer("First");
    private readonly Player _second = CreatePlayer("Second");
    private readonly Player _third = CreatePlayer("Third");

    [Fact]
    public void FirstRound_ReturnsTheHighestRollerOnceEveryAlivePlayerRolled()
    {
        var alivePlayers = new List<IPlayer> { _first, _second };

        _sut.Record(_first, 10, alivePlayers).ShouldBeNull();
        var winner = _sut.Record(_second, 4, alivePlayers);

        winner.ShouldNotBeNull();
        winner.Player.ShouldBe(_first);
        winner.Roll.ShouldBe(10);
    }

    [Fact]
    public void IncompleteRound_ReturnsNoWinner()
    {
        _sut.Record(_first, 10, [_first, _second]).ShouldBeNull();
    }

    [Fact]
    public void OneClearWinner_ReportsTheDecidingRoll()
    {
        _sut.Record(_first, 5, [_first, _second]);
        var winner = _sut.Record(_second, 11, [_first, _second]);

        winner.ShouldNotBeNull();
        winner.Player.ShouldBe(_second);
        winner.Roll.ShouldBe(11);
    }

    [Fact]
    public void Tie_ReturnsNoWinner()
    {
        _sut.Record(_first, 7, [_first, _second]).ShouldBeNull();
        _sut.Record(_second, 7, [_first, _second]).ShouldBeNull();
    }

    [Fact]
    public void ReRollBetweenTiedPlayers_ReturnsTheReRollWinner()
    {
        _sut.Record(_first, 7, [_first, _second]);
        _sut.Record(_second, 7, [_first, _second]);

        _sut.Record(_first, 9, [_first, _second]).ShouldBeNull();
        var winner = _sut.Record(_second, 5, [_first, _second]);

        winner.ShouldNotBeNull();
        winner.Player.ShouldBe(_first);
        winner.Roll.ShouldBe(9);
    }

    [Fact]
    public void ThreePlayerReRoll_OnlyTheTiedPlayersDecideTheRound()
    {
        var alivePlayers = new List<IPlayer> { _first, _second, _third };
        _sut.Record(_first, 5, alivePlayers);
        _sut.Record(_second, 10, alivePlayers);
        _sut.Record(_third, 10, alivePlayers);

        _sut.Record(_second, 3, alivePlayers).ShouldBeNull();
        var winner = _sut.Record(_third, 8, alivePlayers);

        winner.ShouldNotBeNull();
        winner.Player.ShouldBe(_third);
        winner.Roll.ShouldBe(8);
    }

    [Fact]
    public void DuplicateRollCommand_DoesNotReturnTheWinnerAgain()
    {
        _sut.Record(_first, 10, [_first, _second]);
        _sut.Record(_second, 4, [_first, _second]).ShouldNotBeNull();

        _sut.Record(_second, 4, [_first, _second]).ShouldBeNull();
    }

    [Fact]
    public void Reset_AllowsTheNextTurnToAnnounceItsWinner()
    {
        _sut.Record(_first, 10, [_first, _second]);
        _sut.Record(_second, 4, [_first, _second]).ShouldNotBeNull();

        _sut.Reset();

        _sut.Record(_first, 9, [_first, _second]).ShouldBeNull();
        var winner = _sut.Record(_second, 2, [_first, _second]);

        winner.ShouldNotBeNull();
        winner.Player.ShouldBe(_first);
        winner.Roll.ShouldBe(9);
    }

    private static Player CreatePlayer(string name) =>
        new(Guid.NewGuid(), name, PlayerControlType.Human, "#FFFFFF");
}
