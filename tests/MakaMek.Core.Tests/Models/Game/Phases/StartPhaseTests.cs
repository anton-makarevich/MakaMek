using Sanet.MakaMek.Map.Models;
using NSubstitute;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Units;
using Shouldly;

namespace Sanet.MakaMek.Core.Tests.Models.Game.Phases;

public class StartPhaseTests : GamePhaseTestsBase
{
    private StartPhase _sut = null!;
    private IGamePhase _mockNextPhase = null!;

    protected override void SetupSut()
    {
        // Create a mock next phase and configure the phase manager
        _mockNextPhase = Substitute.For<IGamePhase>();
        MockPhaseManager.GetNextPhase(PhaseNames.Start, Game).Returns(_mockNextPhase);
        
        _sut = new StartPhase(Game);
    }

    [Fact]
    public void Name_ShouldBeStart()
    {
        _sut.Name.ShouldBe(PhaseNames.Start);
    }

    [Fact]
    public void HandleCommand_WhenPlayerJoins_ShouldAddPlayerToGame()
    {
        // Arrange
        var playerId = Guid.NewGuid();
        var joinCommand = CreateJoinCommand(playerId, "Player 1");

        // Act
        _sut.HandleCommand(joinCommand);

        // Assert
        Game.Players.Count.ShouldBe(1);
        Game.Players[0].Id.ShouldBe(playerId);
        Game.Players[0].Name.ShouldBe("Player 1");
        Game.Players[0].Units.Count.ShouldBe(1);
        CommandPublisher.Received(1).PublishCommand(Arg.Is<JoinGameCommand>(command =>
            command.PlayerId == playerId && command.GameOriginId == Game.Id));
    }

    [Fact]
    public void HandleCommand_WhenJoinContainsBattleState_ShouldStripStateBeforeAddingAndBroadcasting()
    {
        // Arrange
        var playerId = Guid.NewGuid();
        var joinCommand = CreateJoinCommand(playerId, "Player 1");
        var joinWithBattleState = joinCommand with
        {
            Units =
            [
                joinCommand.Units[0] with
                {
                    State = new UnitStateData
                    {
                        CurrentHeat = 9,
                        IsProne = true,
                        ShutdownData = new ShutdownData { Reason = ShutdownReason.Heat, Turn = 1 },
                        IsDestroyedOutright = true
                    }
                }
            ]
        };

        // Act
        _sut.HandleCommand(joinWithBattleState);

        // Assert
        var unit = Game.Players.ShouldHaveSingleItem().Units.ShouldHaveSingleItem();
        unit.CurrentHeat.ShouldBe(0);
        unit.IsProne.ShouldBeFalse();
        unit.IsShutdown.ShouldBeFalse();
        unit.IsDestroyedOutright.ShouldBeFalse();
        unit.Status.ShouldBe(UnitStatus.NotDeployed);
        CommandPublisher.Received(1).PublishCommand(Arg.Is<JoinGameCommand>(command =>
            command.PlayerId == playerId &&
            command.Units.Count == 1 &&
            command.Units[0].State == null));
    }

    [Fact]
    public void HandleCommand_WhenPlayerJoinsAgain_ShouldNotBroadcastDuplicateJoin()
    {
        // Arrange
        var joinCommand = CreateJoinCommand(Guid.NewGuid(), "Player 1");
        _sut.HandleCommand(joinCommand);
        CommandPublisher.ClearReceivedCalls();

        // Act
        _sut.HandleCommand(joinCommand);

        // Assert
        Game.Players.Count.ShouldBe(1);
        CommandPublisher.DidNotReceive().PublishCommand(Arg.Any<JoinGameCommand>());
    }

