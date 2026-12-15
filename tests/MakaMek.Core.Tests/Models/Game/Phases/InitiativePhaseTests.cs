using NSubstitute;
using Microsoft.Extensions.Logging;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Dice;
using Sanet.MakaMek.Core.Models.Game.Mechanics;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Mechs.Falling;
using Sanet.MakaMek.Core.Models.Game.Mechanics.WeaponAttack;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Utils;
using Sanet.Localization;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Generators;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;
using Sanet.MakaMek.Core.Models.Game.Mechanics.PhysicalAttack;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;

namespace Sanet.MakaMek.Core.Tests.Models.Game.Phases;

public class InitiativePhaseTests : GamePhaseTestsBase
{
    private InitiativePhase _sut = null!;
    private readonly Guid _player1Id = Guid.NewGuid();
    private readonly Guid _player2Id = Guid.NewGuid();
    private IGamePhase _mockNextPhase = null!;
    private static readonly BattleMapFactory BattleMapFactory = new BattleMapFactory();

    protected override void SetupSut()
    {
        Game.IsAutoRoll = false;
        
        // Create a mock next phase and configure the phase manager
        _mockNextPhase = Substitute.For<IGamePhase>();
        MockPhaseManager.GetNextPhase(PhaseNames.Initiative, Game).Returns(_mockNextPhase);
        
        _sut = new InitiativePhase(Game);

        // Add two players
        Game.HandleCommand(CreateJoinCommand(_player1Id, "Player 1"));
        Game.HandleCommand(CreateJoinCommand(_player2Id, "Player 2"));
        Game.HandleCommand(CreateStatusCommand(_player1Id, PlayerStatus.Ready));
        Game.HandleCommand(CreateStatusCommand(_player2Id, PlayerStatus.Ready));
    }

    private void SetupDiceRolls(params int[] rolls)
    {
        var callNumber = 0;
        DiceRoller.Roll2D6().Returns(_ =>
        {
            var currentRoll = rolls[callNumber % rolls.Length];
            callNumber++;
            return
            [
                new DiceResult (currentRoll / 2 ),
                new DiceResult ((currentRoll + 1) / 2 )
            ];
        });
    }

    [Fact]
    public void Name_ShouldBeInitiative()
    {
        _sut.Name.ShouldBe(PhaseNames.Initiative);
    }

    [Fact]
    public void Enter_ShouldSetFirstPlayerAsActive()
    {
        _sut.Enter();

        Game.PhaseStepState.ShouldNotBeNull();
    }

    [Fact]
    public void HandleCommand_WhenPlayerRolls_ShouldPublishResult()
    {
        // Arrange
        _sut.Enter();
        SetupDiceRolls(7);

        // Act
        _sut.HandleCommand(new RollDiceCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = Game.PhaseStepState!.Value.ActivePlayer.Id
        });

