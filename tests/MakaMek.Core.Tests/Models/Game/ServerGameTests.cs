using Microsoft.Extensions.Logging;
using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Core.Data.Community;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Dice;
using Sanet.MakaMek.Core.Models.Game.Mechanics;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Mechs.Falling;
using Sanet.MakaMek.Core.Models.Game.Mechanics.PhysicalAttack;
using Sanet.MakaMek.Core.Models.Game.Mechanics.WeaponAttack;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Generators;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Core.Tests.Models.Game;

public class ServerGameTests
{
    private readonly ServerGame _sut;
    private readonly ICommandPublisher _commandPublisher = Substitute.For<ICommandPublisher>();
    private readonly IDiceRoller _diceRoller= Substitute.For<IDiceRoller>();
    private readonly IDamageTransferCalculator _damageTransferCalculator = Substitute.For<IDamageTransferCalculator>();
    private readonly MtfDataProvider _mtfDataProvider = new(new ClassicBattletechComponentProvider());
    private readonly ILogger<ServerGame> _logger = Substitute.For<ILogger<ServerGame>>();
    private static readonly IBattleMapFactory BattleMapFactory = new BattleMapFactory(
        compatibilityPolicy: new BiomeTerrainCompatibilityPolicy(new TestBiomeLookup(
            ("makamek.biomes.grasslands", null),
            ("makamek.biomes.desert", new HashSet<MakaMekTerrains>
            {
                MakaMekTerrains.Clear,
                MakaMekTerrains.Rough
            }),
            ("makamek.biomes.moon", new HashSet<MakaMekTerrains>
            {
                MakaMekTerrains.Clear,
                MakaMekTerrains.Rough
            }))));
    public ServerGameTests()
    {
        var battleMap = BattleMapFactory.GenerateMap(5, 5,
            new SingleTerrainGenerator(5,5, new ClearTerrain()));
        
        var rulesProvider = Substitute.For<IRulesProvider>();
        var componentProvider = Substitute.For<IComponentProvider>();
        rulesProvider.GetStructureValues(20).Returns(new Dictionary<PartLocation, int>
        {
            { PartLocation.Head, 8 },
            { PartLocation.CenterTorso, 10 },
            { PartLocation.LeftTorso, 8 },
            { PartLocation.RightTorso, 8 },
            { PartLocation.LeftArm, 4 },
            { PartLocation.RightArm, 4 },
            { PartLocation.LeftLeg, 8 },
            { PartLocation.RightLeg, 8 }
        });
        _sut = new ServerGame(rulesProvider,
            new MechFactory(
                rulesProvider,
                componentProvider,
                Substitute.For<ILocalizationService>()),
            _commandPublisher, _diceRoller,
            Substitute.For<IToHitCalculator>(),
            _damageTransferCalculator,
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
            _logger,
            new BattleTechPhaseManager(),
            battleMapFactory: BattleMapFactory);
        _sut.SetBattleMap(battleMap);
    }

    [Fact]
    public void IsDisposed_ShouldBeFalse_ByDefault()
    {
        _sut.IsDisposed.ShouldBeFalse();
    }

    [Fact]
    public void Constructor_ShouldSubscribeToCommandPublisherExactlyOnce()
    {
        _commandPublisher.Received(1).Subscribe(Arg.Any<Action<IGameCommand>>());
    }

    [Fact]
    public void Dispose_ShouldReleaseTheConstructorSubscription()
    {
        // Arrange
        _commandPublisher.Received(1).Subscribe(Arg.Any<Action<IGameCommand>>());

        // Act
        _sut.Dispose();

        // Assert - one subscription, one unsubscribe
        _commandPublisher.Received(1).Unsubscribe(Arg.Any<Action<IGameCommand>>());
    }
    
    [Fact]
    public void DamageTransferCalculator_ShouldReturnInjectedCalculator()
    {
        _sut.DamageTransferCalculator.ShouldBeSameAs(_damageTransferCalculator);
    }
    
    [Fact]
    public void IncrementTurn_ShouldPublishTurnIncrementedCommand_WhenCalled()
    {
        // Arrange
        var initialTurn = _sut.Turn;

        // Act
        _sut.IncrementTurn();

        // Assert
        _sut.Turn.ShouldBe(initialTurn + 1);
        _commandPublisher.Received(1).PublishCommand(Arg.Is<TurnIncrementedCommand>(cmd => 
            cmd.TurnNumber == initialTurn + 1 &&
            cmd.GameOriginId == _sut.Id
        ));
    }