    [Fact]
    public void HandleCommand_WhenAllPlayersReady_ShouldTransitionToNextPhase()
    {
        // Arrange
        var player1Id = Guid.NewGuid();
        var player2Id = Guid.NewGuid();
        
        // Add two players
        _sut.HandleCommand(CreateJoinCommand(player1Id, "Player 1"));
        _sut.HandleCommand(CreateJoinCommand(player2Id, "Player 2"));
        SetMap();

        // Act
        // Set both players ready; readiness alone must NOT start the game
        _sut.HandleCommand(CreateStatusCommand(player1Id, PlayerStatus.Ready));
        _sut.HandleCommand(CreateStatusCommand(player2Id, PlayerStatus.Ready));

        // Assert - no transition from readiness alone; the start must be explicit
        MockPhaseManager.DidNotReceive().GetNextPhase(PhaseNames.Start, Game);
        _mockNextPhase.DidNotReceive().Enter();

        // The host explicitly starts the game
        _sut.TryTransitionToNextPhase();

        // Assert - only the explicit start transitions out of Start
        MockPhaseManager.Received(1).GetNextPhase(PhaseNames.Start, Game);
        _mockNextPhase.Received(1).Enter();
    }

    [Fact]
    public void HandleCommand_WhenNotAllPlayersReady_ShouldStayInStartPhase()
    {
        // Arrange
        // Add two players
        _sut.HandleCommand(CreateJoinCommand(Guid.NewGuid(), "Player 1"));
        _sut.HandleCommand(CreateJoinCommand(Guid.NewGuid(), "Player 2"));

        // Act
        // Set only one player ready
        _sut.HandleCommand(CreateStatusCommand(Guid.NewGuid(), PlayerStatus.Ready));

        // Assert
        MockPhaseManager.DidNotReceive().GetNextPhase(PhaseNames.Start, Game);
        CommandPublisher.DidNotReceive().PublishCommand(Arg.Any<ChangePhaseCommand>());
        Game.PhaseStepState.ShouldBeNull();
    }

    [Fact]
    public void HandleCommand_WhenNoPlayers_ShouldStayInStartPhase()
    {
        // Act
        _sut.HandleCommand(CreateStatusCommand(Guid.NewGuid(), PlayerStatus.Ready));

        // Assert
        MockPhaseManager.DidNotReceive().GetNextPhase(PhaseNames.Start, Game);
        CommandPublisher.DidNotReceive().PublishCommand(Arg.Any<ChangePhaseCommand>());
        Game.PhaseStepState.ShouldBeNull();
    }
    
    [Fact]
    public void HandleCommand_WhenRequestingLobbyStatus_ShouldSendJoinCommandsForAllPlayers()
    {
        // Arrange
        var player1Id = Guid.NewGuid();
        var player2Id = Guid.NewGuid();
        
        // Add two players
        _sut.HandleCommand(CreateJoinCommand(player1Id, "Player 1"));
        _sut.HandleCommand(CreateJoinCommand(player2Id, "Player 2"));
        
        // Reset the command publisher to clear previous calls
        CommandPublisher.ClearReceivedCalls();
        
        // Create the request command
        var requestCommand = new RequestGameLobbyStatusCommand
        {
            GameOriginId = Game.Id,
            Timestamp = DateTime.UtcNow
        };
        
        // Act
        _sut.HandleCommand(requestCommand);
        
        // Assert
        // Verify that a JoinGameCommand was published for each player
        CommandPublisher.Received(2).PublishCommand(Arg.Is<JoinGameCommand>(cmd => 
            cmd.GameOriginId == Game.Id && 
            (cmd.PlayerId == player1Id || cmd.PlayerId == player2Id)));
        
        // Verify specific details for each player
        CommandPublisher.Received(1).PublishCommand(Arg.Is<JoinGameCommand>(cmd => 
            cmd.PlayerId == player1Id && 
            cmd.PlayerName == "Player 1" && 
            cmd.Units.Count == 1));
        
        CommandPublisher.Received(1).PublishCommand(Arg.Is<JoinGameCommand>(cmd => 
            cmd.PlayerId == player2Id && 
            cmd.PlayerName == "Player 2" && 
            cmd.Units.Count == 1));
    }
    