        // Assert
        CommandPublisher.Received().PublishCommand(Arg.Do<DiceRolledCommand>(cmd =>
        {
            cmd.GameOriginId.ShouldBe(Game.Id);
            cmd.PlayerId.ShouldBe(Game.PhaseStepState!.Value.ActivePlayer.Id);
            cmd.Roll.ShouldBe(7);
        }));
    }

    [Fact]
    public void HandleCommand_WhenAllPlayersRollDifferent_ShouldTransitionToNextPhase()
    {
        // Arrange
        _sut.Enter();
        var firstPlayer = Game.PhaseStepState!.Value.ActivePlayer;

        // First player rolls 8
        SetupDiceRolls(8);
        _sut.HandleCommand(new RollDiceCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = firstPlayer.Id
        });

        // Second player rolls 6
        SetupDiceRolls(6);
        _sut.HandleCommand(new RollDiceCommand 
        { 
            GameOriginId = Guid.NewGuid(),
            PlayerId = Game.Players.First(p => p != firstPlayer).Id 
        });

        // Assert
        MockPhaseManager.Received(1).GetNextPhase(PhaseNames.Initiative, Game);
        _mockNextPhase.Received(1).Enter();
        Game.InitiativeOrder.Count.ShouldBe(2);
        Game.InitiativeOrder[0].ShouldBe(firstPlayer); // Higher roll should be first
    }

    [Fact]
    public void HandleCommand_WhenPlayersRollTie_ShouldReRollTiedPlayers()
    {
        // Arrange
        Game.SetPhase(PhaseNames.Initiative);
        _sut.Enter();
        var firstPlayer = Game.PhaseStepState!.Value.ActivePlayer;
        var secondPlayer = Game.Players.First(p => p != firstPlayer);

        // Both players roll 7
        SetupDiceRolls(7);
        _sut.HandleCommand(new RollDiceCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = firstPlayer.Id
        });
        _sut.HandleCommand(new RollDiceCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = secondPlayer.Id
        });

        // Clear previous command publications
        CommandPublisher.ClearReceivedCalls();

        // Assert
        MockPhaseManager.DidNotReceive().GetNextPhase(PhaseNames.Initiative, Game);
        Game.PhaseStepState!.Value.ActivePlayer.ShouldBeOneOf(firstPlayer, secondPlayer); // One of tied players should be active
    }

    [Fact]
    public void HandleCommand_WhenWrongPlayerRolls_ShouldIgnoreCommand()
    {
        // Arrange
        _sut.Enter();
        var activePlayer = Game.PhaseStepState!.Value.ActivePlayer;

        // Act - wrong player tries to roll
        _sut.HandleCommand(new RollDiceCommand 
        { 
            GameOriginId = Guid.NewGuid(),
            PlayerId = Game.Players.First(p => p != activePlayer).Id 
        });

        // Assert
        Game.PhaseStepState.Value.ActivePlayer.ShouldBe(activePlayer); // Active player shouldn't change
        CommandPublisher.DidNotReceive().PublishCommand(Arg.Any<DiceRolledCommand>());
    }

    [Fact]
    public void Enter_WhenAutoRollEnabled_ShouldRollForAllPlayers()
    {
        // Arrange
        Game.IsAutoRoll = true;
        SetupDiceRolls(7,8); // First player rolls 7, Second player rolls 8
    
        // Act
        _sut.Enter();
    
        // Assert
        CommandPublisher.Received(2).PublishCommand(Arg.Any<DiceRolledCommand>());
        MockPhaseManager.Received(1).GetNextPhase(PhaseNames.Initiative, Game);
        _mockNextPhase.Received(1).Enter();
        Game.InitiativeOrder[0].ShouldBe(Game.Players[1]); // Player with roll 8 should be first
        Game.InitiativeOrder[1].ShouldBe(Game.Players[0]); // Player with roll 7 should be second
    }

    [Fact]
    public void Enter_WhenAutoRollAndTiesOccur_ShouldReRollAutomatically()
    {
        // Arrange
        Game.IsAutoRoll = true;
        SetupDiceRolls(7,7,8,6); // First player rolls 7
        // Second player rolls 7 too
        // First player re-rolls 8
        // Second player re-rolls 6
    
        // Act
        _sut.Enter();
    
        // Assert
        CommandPublisher.Received(4).PublishCommand(Arg.Any<DiceRolledCommand>()); // Should receive 4 roll commands (2 initial + 2 re-rolls)
        MockPhaseManager.Received(1).GetNextPhase(PhaseNames.Initiative, Game);
        _mockNextPhase.Received(1).Enter();
        Game.InitiativeOrder[0].ShouldBe(Game.Players[0]); // Player who rerolled 8 should be first
        Game.InitiativeOrder[1].ShouldBe(Game.Players[1]); // Player who rerolled 6 should be second
    }

    [Fact]
    public void Enter_WhenAutoRollAndMultipleTiesOccur_ShouldKeepReRollingUntilResolved()
    {
        // Arrange
        Game.IsAutoRoll = true;
        SetupDiceRolls(7,7,6,6,8,5); // First player rolls 7
        // Second player rolls 7
        // First player re-rolls 6
        // Second player re-rolls 6
        // First player re-rolls again 8
        // Second player re-rolls again 5
    
        // Act
        _sut.Enter();
    
        // Assert
        CommandPublisher.Received(6).PublishCommand(Arg.Any<DiceRolledCommand>()); // Should receive 6 roll commands (2 initial + 2 first re-roll + 2 second re-roll)
        MockPhaseManager.Received(1).GetNextPhase(PhaseNames.Initiative, Game);
        _mockNextPhase.Received(1).Enter();
        Game.InitiativeOrder[0].ShouldBe(Game.Players[0]); // Player who rolled 8 should be first
        Game.InitiativeOrder[1].ShouldBe(Game.Players[1]); // Player who rolled 5 should be second
    }

    [Fact]
    public void Enter_WhenAutoRollDisabled_ShouldWaitForPlayerCommands()
    {
        // Arrange
        Game.IsAutoRoll = false;
        Game.SetPhase(PhaseNames.Initiative);

        // Act
        _sut.Enter();

        // Assert
        CommandPublisher.DidNotReceive().PublishCommand(Arg.Any<DiceRolledCommand>());
        MockPhaseManager.DidNotReceive().GetNextPhase(PhaseNames.Initiative, Game);
        Game.PhaseStepState!.Value.ActivePlayer.ShouldBe(Game.Players[0]); // The first player should be active
    }

    [Fact]
    public void HandleCommand_WhenManualRollingAndTies_ShouldHandleMultipleRounds()
    {
        // Arrange
        Game.IsAutoRoll = false;
        _sut.Enter();
        var player1 = Game.PhaseStepState!.Value.ActivePlayer;
        var player2 = Game.Players[1];

        // First round - both roll 7
        SetupDiceRolls(7, 7);

        // Player 1 rolls
        _sut.HandleCommand(new RollDiceCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player1.Id
        });

        // Player 2 rolls
        _sut.HandleCommand(new RollDiceCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player2.Id
        });

        // Second round - 8 and 6
        SetupDiceRolls(8, 6);

        // Player 1 rolls in the second round
        _sut.HandleCommand(new RollDiceCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player1.Id
        });

        // Player 2 rolls in the second round
        _sut.HandleCommand(new RollDiceCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player2.Id
        });

        // Assert
        CommandPublisher.Received(4).PublishCommand(Arg.Any<DiceRolledCommand>()); // Should receive 4 roll commands (2 initial + 2 re-rolls)
        MockPhaseManager.Received(1).GetNextPhase(PhaseNames.Initiative, Game);
        _mockNextPhase.Received(1).Enter();
        Game.InitiativeOrder[0].ShouldBe(player1); // Player who rolled 8 in the second round should be first
        Game.InitiativeOrder[1].ShouldBe(player2); // Player who rolled 6 in the second round should be second
    }

    [Fact]
    public void HandleCommand_WhenTieOccurs_ShouldOnlyReRollTiedPlayers()
    {
        // Arrange
        var battleMap = BattleMapFactory.GenerateMap(10, 10,
            new SingleTerrainGenerator(10,10, new ClearTerrain()));
        var mockPhaseManager = Substitute.For<IPhaseManager>();
        var mockNextPhase = Substitute.For<IGamePhase>();
        mockPhaseManager.GetNextPhase(PhaseNames.Initiative, Arg.Any<ServerGame>()).Returns(mockNextPhase);
        
        var game = new ServerGame(new TotalWarfareRulesProvider(),
            new MechFactory(
                new TotalWarfareRulesProvider(),
                new ClassicBattletechComponentProvider(),
                Substitute.For<ILocalizationService>()),
            CommandPublisher, DiceRoller,
            Substitute.For<IToHitCalculator>(),
            Substitute.For<IDamageTransferCalculator>(),
            Substitute.For<ICriticalHitsCalculator>(),
            Substitute.For<IHullBreachCalculator>(),
            Substitute.For<IPilotingSkillCalculator>(),
            Substitute.For<IConsciousnessCalculator>(),
            Substitute.For<IHeatEffectsCalculator>(),
            Substitute.For<IBattleValueCalculator>(),
            new PhysicalAttackEligibility(),
            Substitute.For<IPhysicalAttackCalculator>(),
            Substitute.For<IMovementAttackValidator>(),
            Substitute.For<IFallProcessor>(),
            Substitute.For<IWeaponAttackResolver>(),
            Substitute.For<IPhysicalAttackResolver>(),
            Substitute.For<ILogger<ServerGame>>(), mockPhaseManager)
        {
            IsAutoRoll = false
        };
        game.SetBattleMap(battleMap);
        var player3Id = Guid.NewGuid();
        var player4Id = Guid.NewGuid();
        var sut = new InitiativePhase(game);

        // Add two players
        game.HandleCommand(CreateJoinCommand(_player1Id, "Player 1"));
        game.HandleCommand(CreateJoinCommand(_player2Id, "Player 2"));
        game.HandleCommand(CreateJoinCommand(player3Id, "Player 3"));
        game.HandleCommand(CreateJoinCommand(player4Id, "Player 4"));
        game.HandleCommand(CreateStatusCommand(_player1Id, PlayerStatus.Ready));
        game.HandleCommand(CreateStatusCommand(_player2Id, PlayerStatus.Ready));
        game.HandleCommand(CreateStatusCommand(player3Id, PlayerStatus.Ready));
        game.HandleCommand(CreateStatusCommand(player4Id, PlayerStatus.Ready));

        sut.Enter();

        // Act & Assert
        // First round of rolls
        game.PhaseStepState!.Value.ActivePlayer.Id.ShouldBe(_player1Id);
        SetupDiceRolls(4);
        sut.HandleCommand(new RollDiceCommand { GameOriginId = Guid.NewGuid(), PlayerId = _player1Id });

        game.PhaseStepState!.Value.ActivePlayer.Id.ShouldBe(_player2Id);
        SetupDiceRolls(6);
        sut.HandleCommand(new RollDiceCommand { GameOriginId = Guid.NewGuid(), PlayerId = _player2Id });

        game.PhaseStepState!.Value.ActivePlayer.Id.ShouldBe(player3Id);
        SetupDiceRolls(8);
        sut.HandleCommand(new RollDiceCommand { GameOriginId = Guid.NewGuid(), PlayerId = player3Id });

        game.PhaseStepState!.Value.ActivePlayer.Id.ShouldBe(player4Id);
        SetupDiceRolls(4);
        sut.HandleCommand(new RollDiceCommand { GameOriginId = Guid.NewGuid(), PlayerId = player4Id });

        // After a tie is detected, should only activate players with tied rolls (player1 and player4)
        game.PhaseStepState!.Value.ActivePlayer.Id.ShouldBe(_player1Id);
    }
    [Fact]
    public void AutoRoll_PublishesActivePlayerChangesAndRollsBeforeThePhaseMove()
    {
        // The presentation layer's initiative banner depends on this exact order: every roll has to
        // arrive while the phase is still Initiative, and the phase move has to come last. That
        // assumption was previously only encoded in a hand-written replay in the Presentation
        // tests, which could have been wrong about the real server.
        Game.IsAutoRoll = true;
        SetupDiceRolls(8, 5);
        var published = new List<string>();
        CommandPublisher.When(publisher => publisher.PublishCommand(Arg.Any<IGameCommand>()))
            .Do(call => published.Add(call.Arg<IGameCommand>().GetType().Name));

        _sut.Enter();

        // Rolls precede the phase change, so TurnPhase is still Initiative when they are handled.
        var lastRoll = published.FindLastIndex(name => name == nameof(DiceRolledCommand));
        var phaseMove = published.FindIndex(name => name == nameof(ChangePhaseCommand));
        lastRoll.ShouldBeGreaterThanOrEqualTo(0, $"no rolls were published: {string.Join(", ", published)}");
        published.Count(name => name == nameof(DiceRolledCommand)).ShouldBe(2);
        if (phaseMove >= 0)
            lastRoll.ShouldBeLessThan(phaseMove, "a roll arriving after the phase move would be ignored");
        published.ShouldContain(nameof(ChangeActivePlayerCommand),
            "the server activates each roller, which the banner queue has to order around");
    }

}