    [Fact]
    public void HandleCommand_ShouldAddPlayer_WhenJoinGameCommandIsReceived()
    {
        // Arrange
        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [],
            Tint = "#FF0000",
            PilotAssignments = []
        };

        // Act
        _sut.HandleCommand(joinCommand);

        // Assert
        _sut.Players.Count.ShouldBe(1);
    }

    [Fact]
    public void HandleCommand_ShouldNotProcessOwnCommands_WhenGameOriginIdMatches()
    {
        // Arrange
        var command = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            Units = [],
            GameOriginId = _sut.Id, // Set to this game's ID
            Tint = "#FF0000",
            PilotAssignments = []
        };

        // Act
        _sut.HandleCommand(command);

        // Assert
        // Verify that no players were added since the command was from this game instance
        _sut.Players.ShouldBeEmpty();
    }
    
    [Fact]
    public void HandleCommand_ShouldProcessPlayerStatusCommand_WhenReceived()
    {
        // Arrange
        var playerId = Guid.NewGuid();
        _sut.HandleCommand(new JoinGameCommand
        {
            PlayerId = playerId,
            GameOriginId = Guid.NewGuid(),
            PlayerName = "Player1",
            Units=[],
            Tint = "#FF0000",
            PilotAssignments = []
        });

        var statusCommand = new UpdatePlayerStatusCommand
        {
            PlayerId = playerId,
            GameOriginId = Guid.NewGuid(),
            PlayerStatus = PlayerStatus.Ready
        };

        // Act
        _sut.HandleCommand(statusCommand);

        // Assert
        var updatedPlayer = _sut.Players.FirstOrDefault(p => p.Id == playerId);
        updatedPlayer.ShouldNotBeNull();
        updatedPlayer.Status.ShouldBe(PlayerStatus.Ready);
    }

    [Fact]
    public void UpdatePhase_ShouldPublishPhaseChangedEvent_WhenCalled()
    {
        // Arrange
        var playerId = Guid.NewGuid();
        _sut.HandleCommand(new JoinGameCommand
        {
            PlayerId = playerId,
            GameOriginId = Guid.NewGuid(),
            PlayerName = "Player1",
            Units=[],
            Tint = "#FF0000",
            PilotAssignments = []
        });
        _sut.HandleCommand(new UpdatePlayerStatusCommand
        {
            PlayerId = playerId,
            GameOriginId = Guid.NewGuid(),
            PlayerStatus = PlayerStatus.Ready
        });

        // The game starts explicitly (host trigger), not from readiness alone
        _sut.TryStartGame();

        // Assert
        _sut.TurnPhase.ShouldBe(PhaseNames.Deployment);
        _commandPublisher.Received(1).PublishCommand(Arg.Is<ChangePhaseCommand>(cmd => 
            cmd.Phase == PhaseNames.Deployment &&
            cmd.GameOriginId == _sut.Id
        ));
    }
    
    [Fact]
    public void StartDeploymentPhase_ShouldRandomizeOrderAndSetActivePlayer_WhenAllPlayersReady()
    {
        // Arrange
        var playerId1 = Guid.NewGuid();
        var playerId2 = Guid.NewGuid();
    
        _sut.HandleCommand(new JoinGameCommand
        {
            PlayerId = playerId1,
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [],
            Tint = "#FF0000",
            PilotAssignments = []
        });

        _sut.HandleCommand(new JoinGameCommand
        {
            PlayerId = playerId2,
            PlayerName = "Player2",
            GameOriginId = Guid.NewGuid(),
            Units = [],
            Tint = "#FF0000",
            PilotAssignments = []
        });

        _sut.HandleCommand(new UpdatePlayerStatusCommand
        {
            PlayerId = playerId1,
            GameOriginId = Guid.NewGuid(),
            PlayerStatus = PlayerStatus.Ready
        });

        _sut.HandleCommand(new UpdatePlayerStatusCommand
        {
            PlayerId = playerId2,
            GameOriginId = Guid.NewGuid(),
            PlayerStatus = PlayerStatus.Ready
        });
        
        // Readiness alone must not start the game; the host starts it explicitly
        _sut.PhaseStepState.ShouldBeNull();

        // Act - host explicitly starts the game now that all players are ready
        _sut.TryStartGame();
        
        // Assert
        _sut.PhaseStepState.ShouldNotBeNull();
        var expectedIds = new List<Guid> { playerId1, playerId2 };
        expectedIds.ShouldContain(_sut.PhaseStepState.Value.ActivePlayer.Id);
    }
    
    [Fact]
    public void DeployUnit_ShouldDeployUnit_WhenCalled()
    {
        // Arrange
        _sut.IsAutoRoll = false;
        var playerId = Guid.NewGuid();
        var unitId = Guid.NewGuid();
        var unitData = _mtfDataProvider.LoadMechFromTextData(File.ReadAllLines("Resources/LCT-1V.mtf"));
        unitData.Id = unitId;
    
        _sut.HandleCommand(new JoinGameCommand
        {
            PlayerId = playerId,
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [unitData],
            Tint = "#FF0000",
            PilotAssignments = []
        });
    
        _sut.HandleCommand(new UpdatePlayerStatusCommand
        {
            PlayerId = playerId,
            GameOriginId = Guid.NewGuid(),
            PlayerStatus = PlayerStatus.Ready
        });
    
        // The game starts explicitly (host trigger), not from readiness alone
        _sut.TryStartGame();
    
        // Act
        _sut.HandleCommand(new DeployUnitCommand
        {
            PlayerId = playerId,
            UnitId = unitId,
            GameOriginId = Guid.NewGuid(),
            Position = new HexCoordinateData(2, 3) ,
            Direction = 0
        });
    
        // Assert
        _sut.Players.All(p=>p.Units.All(u=>u.IsDeployed)).ShouldBeTrue();
    }
    
    [Fact]
    public void IncrementTurn_ShouldIncrementTurn_WhenCalled()
    {
        // Arrange
        // Act
        _sut.IncrementTurn();
    
        // Assert
        _sut.Turn.ShouldBe(2);
    }

    [Fact]
    public void HandleCommand_ShouldProcessRequestGameLobbyStatusCommand_WhenReceived()
    {
        // Arrange
        var mockPhase = Substitute.For<IGamePhase>();
        mockPhase.Name.Returns(PhaseNames.Start);
        
        var phaseManager = Substitute.For<IPhaseManager>();
        
        var commandPublisher = Substitute.For<ICommandPublisher>();
        var diceRoller = Substitute.For<IDiceRoller>();
        var rulesProvider = new TotalWarfareRulesProvider();
        
        // Set up the phase manager to return our mock phase
                phaseManager.GetNextPhase(PhaseNames.Start, Arg.Any<ServerGame>()).Returns(mockPhase);
        
        // Create the game with a mocked phase manager
        var sut = new ServerGame(rulesProvider,
            Substitute.For<IMechFactory>(),
            commandPublisher, 
            diceRoller,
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
            Substitute.For<ILogger<ServerGame>>(), phaseManager);
        
        sut.TransitionToNextPhase(PhaseNames.Start);

        // Create the command to test
        var requestCommand = new RequestGameLobbyStatusCommand
        {
            GameOriginId = Guid.NewGuid(), // Different from the game's ID
            Timestamp = DateTime.UtcNow
        };

        // Act
        sut.HandleCommand(requestCommand);

        // Assert
        // Verify that the command was passed to the current phase
        mockPhase.Received(1).HandleCommand(Arg.Is<RequestGameLobbyStatusCommand>(cmd => 
            cmd.GameOriginId == requestCommand.GameOriginId));
    }
    
    [Fact]
    public void HandleCommand_ShouldProcessLeftGameCommand_WhenReceived()
    {
        // Arrange
        var playerId = Guid.NewGuid();
        _sut.HandleCommand(new JoinGameCommand
        {
            PlayerId = playerId,
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [],
            Tint = "#FF0000",
            PilotAssignments = []
        });
        
        var player = _sut.Players.First(p => p.Id == playerId);

        var leftCommand = new PlayerLeftCommand
        {
            PlayerId = playerId,
            GameOriginId = Guid.NewGuid(),
            Timestamp = DateTime.UtcNow
        };

        // Act
        _sut.HandleCommand(leftCommand);

        // Assert
        _sut.Players.ShouldNotContain(p => p.Id == playerId);
        player.Status.ShouldBe(PlayerStatus.NotJoined);
        _commandPublisher.Received(1).PublishCommand(Arg.Is<GameEndedCommand>(cmd =>
            cmd.Reason == GameEndReason.PlayersLeft &&
            cmd.PlayerId == playerId));
    }

    [Fact]
    public void SetBattleMap_ShouldPublishSetBattleMapCommand_WhenCalled()
    {
        // Arrange
        var battleMap = BattleMapFactory.GenerateMap(5, 5,
            new SingleTerrainGenerator(5, 5, new ClearTerrain()));
        _commandPublisher.ClearReceivedCalls();

        // Act
        _sut.SetBattleMap(battleMap);

        // Assert
        _commandPublisher.Received(1).PublishCommand(Arg.Is<SetBattleMapCommand>(cmd =>
            cmd.GameOriginId == _sut.Id &&
            cmd.MapData.HexData.Count == battleMap.ToData().HexData.Count));
        // SetBattleMap must not advance the phase on its own
        _commandPublisher.DidNotReceive().PublishCommand(Arg.Any<ChangePhaseCommand>());
        _sut.TurnPhase.ShouldBe(PhaseNames.Start);
    }

    [Fact]
    public void SetBattleMap_ShouldNormalizeIncompatibleDeclaredBiome_AndBroadcastNormalizedMap()
    {
        var map = BattleMapFactory.CreateEmpty(3, 3, "makamek.biomes.moon");
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(0));
        ((BattleMap)map).AddHex(hex);
        _commandPublisher.ClearReceivedCalls();

        _sut.SetBattleMap(map);

        _sut.BattleMap.ShouldNotBeNull();
        _sut.BattleMap.ShouldNotBeSameAs(map);
        _sut.BattleMap.Biome.ShouldBe("makamek.biomes.grasslands");
        _sut.BattleMap.GetHex(new HexCoordinates(1, 1)).ShouldNotBeNull().Biome
            .ShouldBe("makamek.biomes.grasslands");
        _sut.BattleMap.GetHex(new HexCoordinates(1, 1))!.GetTerrain(MakaMekTerrains.Water)
            .ShouldNotBeNull().Height.ShouldBe(0);
        map.Biome.ShouldBe("makamek.biomes.moon");

        _commandPublisher.Received(1).PublishCommand(Arg.Is<SetBattleMapCommand>(cmd =>
            cmd.MapData.Biome == "makamek.biomes.grasslands" &&
            cmd.MapData.HexData.Count == 1 &&
            cmd.MapData.HexData[0].Terrains.Any(t =>
                t.Type == MakaMekTerrains.Water && t.Height == 0)));
    }

    [Fact]
    public void SetBattleMap_ShouldKeepCompatibleMapInstance_WhenBiomeSupportsTerrains()
    {
        var map = BattleMapFactory.CreateEmpty(3, 3, "makamek.biomes.desert");
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new RoughTerrain());
        ((BattleMap)map).AddHex(hex);
        _commandPublisher.ClearReceivedCalls();

        _sut.SetBattleMap(map);

        _sut.BattleMap.ShouldBeSameAs(map);
        _commandPublisher.Received(1).PublishCommand(Arg.Is<SetBattleMapCommand>(cmd =>
            cmd.MapData.Biome == "makamek.biomes.desert"));
    }

    [Fact]
    public void TryStartGame_DoesNotTransition_WhenNoPlayersAreReady()
    {
        // Arrange - a map is set but no players have joined, so the transition gate
        // (AllPlayersReady && BattleMap != null) is not satisfied.

        // Act
        _sut.TryStartGame();

        // Assert - the phase is left in Start; no phase change command is published
        _commandPublisher.DidNotReceive().PublishCommand(Arg.Any<ChangePhaseCommand>());
        _sut.TurnPhase.ShouldBe(PhaseNames.Start);
    }

    [Fact]
    public void TransitionToNextPhase_ShouldResetTotalPhaseDamageForAllUnits_WhenPhaseChanges()
    {
        // Arrange
        var playerId = Guid.NewGuid();
        var unitData = _mtfDataProvider.LoadMechFromTextData(File.ReadAllLines("Resources/LCT-1V.mtf"));
        unitData.Id = Guid.NewGuid();
        _diceRoller.Roll2D6().Returns([new DiceResult(3), new DiceResult(4)]);

        _sut.HandleCommand(new JoinGameCommand
        {
            PlayerId = playerId,
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [unitData],
            Tint = "#FF0000",
            PilotAssignments = []
        });

        _sut.HandleCommand(new UpdatePlayerStatusCommand
        {
            PlayerId = playerId,
            GameOriginId = Guid.NewGuid(),
            PlayerStatus = PlayerStatus.Ready
        });

        // Get the unit and apply some damage to accumulate TotalPhaseDamage
        var player = _sut.Players.First(p => p.Id == playerId);
        var unit = player.Units.First();

        // Apply damage to the unit
        var hitLocations = new List<LocationHitData>
        {
            CreateHitDataForLocation(PartLocation.CenterTorso, 5, [],[]),
        };
        unit.ApplyDamage(hitLocations, HitDirection.Front);

        // Verify damage was accumulated
        unit.TotalPhaseDamage.ShouldBe(5);

        // Act - Transition to the next phase (from Deployment to Initiative)
        _sut.TransitionToNextPhase(PhaseNames.Deployment);

        // Assert - TotalPhaseDamage should be reset to 0
        unit.TotalPhaseDamage.ShouldBe(0);
    }
    
    [Fact]
    public void StopGame_ShouldSetIsGameOverToTrue_WhenCalled()
    {
        // Arrange
        // Act
        _sut.StopGame(GameEndReason.PlayersLeft);
        
        // Assert
        _sut.IsGameOver.ShouldBeTrue();
    }
    
    [Fact]
    public void StopGame_ShouldPublishGameEndedCommand_WhenCalled()
    {
        // Arrange
        _commandPublisher.ClearReceivedCalls();
        
        // Act
        _sut.StopGame(GameEndReason.PlayersLeft);
        
        // Assert
        _commandPublisher.Received(1).PublishCommand(Arg.Is<GameEndedCommand>(cmd => 
            cmd.Reason == GameEndReason.PlayersLeft &&
            cmd.GameOriginId == _sut.Id
        ));
    }
    
    [Fact]
    public void Dispose_ShouldUnsubscribeFromCommandPublisher_WhenCalled()
    {
        // Arrange
        _commandPublisher.ClearReceivedCalls();
        
        // Act
        _sut.Dispose();
        
        // Assert
        _commandPublisher.Received(1).Unsubscribe(Arg.Any<Action<IGameCommand>>());
        _sut.IsDisposed.ShouldBeTrue();
    }
    
    [Fact]
    public void Dispose_ShouldUnsubscribeOnlyOnce_WhenCalledMultipleTimes()
    {
        // Arrange
        _commandPublisher.ClearReceivedCalls();
    
        // Act
        _sut.Dispose();
        _sut.Dispose(); // The second call should be no-op
    
        // Assert
        _commandPublisher.Received(1).Unsubscribe(Arg.Any<Action<IGameCommand>>());
        _sut.IsDisposed.ShouldBeTrue();
    }

    [Fact]
    public void HandleCommand_ShouldAddCommandToLog_WhenCommandIsValid()
    {
        // Arrange
        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [],
            Tint = "#FF0000",
            PilotAssignments = []
        };

        // Act
        _sut.HandleCommand(joinCommand);

        // Assert
        _sut.CommandLog.Count.ShouldBe(1);
        _sut.CommandLog[0].ShouldBeEquivalentTo(joinCommand);
    }

    [Fact]
    public void HandleCommand_ShouldNotAddDuplicateCommandToLog()
    {
        // Arrange
        var playerId = Guid.NewGuid();
        var idempotencyKey = Guid.NewGuid();

        var command = new JoinGameCommand
        {
            PlayerId = playerId,
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [],
            Tint = "#FF0000",
            PilotAssignments = [],
            IdempotencyKey = idempotencyKey
        };

        // Act
        _sut.HandleCommand(command);
        _sut.HandleCommand(command); // Duplicate

        // Assert - only the first command should be logged
        _sut.CommandLog.Count.ShouldBe(1);
        _sut.CommandLog[0].ShouldBeEquivalentTo(command);
    }

    [Fact]
    public void HandleCommand_ShouldNotBroadcastJoin_WhenSamePlayerUsesDifferentIdempotencyKey()
    {
        // Arrange
        var playerId = Guid.NewGuid();
        var firstCommand = new JoinGameCommand
        {
            PlayerId = playerId,
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [],
            Tint = "#FF0000",
            PilotAssignments = [],
            IdempotencyKey = Guid.NewGuid()
        };
        var duplicateCommand = firstCommand with
        {
            IdempotencyKey = Guid.NewGuid()
        };

        _commandPublisher.ClearReceivedCalls();

        // Act
        _sut.HandleCommand(firstCommand);
        _sut.HandleCommand(duplicateCommand);

        // Assert
        _sut.Players.Count.ShouldBe(1);
        _commandPublisher.Received(1).PublishCommand(Arg.Is<JoinGameCommand>(command =>
            command.PlayerId == playerId));
        _commandPublisher.Received(1).PublishCommand(Arg.Is<ErrorCommand>(command =>
            command.IdempotencyKey == duplicateCommand.IdempotencyKey &&
            command.ErrorCode == ErrorCode.ValidationFailed));
    }

    [Fact]
    public void HandleCommand_ShouldNotAddCommandToLog_WhenValidationFails()
    {
        // Arrange
        var invalidCommand = new DeployUnitCommand
        {
            PlayerId = Guid.Empty,
            UnitId = Guid.NewGuid(),
            GameOriginId = Guid.NewGuid(),
            Position = new HexCoordinateData(2, 3),
            Direction = 0
        };

        // Act
        _sut.HandleCommand(invalidCommand);

        // Assert
        _sut.CommandLog.ShouldBeEmpty();
    }

    [Fact]
    public void HandleCommand_ShouldLogWarning_WhenDuplicateCommandDetected()
    {
        // Arrange
        var idempotencyKey = Guid.NewGuid();
        var command = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [],
            Tint = "#FF0000",
            PilotAssignments = [],
            IdempotencyKey = idempotencyKey
        };

        // Act
        _sut.HandleCommand(command);
        _sut.HandleCommand(command); // Duplicate

        // Assert
        _logger.Received(1).Log(
            LogLevel.Warning,
            Arg.Any<EventId>(),
            Arg.Is<object>(o => o.ToString()!.Contains("was rejected - duplicate command")),
            Arg.Any<Exception?>(),
            Arg.Any<Func<object, Exception?, string>>()!);
    }

    [Fact]
    public void RejectPhaseCommand_ShouldLogWarning()
    {
        // Arrange
        var idempotencyKey = Guid.NewGuid();
        var command = new DeployUnitCommand
        {
            PlayerId = Guid.NewGuid(),
            UnitId = Guid.NewGuid(),
            GameOriginId = _sut.Id,
            Position = new HexCoordinateData(2, 3),
            Direction = 0,
            IdempotencyKey = idempotencyKey
        };

        // Act
        _sut.CommandProcessor.RejectPhaseCommand(command, ErrorCode.InvalidGameState);

        // Assert
        _logger.Received(1).Log(
            LogLevel.Warning,
            Arg.Any<EventId>(),
            Arg.Is<object>(state =>
                state.ToString()!.Contains(nameof(DeployUnitCommand)) &&
                state.ToString()!.Contains(idempotencyKey.ToString()) &&
                state.ToString()!.Contains("was rejected - validation failed: InvalidGameState")),
            Arg.Any<Exception?>(),
            Arg.Any<Func<object, Exception?, string>>()!);
    }

    [Fact]
    public void HandleCommand_ShouldLogWarning_WhenValidationFails()
    {
        // Arrange
        var invalidCommand = new DeployUnitCommand
        {
            PlayerId = Guid.Empty,
            UnitId = Guid.NewGuid(),
            GameOriginId = Guid.NewGuid(),
            Position = new HexCoordinateData(2, 3),
            Direction = 0
        };

        // Act
        _sut.HandleCommand(invalidCommand);

        // Assert
        _logger.Received(1).Log(
            LogLevel.Warning,
            Arg.Any<EventId>(),
            Arg.Is<object>(o => o.ToString()!.Contains("was rejected - validation failed")),
            Arg.Any<Exception?>(),
            Arg.Any<Func<object, Exception?, string>>()!);
    }

    private static LocationHitData CreateHitDataForLocation(PartLocation partLocation,
        int damage,
        int[]? aimedShotRoll = null,
        int[]? locationRoll = null)
    {
        return new LocationHitData(
        [
            new LocationDamageData(partLocation,
                damage-1,
                1,
                false)
        ], aimedShotRoll??[], locationRoll??[], partLocation);
    }

    [Fact]
    public void HandleCommand_ShouldPublishErrorCommand_WhenValidationFails()
    {
        // Arrange
        var idempotencyKey = Guid.NewGuid();

        var invalidCommand = new DeployUnitCommand
        {
            PlayerId = Guid.Empty,
            UnitId = Guid.NewGuid(),
            GameOriginId = Guid.NewGuid(),
            Position = new HexCoordinateData(2, 3),
            Direction = 0,
            IdempotencyKey = idempotencyKey
        };

        _commandPublisher.ClearReceivedCalls();

        // Act
        _sut.HandleCommand(invalidCommand);

        // Assert
        _commandPublisher.Received(1).PublishCommand(Arg.Is<ErrorCommand>(cmd =>
            cmd.GameOriginId == _sut.Id &&
            cmd.IdempotencyKey == idempotencyKey &&
            cmd.ErrorCode == ErrorCode.ValidationFailed
        ));
    }

    [Fact]
    public void HandleCommand_ShouldRejectDuplicateCommand_WhenSameIdempotencyKey()
    {
        // Arrange
        var playerId = Guid.NewGuid();
        var idempotencyKey = Guid.NewGuid();

        var command1 = new JoinGameCommand
        {
            PlayerId = playerId,
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [],
            Tint = "#FF0000",
            PilotAssignments = [],
            IdempotencyKey = idempotencyKey
        };

        var command2 = new JoinGameCommand
        {
            PlayerId = playerId,
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [],
            Tint = "#FF0000",
            PilotAssignments = [],
            IdempotencyKey = idempotencyKey // Same key
        };

        _commandPublisher.ClearReceivedCalls();

        // Act
        _sut.HandleCommand(command1);
        _sut.HandleCommand(command2); // Duplicate

        // Assert
        _sut.Players.Count.ShouldBe(1); // Only one player added

        // Verify ErrorCommand was published for the duplicate
        _commandPublisher.Received(1).PublishCommand(Arg.Is<ErrorCommand>(cmd =>
            cmd.IdempotencyKey == idempotencyKey &&
            cmd.ErrorCode == ErrorCode.DuplicateCommand
        ));
    }

    [Fact]
    public void HandleCommand_ShouldAcceptCommand_WhenDifferentIdempotencyKey()
    {
        // Arrange
        var playerId1 = Guid.NewGuid();
        var playerId2 = Guid.NewGuid();

        var command1 = new JoinGameCommand
        {
            PlayerId = playerId1,
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [],
            Tint = "#FF0000",
            PilotAssignments = [],
            IdempotencyKey = Guid.NewGuid()
        };

        var command2 = new JoinGameCommand
        {
            PlayerId = playerId2,
            PlayerName = "Player2",
            GameOriginId = Guid.NewGuid(),
            Units = [],
            Tint = "#00FF00",
            PilotAssignments = [],
            IdempotencyKey = Guid.NewGuid() // Different key
        };

        // Act
        _sut.HandleCommand(command1);
        _sut.HandleCommand(command2);

        // Assert
        _sut.Players.Count.ShouldBe(2); // Both players added
    }

    [Fact]
    public void HandleCommand_ShouldPreserveIdempotencyKey_WhenRebroadcasting()
    {
        // Arrange
        var playerId = Guid.NewGuid();
        var idempotencyKey = Guid.NewGuid();

        var command = new JoinGameCommand
        {
            PlayerId = playerId,
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [],
            Tint = "#FF0000",
            PilotAssignments = [],
            IdempotencyKey = idempotencyKey
        };

        _commandPublisher.ClearReceivedCalls();

        // Act
        _sut.HandleCommand(command);

        // Assert
        _commandPublisher.Received(1).PublishCommand(Arg.Is<JoinGameCommand>(cmd =>
            cmd.IdempotencyKey == idempotencyKey
        ));
    }

    [Fact]
    public void SetPhase_ShouldClearProcessedCommandKeys_WhenPhaseChanges()
    {
        // Arrange
        var playerId = Guid.NewGuid();
        var idempotencyKey = Guid.NewGuid();

        var command1 = new JoinGameCommand
        {
            PlayerId = playerId,
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [],
            Tint = "#FF0000",
            PilotAssignments = [],
            IdempotencyKey = idempotencyKey
        };

        // Process command in the first phase
        _sut.HandleCommand(command1);

        // Change phase
        _sut.SetPhase(PhaseNames.Movement);

        // Try to send the same command again (should be accepted after phase change)
        var command2 = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(), // Different player to avoid validation error
            PlayerName = "Player2",
            GameOriginId = Guid.NewGuid(),
            Units = [],
            Tint = "#00FF00",
            PilotAssignments = [],
            IdempotencyKey = idempotencyKey // Same key as before
        };

        _commandPublisher.ClearReceivedCalls();

        // Act
        _sut.HandleCommand(command2);

        // Assert - should not send an error command since keys were cleared
        _commandPublisher.DidNotReceive().PublishCommand(Arg.Any<ErrorCommand>());
    }
    
    [Fact]
    public void TryUpdateServerConfig_WithNoPlayers_UpdatesConfig()
    {
        var config = new GameServerConfig { MaxBattleValuePerPlayer = 5000 };

        var updated = _sut.TryUpdateServerConfig(config);

        updated.ShouldBeTrue();
        _sut.ServerConfig.ShouldBe(config);
    }

    [Fact]
    public void TryUpdateServerConfig_AfterFirstJoin_RejectsWithoutChanging()
    {
        _sut.HandleCommand(new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [],
            Tint = "#FF0000",
            PilotAssignments = []
        });
        _commandPublisher.ClearReceivedCalls();
        var config = new GameServerConfig { MaxBattleValuePerPlayer = 5000 };

        var updated = _sut.TryUpdateServerConfig(config);

        updated.ShouldBeFalse();
        _sut.ServerConfig.ShouldBe(GameServerConfig.Unlimited);
    }

    [Fact]
    public void HandleCommand_WhenJoinIsRejectedForBattleValue_ReleasesKeySoCorrectedRetryIsProcessed()
    {
        var playerId = Guid.NewGuid();
        var idempotencyKey = Guid.NewGuid();
        _sut.BattleValueCalculator.CalculateBattleValue(Arg.Any<IUnit>())
            .Returns(BattleValueLimitTests.CreateBreakdown(600));
        _sut.TryUpdateServerConfig(new GameServerConfig { MaxBattleValuePerPlayer = 500 });
        _commandPublisher.ClearReceivedCalls();

        _sut.HandleCommand(CreateKeyedJoinCommand(playerId, idempotencyKey, [LoadLocust()]));
        _sut.HandleCommand(CreateKeyedJoinCommand(playerId, idempotencyKey, []));

        _commandPublisher.Received(1).PublishCommand(Arg.Is<ErrorCommand>(cmd =>
            cmd.IdempotencyKey == idempotencyKey && cmd.ErrorCode == ErrorCode.BattleValueLimitExceeded));
        _commandPublisher.DidNotReceive().PublishCommand(Arg.Is<ErrorCommand>(cmd =>
            cmd.ErrorCode == ErrorCode.DuplicateCommand));
        _sut.Players.ShouldHaveSingleItem().Id.ShouldBe(playerId);
        _sut.CommandLog.ShouldHaveSingleItem();
    }

    [Fact]
    public void HandleCommand_WhenKeylessJoinIsRejectedForBattleValue_PublishesErrorAndDoesNotRecordIt()
    {
        var playerId = Guid.NewGuid();
        _sut.BattleValueCalculator.CalculateBattleValue(Arg.Any<IUnit>())
            .Returns(BattleValueLimitTests.CreateBreakdown(600));
        _sut.TryUpdateServerConfig(new GameServerConfig { MaxBattleValuePerPlayer = 500 });
        _commandPublisher.ClearReceivedCalls();

        _sut.HandleCommand(CreateKeyedJoinCommand(playerId, null, [LoadLocust()]));

        _commandPublisher.Received(1).PublishCommand(Arg.Is<ErrorCommand>(cmd =>
            cmd.GameOriginId == _sut.Id &&
            cmd.IdempotencyKey == null &&
            cmd.ErrorCode == ErrorCode.BattleValueLimitExceeded));
        _commandPublisher.DidNotReceive().PublishCommand(Arg.Any<JoinGameCommand>());
        _sut.Players.ShouldBeEmpty();
        _sut.CommandLog.ShouldBeEmpty();
    }

    private UnitData LoadLocust()
    {
        var unitData = _mtfDataProvider.LoadMechFromTextData(File.ReadAllLines("Resources/LCT-1V.mtf"));
        unitData.Id = Guid.NewGuid();
        return unitData;
    }

    private static JoinGameCommand CreateKeyedJoinCommand(Guid playerId, Guid? idempotencyKey, List<UnitData> units) =>
        new()
        {
            PlayerId = playerId,
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = units,
            Tint = "#FF0000",
            PilotAssignments = [],
            IdempotencyKey = idempotencyKey
        };

    [Fact]
    public void SetActivePlayer_ShouldSetPhaseStepToNull_WhenPlayerIsNull()
    {
        // Act
        _sut.SetActivePlayer(null, 0);
        
        // Assert
        _sut.PhaseStepState.ShouldBeNull();
        _commandPublisher.DidNotReceive().PublishCommand(Arg.Any<ChangeActivePlayerCommand>());
    }

    private sealed class TestBiomeLookup : IBiomeTerrainSupportLookup
    {
        private readonly Dictionary<string, IReadOnlySet<MakaMekTerrains>?> _entries;

        public TestBiomeLookup(params (string Id, IReadOnlySet<MakaMekTerrains>? Supported)[] entries)
        {
            _entries = entries.ToDictionary(entry => entry.Id, entry => entry.Supported);
        }

        public bool TryGetSupportedTerrains(
            string biomeId,
            out IReadOnlySet<MakaMekTerrains>? supportedTerrains) =>
            _entries.TryGetValue(biomeId, out supportedTerrains);
    }
}