    [Fact]
    public void HandleCommand_WhenRequestingLobbyStatusWithNoPlayers_ShouldNotSendAnyJoinCommands()
    {
        // Arrange
        // Reset the command publisher to clear previous calls
        CommandPublisher.ClearReceivedCalls();
        
        // Create the request command
        var requestCommand = new RequestGameLobbyStatusCommand
        {
            GameOriginId = Game.Id,
            Timestamp = DateTime.UtcNow
        };
        
        // Act
        _sut.HandleCommand(requestCommand);
        
        // Assert
        // Verify that no JoinGameCommand was published since there are no players
        CommandPublisher.DidNotReceive().PublishCommand(Arg.Any<JoinGameCommand>());
    }

    [Fact]
    public void HandleCommand_WhenRequestingLobbyStatusWithNoPlayers_ShouldStillSendConfigFirst()
    {
        var config = new Sanet.MakaMek.Core.Data.Game.GameServerConfig { MaxBattleValuePerPlayer = 4000 };
        Game.TryUpdateServerConfig(config).ShouldBeTrue();
        CommandPublisher.ClearReceivedCalls();

        _sut.HandleCommand(new RequestGameLobbyStatusCommand
        {
            GameOriginId = Game.Id,
            Timestamp = DateTime.UtcNow
        });

        var published = CommandPublisher.ReceivedCalls()
            .Select(call => call.GetArguments()[0])
            .OfType<IGameCommand>()
            .ToList();
        published.Count.ShouldBe(1);
        var configCommand = published[0].ShouldBeOfType<GameServerConfigUpdatedCommand>();
        configCommand.Config.ShouldBe(config);
        configCommand.GameOriginId.ShouldBe(Game.Id);
    }

    [Fact]
    public void HandleCommand_WhenRequestingLobbyStatus_ShouldPublishConfigBeforePlayersAndMap()
    {
        _sut.HandleCommand(CreateJoinCommand(Guid.NewGuid(), "Player 1"));
        SetMap();
        CommandPublisher.ClearReceivedCalls();

        _sut.HandleCommand(new RequestGameLobbyStatusCommand
        {
            GameOriginId = Game.Id,
            Timestamp = DateTime.UtcNow
        });

        var published = CommandPublisher.ReceivedCalls()
            .Select(call => call.GetArguments()[0])
            .OfType<IGameCommand>()
            .ToList();
        published[0].ShouldBeOfType<GameServerConfigUpdatedCommand>();
        published.OfType<JoinGameCommand>().ShouldHaveSingleItem();
        published.OfType<SetBattleMapCommand>().ShouldHaveSingleItem();
    }

    [Fact]
    public void HandleCommand_WhenRequestingLobbyStatus_ShouldSendBattleMap_WhenSet()
    {
        // Arrange
        SetMap();
        CommandPublisher.ClearReceivedCalls();
        
        var requestCommand = new RequestGameLobbyStatusCommand
        {
            GameOriginId = Game.Id,
            Timestamp = DateTime.UtcNow
        };
        
        // Act
        _sut.HandleCommand(requestCommand);
        
        // Assert
        CommandPublisher.Received(1).PublishCommand(Arg.Is<SetBattleMapCommand>(cmd =>
            cmd.GameOriginId == Game.Id &&
            cmd.MapData.HexData.Count == Game.BattleMap!.ToData().HexData.Count));
    }

    [Fact]
    public void HandleCommand_WhenRequestingLobbyStatus_ShouldNotSendBattleMap_WhenNotSet()
    {
        // Arrange
        CommandPublisher.ClearReceivedCalls();
        
        var requestCommand = new RequestGameLobbyStatusCommand
        {
            GameOriginId = Game.Id,
            Timestamp = DateTime.UtcNow
        };
        
        // Act
        _sut.HandleCommand(requestCommand);
        
        // Assert
        CommandPublisher.DidNotReceive().PublishCommand(Arg.Any<SetBattleMapCommand>());
    }
}
