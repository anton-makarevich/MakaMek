using AsyncAwaitBestPractices.MVVM;
using Microsoft.Extensions.Logging;
using System.Reactive.Concurrency;
using System.Reactive.Subjects;
using NSubstitute;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Data.Game.Mechanics;
using Sanet.MakaMek.Core.Data.Game.Mechanics.PhysicalAttacks;
using Sanet.MakaMek.Core.Data.Game.Mechanics.PilotingSkillRollContexts;
using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Core.Events;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Dice;
using Sanet.MakaMek.Core.Models.Game.Mechanics;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Mechs.Falling;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Modifiers.Attack;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Components.Internal;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons.Energy;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Sanet.MakaMek.Core.Services.Cryptography;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Core.Utils;
using Sanet.Localization;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Generators;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.Models.Highlights;
using Sanet.MakaMek.Map.Models.MovementCosts;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Map.Services;
using Sanet.MakaMek.Presentation.Models.Combat;
using Sanet.MakaMek.Presentation.Models.Movement;
using Sanet.MakaMek.Presentation.Models.Settings;
using Sanet.MakaMek.Presentation.UiStates;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.Settings;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MakaMek.Services;
using Sanet.MVVM.Core.Models;
using Sanet.MVVM.Core.Services;
using Shouldly;
using Sanet.MakaMek.Core.Models.Game.Mechanics.PhysicalAttack;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels;

public class BattleMapViewModelTests
{
    private readonly BattleMapViewModel _sut;
    private ClientGame _game;
    private readonly GamePresentationService _gamePresentation =
        new(Substitute.For<IFileCachingService>(),
            Substitute.For<ILogger<GamePresentationService>>());
    private readonly ILocalizationService _localizationService = Substitute.For<ILocalizationService>();
    private readonly IGameManager _gameManager = Substitute.For<IGameManager>();
    private readonly IBattleMapFactory _mapFactory = Substitute.For<IBattleMapFactory>();
    private readonly ICommandPublisher _commandPublisher = Substitute.For<ICommandPublisher>();
    private readonly IHashService _hashService = Substitute.For<IHashService>();
    private readonly IMechFactory _mechFactory;
    private static readonly IBattleMapFactory BattleMapFactory = new BattleMapFactory();
    
    private readonly Guid _idempotencyKey = Guid.NewGuid();

    public BattleMapViewModelTests()
    {
        _hashService.ComputeCommandIdempotencyKey(
            Arg.Any<Guid>(),
            Arg.Any<Guid>(),
            Arg.Any<Type>(),
            Arg.Any<int>(),
            Arg.Any<string>(),
            Arg.Any<Guid?>(),
            Arg.Any<int>(),
            Arg.Any<string?>())
            .Returns(_idempotencyKey);
        var imageService = Substitute.For<IImageService>();
        var dispatcherService = Substitute.For<IDispatcherService>();
        _sut = TestHelpers.BattleMapViewModelTestFactory.Create(imageService,
            Substitute.For<ITerrainAssetService>(),
            _localizationService,
            dispatcherService,
            Substitute.For<IRulesProvider>(),
            Substitute.For<IPlatformService>(),
            TestCombatUiStateFactory.Create(_localizationService),
            Substitute.For<ICommandPublisher>(),
            Substitute.For<ILogger<BattleMapViewModel>>(),
            gamePresentation: _gamePresentation,
            gameManager: _gameManager);
        
        // Configure the dispatcher to execute actions immediately
        dispatcherService.RunOnUIThread(Arg.InvokeDelegate<Action>());
        dispatcherService.Scheduler.Returns(Scheduler.Immediate);
        var rules = new TotalWarfareRulesProvider();
        
        _localizationService.GetString("Action_SelectUnitToFire").Returns("Select unit to fire weapons");
        _localizationService.GetString("Action_SelectUnitToMove").Returns("Select unit to move");
        _localizationService.GetString("Action_SelectUnitToDeploy").Returns("Select Unit");
        _localizationService.GetString("EndPhase_PlayerActionLabel").Returns("End turn");
        _localizationService.GetString("Action_MovementPoints").Returns("{0} | MP: {1}");
        _localizationService.GetString("MovementType_Walk").Returns("Walk");
        _localizationService.GetString("MovementType_Run").Returns("Run");
        _localizationService.GetString("Phase_Deployment").Returns("Deployment");
        _localizationService.GetString("BattleMap_YourTurn").Returns("Your turn");
        _mechFactory = new MechFactory(
            rules,
            new ClassicBattletechComponentProvider(),
            _localizationService);
        _game = CreateClientGame();
        _sut.Game = _game;
    }

    private static void SetCurrentState(BattleMapViewModel sut, IUiState state)
    {
        var property = typeof(BattleMapViewModel).GetProperty(nameof(BattleMapViewModel.CurrentState))
            ?? throw new MissingMemberException(nameof(BattleMapViewModel), nameof(BattleMapViewModel.CurrentState));
        var setter = property.GetSetMethod(true)
            ?? throw new MissingMethodException(nameof(BattleMapViewModel), "set_CurrentState");
        setter.Invoke(sut, [state]);
    }

    [Fact]
    public void GameUpdates_RaiseNotifyPropertyChanged()
    {

        // Act and Assert
        _game.HandleCommand(new TurnIncrementedCommand
        {
            GameOriginId = Guid.NewGuid(),
            TurnNumber = 1
        });
        _sut.Turn.ShouldBe(1);
        _game.HandleCommand(new ChangePhaseCommand
        {
            GameOriginId = Guid.NewGuid(),
            Phase = PhaseNames.Deployment
        });
        _sut.TurnPhaseName.ShouldBe("Deployment");
        var player = new Player(Guid.NewGuid(), "Player1", PlayerControlType.Human, "#FF0000");
        _game.JoinGameWithUnits(player, [],[]);
        _game.HandleCommand(new JoinGameCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            PlayerName = player.Name,
            Units = [],
            Tint = player.Tint,
            PilotAssignments = []
        });

        _game.HandleCommand(new ChangeActivePlayerCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            UnitsToPlay = 0
        });
        _sut.ActivePlayerName.ShouldBe("Player1");
        _sut.ActivePlayerTint.ShouldBe("#FF0000");
    }

    [Fact]
    public void ActivePlayerName_WithoutAPresentedPhaseStep_IsEmpty()
    {
        _sut.ActivePlayerName.ShouldBeEmpty();
    }

    /// <summary>
    /// Joins a player to the game. Local players are also registered with <see cref="ClientGame"/>
    /// through JoinGameWithUnits; remote players only arrive as a broadcast join.
    /// </summary>
    private Player JoinPlayer(string name, string tint, bool isLocal = true)
    {
        var player = new Player(Guid.NewGuid(), name, PlayerControlType.Human, tint);
        if (isLocal) _game.JoinGameWithUnits(player, [], []);
        _game.HandleCommand(new JoinGameCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            PlayerName = player.Name,
            Units = [],
            Tint = player.Tint,
            PilotAssignments = []
        });
        return player;
    }

    private void SetActivePlayer(Guid playerId) => _game.HandleCommand(new ChangeActivePlayerCommand
    {
        GameOriginId = Guid.NewGuid(),
        PlayerId = playerId,
        UnitsToPlay = 0
    });

    /// <summary>
    /// Joins a local player that owns a unit, so it counts towards <see cref="IGame.Players"/>.
    /// JoinPlayer deliberately joins without units, which leaves the player unable to act.
    /// </summary>
    private Player JoinPlayerWithUnit(
        string name,
        string tint,
        int unitCount = 1,
        List<ComponentData>? equipment = null)
    {
        var player = new Player(Guid.NewGuid(), name, PlayerControlType.Human, tint);
        JoinGameCommand? sentJoinCommand = null;
        _commandPublisher.When(publisher => publisher.PublishCommand(Arg.Any<IGameCommand>()))
            .Do(callInfo =>
            {
                if (callInfo.Arg<IGameCommand>() is JoinGameCommand joinCommand)
                    sentJoinCommand = joinCommand;
            });
        _game.JoinGameWithUnits(player,
            Enumerable.Range(0, unitCount)
                .Select(_ => MechFactoryTests.CreateDummyMechData(equipment) with { Id = Guid.NewGuid() }).ToList(), []);
        sentJoinCommand.ShouldNotBeNull();
        _game.HandleCommand(sentJoinCommand.Value with { GameOriginId = Guid.NewGuid() });
        return player;
    }

    /// <summary>
    /// Joins a remote player that owns a unit, the way the server broadcasts another client's join.
    /// </summary>
    private Player JoinRemotePlayerWithUnit(string name, string tint) =>
        JoinRemotePlayerWithUnit(_game, name, tint);

    private static Player JoinRemotePlayerWithUnit(IClientGame game, string name, string tint)
    {
        var player = new Player(Guid.NewGuid(), name, PlayerControlType.Remote, tint);
        game.HandleCommand(new JoinGameCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            PlayerName = player.Name,
            Tint = player.Tint,
            Units = [MechFactoryTests.CreateDummyMechData() with { Id = Guid.NewGuid() }],
            PilotAssignments = []
        });
        return player;
    }

    private void DeployOnFreshMap(IUnit unit)
    {
        _game.SetBattleMap(BattleMapFactory.GenerateMap(2, 2,
            new SingleTerrainGenerator(2, 2, new ClearTerrain())));
        var position = new HexPosition(new HexCoordinates(0, 0), HexDirection.Top);
        unit.Deploy(position, _game.BattleMap!.GetHex(position.Coordinates));
    }

    private static void AssignConsciousPilot(IUnit unit)
    {
        var pilot = Substitute.For<IPilot>();
        pilot.IsConscious.Returns(true);
        unit.AssignPilot(pilot);
    }

    private (Player Player, List<IUnit> Units) SetUpMovementPhase(int unitCount = 1)
    {
        var player = JoinPlayerWithUnit("Mover", "#FF0000", unitCount);
        var units = _game.Players.Single(p => p.Id == player.Id).Units.ToList();
        _game.SetBattleMap(BattleMapFactory.GenerateMap(6, 6,
            new SingleTerrainGenerator(6, 6, new ClearTerrain())));
        for (var i = 0; i < units.Count; i++)
        {
            AssignConsciousPilot(units[i]);
            var position = new HexPosition(new HexCoordinates(i + 1, 1), HexDirection.Top);
            units[i].Deploy(position, _game.BattleMap!.GetHex(position.Coordinates));
        }

        SetPhase(PhaseNames.Movement);
        SetActivePlayerWithUnits(player.Id, unitCount);
        return (player, units);
    }

    private static MovementPath CreateMovementPreviewPath() =>
        new(
            [
                new PathSegment(
                    new HexPosition(new HexCoordinates(1, 1), HexDirection.Top),
                    new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom),
                    [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }])
            ],
            MovementType.Walk);

    private void SetPhase(PhaseNames phase)
        => _game.HandleCommand(new ChangePhaseCommand { GameOriginId = Guid.NewGuid(), Phase = phase });

    private void RollInitiative(Guid playerId, int roll)
        => _game.HandleCommand(new DiceRolledCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = playerId,
            Roll = roll
        });

    private List<TurnNotification> InitiativeAnnouncements() => _sut.TurnNotifications
        .Where(notification => notification.Kind == TurnNotificationKind.Initiative)
        .ToList();

    [Fact]
    public void MoveUnitCommand_IsPublishedOnThePlaybackStream_WhenUnitAnimationsAreEnabled()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        try
        {
            var player = JoinPlayerWithUnit("Mover", "#FF0000");
            var unit = _game.Players.Single(p => p.Id == player.Id).Units.Single();
            DeployOnFreshMap(unit);
            MoveUnitCommand? received = null;
            using var subscription = _sut.UnitMoveCommands.Subscribe(command => received = command);

            // Act
            _game.HandleCommand(CreateWalkMove(unit.Id, player.Id));

            // Assert
            received.ShouldNotBeNull();
            received!.Value.UnitId.ShouldBe(unit.Id);
            received.Value.MovementPath.ShouldHaveSingleItem();
            received.Value.MovementType.ShouldBe(MovementType.Walk);
        }
        finally
        {
            _gamePresentation.SetUnitAnimationEnabled(false);
        }
    }

    [Fact]
    public void UnitAnimationDuration_WithoutPresentationService_FallsBackToDefaultDuration()
    {
        // Arrange
        var sut = CreateViewModel();

        // Assert
        sut.UnitAnimationDuration.ShouldBe(UnitAnimationSettings.Default.Duration);
    }

    [Fact]
    public void MoveUnitCommand_IsNotPublished_WhenUnitAnimationsAreDisabled()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(false);
        var player = JoinPlayerWithUnit("Mover", "#FF0000");
        var unit = _game.Players.Single(p => p.Id == player.Id).Units.Single();
        DeployOnFreshMap(unit);
        MoveUnitCommand? received = null;
        using var subscription = _sut.UnitMoveCommands.Subscribe(command => received = command);

        // Act
        _game.HandleCommand(CreateWalkMove(unit.Id, player.Id));

        // Assert
        received.ShouldBeNull();
    }

    [Fact]
    public void MoveUnitCommand_IsNotPublished_WhenThereIsNoPresentationService()
    {
        // Arrange
        var player = JoinPlayerWithUnit("Mover", "#FF0000");
        var unit = _game.Players.Single(p => p.Id == player.Id).Units.Single();
        DeployOnFreshMap(unit);
        var sut = CreateViewModel();
        sut.Game = _game;
        MoveUnitCommand? received = null;
        using var subscription = sut.UnitMoveCommands.Subscribe(command => received = command);

        // Act
        _game.HandleCommand(CreateWalkMove(unit.Id, player.Id));

        // Assert
        received.ShouldBeNull();
    }

    [Fact]
    public void PhaseChange_IsDeferredUntilThePhaseAnimationDeadlineExpires()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        _localizationService.GetString("Phase_Movement").Returns("Movement");
        _localizationService.GetString("Phase_WeaponsAttack").Returns("Weapons Attack");
        try
        {
            var player = JoinPlayerWithUnit("Mover", "#FF0000");
            var unit = _game.Players.Single(p => p.Id == player.Id).Units.Single();
            DeployOnFreshMap(unit);
            SetPhase(PhaseNames.Movement);
            SetActivePlayerWithUnits(player.Id, 1);
            _sut.CurrentState.ShouldBeOfType<MovementState>();

            // Movement playback reports its configured length; the gate waits at most that long.
            _sut.NotifyPhaseAnimationStarted(TimeSpan.FromSeconds(5));

            // Act - the server changes the phase and the active player while the animation runs.
            SetPhase(PhaseNames.WeaponsAttack);
            SetActivePlayerWithUnits(player.Id, 1);

            // A state refresh (for example from a selection change) must not leak the new phase.
            _sut.NotifyStateChanged();

            // Assert
            _sut.IsPhaseAnimationActive.ShouldBeTrue();
            _sut.IsPresentationCatchingUp.ShouldBeTrue();
            _sut.CurrentState.ShouldBeOfType<MovementState>();
            _sut.CurrentState.IsActionRequired.ShouldBeFalse("input is locked while the phase change waits");
            _sut.TurnPhaseName.ShouldBe("Movement");
            _sut.ActivePlayerName.ShouldBe("Mover");

            _sut.ExpirePhaseAnimationDeadline();

            _sut.IsPresentationCatchingUp.ShouldBeFalse();
            _sut.CurrentState.ShouldBeOfType<WeaponsAttackState>();
            _sut.TurnPhaseName.ShouldBe("Weapons Attack");
            _sut.ActivePlayerName.ShouldBe("Mover");
        }
        finally
        {
            _gamePresentation.SetUnitAnimationEnabled(false);
        }
    }

    [Fact]
    public void NotifyPhaseAnimationStarted_KeepsWaiting_WhenACommandIsAlreadyQueued()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        _localizationService.GetString("Phase_Movement").Returns("Movement");
        _localizationService.GetString("Phase_WeaponsAttack").Returns("Weapons Attack");
        try
        {
            var player = JoinPlayerWithUnit("Mover", "#FF0000");
            var unit = _game.Players.Single(p => p.Id == player.Id).Units.Single();
            DeployOnFreshMap(unit);
            SetPhase(PhaseNames.Movement);
            SetActivePlayerWithUnits(player.Id, 1);
            _sut.CurrentState.ShouldBeOfType<MovementState>();

            _sut.NotifyPhaseAnimationStarted(TimeSpan.FromSeconds(5));
            SetPhase(PhaseNames.WeaponsAttack);
            SetActivePlayerWithUnits(player.Id, 1);
            _sut.IsPresentationCatchingUp.ShouldBeTrue();

            // Act - another animation reports its start while the phase change is already queued.
            _sut.NotifyPhaseAnimationStarted(TimeSpan.FromSeconds(30));

            // Assert - the queued phase change stays held behind the extended deadline.
            _sut.IsPresentationCatchingUp.ShouldBeTrue();
            _sut.CurrentState.ShouldBeOfType<MovementState>();
            _sut.TurnPhaseName.ShouldBe("Movement");

            _sut.ExpirePhaseAnimationDeadline();

            _sut.IsPresentationCatchingUp.ShouldBeFalse();
            _sut.CurrentState.ShouldBeOfType<WeaponsAttackState>();
        }
        finally
        {
            _gamePresentation.SetUnitAnimationEnabled(false);
        }
    }

    [Fact]
    public async Task InputAndActionLabels_AreSuppressed_WhilePresentationIsCatchingUp()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        _localizationService.GetString("Phase_Movement").Returns("Movement");
        _localizationService.GetString("Phase_WeaponsAttack").Returns("Weapons Attack");
        try
        {
            var player = JoinPlayerWithUnit("Mover", "#FF0000");
            var unit = _game.Players.Single(p => p.Id == player.Id).Units.Single();
            DeployOnFreshMap(unit);
            SetPhase(PhaseNames.Movement);
            SetActivePlayerWithUnits(player.Id, 1);
            _sut.SelectedUnit = unit;
            _sut.SelectedUnit.ShouldBe(unit);
            var movementState = _sut.CurrentState;

            _sut.NotifyPhaseAnimationStarted(TimeSpan.FromSeconds(5));
            SetPhase(PhaseNames.WeaponsAttack);
            SetActivePlayerWithUnits(player.Id, 1);
            _sut.IsPresentationCatchingUp.ShouldBeTrue();

            // Act & Assert - labels and actions describe the phase the player can see.
            _sut.ActionInfoLabel.ShouldBeEmpty();
            _sut.PlayerActionLabel.ShouldBeEmpty();
            _sut.IsUserActionLabelVisible.ShouldBeFalse();
            _sut.IsPlayerActionButtonVisible.ShouldBeFalse();
            _sut.AvailableActions.ShouldBeEmpty();

            // Input is ignored so the player cannot act for a phase that is not on screen yet.
            _sut.SelectedUnit = null;
            _sut.SelectedUnit.ShouldBe(unit);
            _sut.SelectSquadUnit(unit);
            _sut.SelectedUnit.ShouldBe(unit);
            await _sut.SelectNextAvailableUnit();
            _sut.SelectedUnit.ShouldBe(unit);
            _sut.HandlePlayerAction();
            _sut.CurrentState.ShouldBeSameAs(movementState);

            _sut.ExpirePhaseAnimationDeadline();
        }
        finally
        {
            _gamePresentation.SetUnitAnimationEnabled(false);
        }
    }

    [Fact]
    public void PhaseChange_IsNotDeferredWithoutAPhaseAnimation()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        _localizationService.GetString("Phase_Movement").Returns("Movement");
        _localizationService.GetString("Phase_WeaponsAttack").Returns("Weapons Attack");
        try
        {
            var player = JoinPlayerWithUnit("Mover", "#FF0000");
            var unit = _game.Players.Single(p => p.Id == player.Id).Units.Single();
            DeployOnFreshMap(unit);
            SetPhase(PhaseNames.Movement);
            SetActivePlayerWithUnits(player.Id, 1);
            _sut.CurrentState.ShouldBeOfType<MovementState>();

            // Ambient animation does not report a phase-animation start, so no deadline is armed.
            SetPhase(PhaseNames.WeaponsAttack);
            SetActivePlayerWithUnits(player.Id, 1);

            // Assert
            _sut.IsPresentationCatchingUp.ShouldBeFalse();
            _sut.CurrentState.ShouldBeOfType<WeaponsAttackState>();
            _sut.TurnPhaseName.ShouldBe("Weapons Attack");
        }
        finally
        {
            _gamePresentation.SetUnitAnimationEnabled(false);
        }
    }

    [Fact]
    public void CatchUpStartAndEnd_RefreshTheDependentActionBindings()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        _localizationService.GetString("Phase_Movement").Returns("Movement");
        _localizationService.GetString("Command_StartPhase").Returns("Phase {0} started");
        try
        {
            var player = JoinPlayerWithUnit("Mover", "#FF0000");
            var unit = _game.Players.Single(p => p.Id == player.Id).Units.Single();
            DeployOnFreshMap(unit);
            SetPhase(PhaseNames.Movement);
            SetActivePlayerWithUnits(player.Id, 1);
            _sut.CurrentState.ShouldBeOfType<MovementState>();

            _sut.NotifyPhaseAnimationStarted(TimeSpan.FromSeconds(5));

            // Track the catch-up state at the moment the bindings are refreshed: a refresh that
            // still happens while the catch-up runs would leave the action buttons hidden.
            var catchingUpWhenActionsRefreshed = new List<bool>();
            _sut.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(BattleMapViewModel.AvailableActions))
                    catchingUpWhenActionsRefreshed.Add(_sut.IsPresentationCatchingUp);
            };

            // Act - a start-phase command waits behind the animation. It publishes no presented
            // state change, so the end of the catch-up cannot rely on a deferred state refresh.
            _game.HandleCommand(new StartPhaseCommand
            {
                GameOriginId = Guid.NewGuid(),
                Phase = PhaseNames.WeaponsAttack
            });

            // Assert - the bindings that hide the buttons follow the catch-up immediately.
            _sut.IsPresentationCatchingUp.ShouldBeTrue();
            catchingUpWhenActionsRefreshed.ShouldContain(true);

            catchingUpWhenActionsRefreshed.Clear();

            // Act - the catch-up ends without a deferred game state to apply.
            _sut.ExpirePhaseAnimationDeadline();

            // Assert - the same bindings are refreshed so the buttons come back.
            _sut.IsPresentationCatchingUp.ShouldBeFalse();
            catchingUpWhenActionsRefreshed.ShouldContain(false);
        }
        finally
        {
            _gamePresentation.SetUnitAnimationEnabled(false);
        }
    }

    [Fact]
    public void QueuedActivePlayerChanges_AnnounceThePlayerEachCommandNames()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        _localizationService.GetString("BattleMap_Notification_PlayersTurn").Returns("{0}'s turn");
        try
        {
            var first = JoinPlayerWithUnit("First", "#111111");
            var second = JoinPlayer("Second", "#222222", isLocal: false);
            var third = JoinPlayer("Third", "#333333", isLocal: false);
            var unit = _game.Players.Single(p => p.Id == first.Id).Units.Single();
            DeployOnFreshMap(unit);
            SetPhase(PhaseNames.Movement);
            SetActivePlayerWithUnits(first.Id, 1);
            _sut.TurnNotifications.Clear();

            // The animation holds both player changes, so the live active player is already the
            // third one by the time the queued commands replay.
            _sut.NotifyPhaseAnimationStarted(TimeSpan.FromSeconds(5));
            SetActivePlayer(second.Id);
            SetActivePlayer(third.Id);
            _sut.IsPresentationCatchingUp.ShouldBeTrue();

            // Act
            _sut.ExpirePhaseAnimationDeadline();

            // Assert
            _sut.TurnNotifications
                .Where(notification => notification.Kind == TurnNotificationKind.ActivePlayer)
                .Select(notification => notification.Text)
                .ShouldBe(["SECOND'S TURN", "THIRD'S TURN"]);
        }
        finally
        {
            _gamePresentation.SetUnitAnimationEnabled(false);
        }
    }

    [Fact]
    public void ActivePlayerTint_TracksThePresentedSnapshot_WhileAPlayerChangeWaits()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        _localizationService.GetString("Phase_Movement").Returns("Movement");
        try
        {
            var red = JoinPlayerWithUnit("Red", "#FF0000");
            var blue = JoinPlayer("Blue", "#0000FF", isLocal: false);
            var unit = _game.Players.Single(p => p.Id == red.Id).Units.Single();
            DeployOnFreshMap(unit);
            SetPhase(PhaseNames.Movement);
            SetActivePlayerWithUnits(red.Id, 1);
            _sut.ActivePlayerTint.ShouldBe("#FF0000");

            // Act - the blue player's change waits behind the animation.
            _sut.NotifyPhaseAnimationStarted(TimeSpan.FromSeconds(5));
            SetActivePlayer(blue.Id);

            // Assert - the tint belongs to the player whose name is still presented.
            _sut.ActivePlayerName.ShouldBe("Red");
            _sut.ActivePlayerTint.ShouldBe("#FF0000");

            _sut.ExpirePhaseAnimationDeadline();

            _sut.ActivePlayerName.ShouldBe("Blue");
            _sut.ActivePlayerTint.ShouldBe("#0000FF");
        }
        finally
        {
            _gamePresentation.SetUnitAnimationEnabled(false);
        }
    }

    [Fact]
    public void InitiativeAssignment_AppliedDuringCatchUp_StaysPresentedAfterReplay()
    {
        // Arrange
        _localizationService.GetString("Phase_Initiative").Returns("Initiative");
        var first = JoinPlayerWithUnit("First", "#111111");
        var second = JoinPlayer("Second", "#222222", isLocal: false);
        var unit = _game.Players.Single(p => p.Id == first.Id).Units.Single();
        DeployOnFreshMap(unit);
        SetPhase(PhaseNames.Movement);
        SetActivePlayerWithUnits(first.Id, 1);
        _sut.ActivePlayerName.ShouldBe("First");

        // The animation holds the phase change and the initiative assignment behind it.
        _sut.NotifyPhaseAnimationStarted(TimeSpan.FromSeconds(5));
        SetPhase(PhaseNames.Initiative);
        SetActivePlayer(second.Id);
        _sut.IsPresentationCatchingUp.ShouldBeTrue();
        _sut.ActivePlayerName.ShouldBe("First", "the presentation is still on the movement phase");

        // Act
        _sut.ExpirePhaseAnimationDeadline();

        // Assert - the step retained from before the initiative assignment must not replace it.
        _sut.IsPresentationCatchingUp.ShouldBeFalse();
        _sut.TurnPhaseName.ShouldBe("Initiative");
        _sut.ActivePlayerName.ShouldBe("Second");
        _sut.ActivePlayerTint.ShouldBe("#222222");
        _sut.CurrentState.ShouldBeOfType<InitiativeState>();
    }

    [Fact]
    public void RetainedWeaponActions_AreIgnored_WhileThePresentationIsCatchingUp()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        _localizationService.GetString("Phase_WeaponsAttack").Returns("Weapons Attack");
        _localizationService.GetString("Action_SelectTarget").Returns("Select Target");
        try
        {
            var player = JoinPlayerWithUnit("Mover", "#FF0000");
            var unit = _game.Players.Single(p => p.Id == player.Id).Units.Single();
            DeployOnFreshMap(unit);
            var pilot = Substitute.For<IPilot>();
            pilot.IsConscious.Returns(true);
            unit.AssignPilot(pilot);
            SetPhase(PhaseNames.WeaponsAttack);
            SetActivePlayerWithUnits(player.Id, 1);
            var weaponsAttackState = _sut.CurrentState.ShouldBeOfType<WeaponsAttackState>();
            _sut.SelectedUnit = unit;
            weaponsAttackState.Attacker.ShouldBe(unit);
            weaponsAttackState.CurrentStep.ShouldBe(WeaponsAttackStep.ActionSelection);
            var selectTarget = weaponsAttackState.GetAvailableActions()
                .First(action => action.Label == "Select Target");

            _sut.NotifyPhaseAnimationStarted(TimeSpan.FromSeconds(5));
            SetActivePlayerWithUnits(player.Id, 1);
            _sut.IsPresentationCatchingUp.ShouldBeTrue();
            _commandPublisher.ClearReceivedCalls();

            // Act - the fixed overlay can keep the actions it built before the catch-up started.
            selectTarget.OnExecute();
            weaponsAttackState.ConfirmWeaponSelections();

            // Assert
            weaponsAttackState.CurrentStep.ShouldBe(WeaponsAttackStep.ActionSelection);
            _commandPublisher.DidNotReceive().PublishCommand(Arg.Any<WeaponAttackDeclarationCommand>());
            _sut.CurrentState.ShouldBeSameAs(weaponsAttackState);
        }
        finally
        {
            _gamePresentation.SetUnitAnimationEnabled(false);
        }
    }

    [Fact]
    public void MoveUnitCommand_IsProcessedWhileAPhaseAnimationIsRunning()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        try
        {
            var player = JoinPlayerWithUnit("Mover", "#FF0000", 2);
            var units = _game.Players.Single(p => p.Id == player.Id).Units.ToList();
            DeployOnFreshMap(units[0]);
            units[1].Deploy(
                new HexPosition(new HexCoordinates(1, 0), HexDirection.Top),
                _game.BattleMap!.GetHex(new HexCoordinates(1, 0)));
            SetPhase(PhaseNames.Movement);
            SetActivePlayerWithUnits(player.Id, 2);
            _sut.NotifyPhaseAnimationStarted(TimeSpan.FromSeconds(5));

            MoveUnitCommand? received = null;
            using var subscription = _sut.UnitMoveCommands.Subscribe(command => received = command);

            // Act
            _game.HandleCommand(CreateWalkMove(units[1].Id, player.Id));

            // Assert - the second animation starts immediately instead of waiting behind the first.
            received.ShouldNotBeNull();
            received!.Value.UnitId.ShouldBe(units[1].Id);
        }
        finally
        {
            _gamePresentation.SetUnitAnimationEnabled(false);
        }
    }

    private static MoveUnitCommand CreateWalkMove(Guid unitId, Guid playerId) => new()
    {
        GameOriginId = Guid.NewGuid(),
        UnitId = unitId,
        PlayerId = playerId,
        MovementType = MovementType.Walk,
        IsCompleted = true,
        MovementPath =
        [
            new PathSegmentData
            {
                From = new HexPositionData
                {
                    Coordinates = new HexCoordinateData(0, 0),
                    Facing = (int)HexDirection.Top
                },
                To = new HexPositionData
                {
                    Coordinates = new HexCoordinateData(1, 0),
                    Facing = (int)HexDirection.Top
                },
                Costs = []
            }
        ]
    };

    [Fact]
    public void MoveUnitCommand_StandingStill_IsNotPublished()
    {
        // Arrange
        var player = JoinPlayerWithUnit("Mover", "#FF0000");
        var unit = _game.Players.Single(p => p.Id == player.Id).Units.Single();
        DeployOnFreshMap(unit);
        var published = false;
        using var subscription = _sut.UnitMoveCommands.Subscribe(_ => published = true);

        // Act
        _game.HandleCommand(new MoveUnitCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = unit.Id,
            PlayerId = player.Id,
            MovementType = MovementType.StandingStill,
            IsCompleted = true,
            MovementPath =
            [
                new PathSegmentData
                {
                    From = new HexPositionData
                    {
                        Coordinates = new HexCoordinateData(0, 0),
                        Facing = (int)HexDirection.Top
                    },
                    To = new HexPositionData
                    {
                        Coordinates = new HexCoordinateData(0, 0),
                        Facing = (int)HexDirection.Top
                    },
                    Costs = []
                }
            ]
        });

        // Assert
        published.ShouldBeFalse();
    }

    [Fact]
    public void DisplaceUnitCommand_PublishesPlaybackInterruptionForThatUnit()
    {
        // Arrange
        var player = JoinPlayerWithUnit("Mover", "#FF0000");
        var unit = _game.Players.Single(p => p.Id == player.Id).Units.Single();
        UnitPlaybackInterruption? received = null;
        using var subscription = _sut.UnitPlaybackInterruptions.Subscribe(value => received = value);

        // Act
        _game.HandleCommand(new DisplaceUnitCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = unit.Id,
            FromCoordinates = new HexCoordinateData(0, 0),
            ToCoordinates = new HexCoordinateData(1, 0),
            NewFacing = (int)HexDirection.Bottom,
            DisplacementReason = DisplacementReason.DominoEffect
        });

        // Assert
        received.ShouldNotBeNull();
        received!.Value.UnitId.ShouldBe(unit.Id);
        received.Value.IsResetAll.ShouldBeFalse();
    }

    [Fact]
    public void DfaLandingCommand_PublishesPlaybackInterruptionForThatUnit()
    {
        // Arrange
        var player = JoinPlayerWithUnit("Jumper", "#FF0000");
        var unit = _game.Players.Single(p => p.Id == player.Id).Units.Single();
        UnitPlaybackInterruption? received = null;
        using var subscription = _sut.UnitPlaybackInterruptions.Subscribe(value => received = value);

        // Act
        _game.HandleCommand(new DfaLandingCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = unit.Id,
            LandingKind = DfaLandingKind.AttackerLanding
        });

        // Assert
        received.ShouldNotBeNull();
        received!.Value.UnitId.ShouldBe(unit.Id);
        received.Value.IsResetAll.ShouldBeFalse();
    }

    [Fact]
    public void MechSkidCommand_PublishesPlaybackInterruptionForThatUnit()
    {
        // Arrange
        var player = JoinPlayerWithUnit("Mover", "#FF0000");
        var unit = _game.Players.Single(p => p.Id == player.Id).Units.Single();
        UnitPlaybackInterruption? received = null;
        using var subscription = _sut.UnitPlaybackInterruptions.Subscribe(value => received = value);

        // Act
        _game.HandleCommand(new MechSkidCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = unit.Id,
            SkidDistance = 1,
            DamageData = null
        });

        // Assert
        received.ShouldNotBeNull();
        received!.Value.UnitId.ShouldBe(unit.Id);
        received.Value.IsResetAll.ShouldBeFalse();
    }

    [Fact]
    public void MechFallCommand_PublishesPlaybackInterruptionForThatUnit_WhenTheMechActuallyFell()
    {
        // Arrange
        var player = JoinPlayerWithUnit("Mover", "#FF0000");
        var unit = _game.Players.Single(p => p.Id == player.Id).Units.Single();
        UnitPlaybackInterruption? received = null;
        using var subscription = _sut.UnitPlaybackInterruptions.Subscribe(value => received = value);

        // Act
        _game.HandleCommand(new MechFallCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = unit.Id,
            LevelsFallen = 0,
            WasJumping = false,
            DamageData = new FallingDamageData(
                HexDirection.Bottom,
                new HitLocationsData([], 0),
                new DiceResult(2),
                HitDirection.Front)
        });

        // Assert
        received.ShouldNotBeNull();
        received!.Value.UnitId.ShouldBe(unit.Id);
        received.Value.IsResetAll.ShouldBeFalse();
    }

    [Fact]
    public void MechFallCommand_DoesNotPublishPlaybackInterruption_WhenThePilotingSkillRollSucceeded()
    {
        // Arrange
        var player = JoinPlayerWithUnit("Mover", "#FF0000");
        var unit = _game.Players.Single(p => p.Id == player.Id).Units.Single();
        UnitPlaybackInterruption? received = null;
        using var subscription = _sut.UnitPlaybackInterruptions.Subscribe(value => received = value);

        // Act
        // A successful roll publishes the command with no damage data: the mech never left its hex.
        _game.HandleCommand(new MechFallCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = unit.Id,
            LevelsFallen = 0,
            WasJumping = false,
            DamageData = null
        });

        // Assert
        received.ShouldBeNull();
    }

    [Fact]
    public void DetachingHandlers_ResetsEveryPlayback()
    {
        // Arrange
        UnitPlaybackInterruption? received = null;
        using var subscription = _sut.UnitPlaybackInterruptions.Subscribe(value => received = value);

        // Act
        _sut.DetachHandlers();

        // Assert
        received.ShouldNotBeNull();
        received!.Value.IsResetAll.ShouldBeTrue();
    }

    [Fact]
    public void InitiativeWinner_IsAnnounced_WhenTheRealServerSequenceIsReplayed()
    {
        // Replays exactly what InitiativePhase.AutoRollForAllPlayers publishes: an active-player
        // change before each roll, then the phase move. The existing test sends only the two rolls,
        // which is not what a running game looks like.
        _localizationService.GetString("BattleMap_Notification_InitiativeWinner")
            .Returns("{0} won with {1}");
        var winner = JoinPlayerWithUnit("Winner", "#FF0000");
        var loser = JoinPlayerWithUnit("Loser", "#00FF00");

        _game.HandleCommand(new TurnIncrementedCommand { GameOriginId = Guid.NewGuid(), TurnNumber = 1 });
        SetPhase(PhaseNames.Initiative);
        SetActivePlayer(winner);
        RollInitiative(winner.Id, 10);
        SetActivePlayer(loser);
        RollInitiative(loser.Id, 4);
        SetPhase(PhaseNames.Movement);
        SetActivePlayer(winner);

        // Position, not just presence. The first version of this test asserted only that an
        // Initiative notification existed, which passed while the banner was being announced
        // before the phase it reports on - the maintainer found that by playing the game.
        // Initiative's own active-player changes are not announced: they only attribute rolls,
        // so only the movement phase's player gets a banner.
        _sut.TurnNotifications.Select(n => n.Kind).ShouldBe([
            TurnNotificationKind.Turn,
            TurnNotificationKind.Phase,        // initiative phase
            TurnNotificationKind.Initiative,   // who won it
            TurnNotificationKind.Phase,        // movement phase
            TurnNotificationKind.ActivePlayer
        ]);
    }

    [Fact]
    public void InitiativeWinner_IsAnnouncedAfterItsPhase_WhenATieIsRerolled()
    {
        // Replays the reroll path: every player rolls, ties, then the tied players roll again.
        _localizationService.GetString("BattleMap_Notification_InitiativeWinner").Returns("{0} won with {1}");
        var first = JoinPlayerWithUnit("First", "#FF0000");
        var second = JoinPlayerWithUnit("Second", "#00FF00");

        _game.HandleCommand(new TurnIncrementedCommand { GameOriginId = Guid.NewGuid(), TurnNumber = 1 });
        SetPhase(PhaseNames.Initiative);
        SetActivePlayer(first);
        RollInitiative(first.Id, 7);
        SetActivePlayer(second);
        RollInitiative(second.Id, 7);          // tie - nothing to announce yet
        InitiativeAnnouncements().ShouldBeEmpty();
        SetActivePlayer(first);
        RollInitiative(first.Id, 9);           // reroll, broken once the other tied player answers
        SetActivePlayer(second);
        RollInitiative(second.Id, 5);
        SetPhase(PhaseNames.Movement);

        var kinds = _sut.TurnNotifications.Select(n => n.Kind).ToList();
        kinds.IndexOf(TurnNotificationKind.Initiative)
            .ShouldBeGreaterThan(kinds.IndexOf(TurnNotificationKind.Phase),
                "the winner must follow the initiative phase banner, not precede it");
        kinds.IndexOf(TurnNotificationKind.Initiative)
            .ShouldBeLessThan(kinds.LastIndexOf(TurnNotificationKind.Phase),
                "and must precede the movement phase banner");
    }

    [Fact]
    public void InitiativeWinner_IsAnnouncedAfterItsPhase_WithThreePlayers()
    {
        _localizationService.GetString("BattleMap_Notification_InitiativeWinner").Returns("{0} won with {1}");
        var a = JoinPlayerWithUnit("A", "#FF0000");
        var b = JoinPlayerWithUnit("B", "#00FF00");
        var c = JoinPlayerWithUnit("C", "#0000FF");

        _game.HandleCommand(new TurnIncrementedCommand { GameOriginId = Guid.NewGuid(), TurnNumber = 1 });
        SetPhase(PhaseNames.Initiative);
        SetActivePlayer(a); RollInitiative(a.Id, 5);
        SetActivePlayer(b); RollInitiative(b.Id, 11);
        SetActivePlayer(c); RollInitiative(c.Id, 8);
        SetPhase(PhaseNames.Movement);

        var announcement = InitiativeAnnouncements().ShouldHaveSingleItem();
        announcement.Text.ShouldBe("B WON WITH 11");
        var kinds = _sut.TurnNotifications.Select(n => n.Kind).ToList();
        kinds.IndexOf(TurnNotificationKind.Initiative)
            .ShouldBeGreaterThan(kinds.IndexOf(TurnNotificationKind.Phase));
    }

    [Fact]
    public void InitiativeWinner_IsStillAnnounced_WhenEarlierBannersHaveAlreadyBeenShown()
    {
        // The banner control removes each notification once it has animated, so by the time the
        // last roll lands the queue may be empty. The winner must still be announced.
        _localizationService.GetString("BattleMap_Notification_InitiativeWinner").Returns("{0} won with {1}");
        var winner = JoinPlayerWithUnit("Winner", "#FF0000");
        var loser = JoinPlayerWithUnit("Loser", "#00FF00");

        _game.HandleCommand(new TurnIncrementedCommand { GameOriginId = Guid.NewGuid(), TurnNumber = 1 });
        SetPhase(PhaseNames.Initiative);
        SetActivePlayer(winner);
        RollInitiative(winner.Id, 10);
        _sut.TurnNotifications.Clear();        // everything queued so far has been shown
        SetActivePlayer(loser);
        RollInitiative(loser.Id, 4);

        InitiativeAnnouncements().ShouldHaveSingleItem().Text.ShouldBe("WINNER WON WITH 10");
    }

    private void SetActivePlayer(Player player)
        => _game.HandleCommand(new ChangeActivePlayerCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            UnitsToPlay = 0
        });

    [Fact]
    public void InitiativeWinner_IsAnnounced_OnceEveryPlayerHasRolled()
    {
        _localizationService.GetString("BattleMap_Notification_InitiativeWinner")
            .Returns("{0} won with {1}");
        var winner = JoinPlayerWithUnit("Winner", "#FF0000");
        var loser = JoinPlayerWithUnit("Loser", "#00FF00");
        SetPhase(PhaseNames.Initiative);

        RollInitiative(winner.Id, 10);
        RollInitiative(loser.Id, 4);

        // The result is an announcement, not a label, so it does not wait for the phase to move on.
        var announcement = InitiativeAnnouncements().ShouldHaveSingleItem();
        announcement.Text.ShouldBe("WINNER WON WITH 10");
        announcement.Tint.ShouldBe("#FF0000");
    }

    [Fact]
    public void InitiativeWinner_IsNotAnnounced_WhileAnyRollIsMissing()
    {
        var first = JoinPlayerWithUnit("First", "#FF0000");
        JoinPlayerWithUnit("Second", "#00FF00");
        SetPhase(PhaseNames.Initiative);

        RollInitiative(first.Id, 8);

        InitiativeAnnouncements().ShouldBeEmpty();
    }

    [Fact]
    public void InitiativeWinner_IsNotAnnounced_WhenTheHighestRollIsTied()
    {
        var first = JoinPlayerWithUnit("First", "#FF0000");
        var second = JoinPlayerWithUnit("Second", "#00FF00");
        SetPhase(PhaseNames.Initiative);

        RollInitiative(first.Id, 7);
        RollInitiative(second.Id, 7);

        InitiativeAnnouncements().ShouldBeEmpty("a tie has no winner to announce");
    }

    [Fact]
    public void InitiativeWinner_IsAnnounced_AfterATieIsRerolled()
    {
        _localizationService.GetString("BattleMap_Notification_InitiativeWinner")
            .Returns("{0} won with {1}");
        var first = JoinPlayerWithUnit("First", "#FF0000");
        var second = JoinPlayerWithUnit("Second", "#00FF00");
        SetPhase(PhaseNames.Initiative);
        RollInitiative(first.Id, 7);
        RollInitiative(second.Id, 7);

        // A tie is re-rolled server side, so the replacement rolls arrive for the same players.
        RollInitiative(first.Id, 9);
        RollInitiative(second.Id, 5);

        InitiativeAnnouncements().ShouldHaveSingleItem().Text.ShouldBe("FIRST WON WITH 9");
    }

    [Fact]
    public void InitiativeWinner_IsAnnouncedOnce_WhenTheSameRollsArriveAgain()
    {
        var winner = JoinPlayerWithUnit("Winner", "#FF0000");
        var loser = JoinPlayerWithUnit("Loser", "#00FF00");
        SetPhase(PhaseNames.Initiative);
        RollInitiative(winner.Id, 10);
        RollInitiative(loser.Id, 4);

        RollInitiative(loser.Id, 4);

        InitiativeAnnouncements().ShouldHaveSingleItem();
    }

    [Fact]
    public void InitiativeWinner_IsNotAnnounced_UntilEveryTiedPlayerHasRerolled()
    {
        _localizationService.GetString("BattleMap_Notification_InitiativeWinner").Returns("{0} won with {1}");
        var first = JoinPlayerWithUnit("First", "#FF0000");
        var second = JoinPlayerWithUnit("Second", "#00FF00");
        SetPhase(PhaseNames.Initiative);
        RollInitiative(first.Id, 7);
        RollInitiative(second.Id, 7);

        // Only one of the two tied players has re-rolled, so the round they tie-break is not over:
        // the other one still has a say in who goes first.
        RollInitiative(first.Id, 9);
        InitiativeAnnouncements().ShouldBeEmpty("the tied player that has not re-rolled decides the round");

        RollInitiative(second.Id, 5);
        InitiativeAnnouncements().ShouldHaveSingleItem().Text.ShouldBe("FIRST WON WITH 9");
    }

    [Fact]
    public void InitiativeWinner_IsTheTopReroller_NotAPlayerTheRerollLeftBehind()
    {
        // Only the players tied at the previous highest roll re-roll, so a player outside the tie
        // keeps the roll it already had. Reading the re-rolls as if every player had re-rolled
        // announced that player, who had in fact lost the round before the re-roll was called.
        _localizationService.GetString("BattleMap_Notification_InitiativeWinner").Returns("{0} won with {1}");
        var first = JoinPlayerWithUnit("First", "#FF0000");
        var second = JoinPlayerWithUnit("Second", "#00FF00");
        var leftBehind = JoinPlayerWithUnit("LeftBehind", "#0000FF");
        SetPhase(PhaseNames.Initiative);

        RollInitiative(first.Id, 10);
        RollInitiative(second.Id, 10);       // first and second tie for the lead
        RollInitiative(leftBehind.Id, 9);    // left behind, it is not in the re-roll
        InitiativeAnnouncements().ShouldBeEmpty("the lead is tied, so there is no winner yet");

        RollInitiative(first.Id, 2);
        InitiativeAnnouncements().ShouldBeEmpty("the round is over only once both tied players re-rolled");

        RollInitiative(second.Id, 3);

        InitiativeAnnouncements().ShouldHaveSingleItem().Text.ShouldBe("SECOND WON WITH 3");
    }

    [Fact]
    public void InitiativeWinner_IsAnnounced_OnEveryTurnItIsRolled()
    {
        _localizationService.GetString("BattleMap_Notification_InitiativeWinner").Returns("{0} won with {1}");
        var winner = JoinPlayerWithUnit("Winner", "#FF0000");
        var loser = JoinPlayerWithUnit("Loser", "#00FF00");

        _game.HandleCommand(new TurnIncrementedCommand { GameOriginId = Guid.NewGuid(), TurnNumber = 1 });
        SetPhase(PhaseNames.Initiative);
        RollInitiative(winner.Id, 10);
        RollInitiative(loser.Id, 4);
        SetPhase(PhaseNames.Movement);

        // The same player wins again: the turn increment is what allows a second announcement.
        _game.HandleCommand(new TurnIncrementedCommand { GameOriginId = Guid.NewGuid(), TurnNumber = 2 });
        SetPhase(PhaseNames.Initiative);
        RollInitiative(winner.Id, 8);
        RollInitiative(loser.Id, 3);

        InitiativeAnnouncements().Select(notification => notification.Text)
            .ShouldBe(["WINNER WON WITH 10", "WINNER WON WITH 8"]);
    }

    [Fact]
    public void InitiativeWinner_IsAnnouncedAgain_OnTheNextTurn()
    {
        var winner = JoinPlayerWithUnit("Winner", "#FF0000");
        var loser = JoinPlayerWithUnit("Loser", "#00FF00");
        SetPhase(PhaseNames.Initiative);
        RollInitiative(winner.Id, 10);
        RollInitiative(loser.Id, 4);

        _game.HandleCommand(new TurnIncrementedCommand { GameOriginId = Guid.NewGuid(), TurnNumber = 2 });
        RollInitiative(winner.Id, 11);
        RollInitiative(loser.Id, 3);

        InitiativeAnnouncements().Count.ShouldBe(2, "each turn has its own initiative result");
    }

    [Fact]
    public void InitiativeRolls_AreIgnoredOutsideTheInitiativePhase()
    {
        var player = JoinPlayerWithUnit("Player1", "#FF0000");
        SetPhase(PhaseNames.Movement);

        RollInitiative(player.Id, 11);

        InitiativeAnnouncements().ShouldBeEmpty();
    }

    [Fact]
    public void InitiativeWinner_IsNotAnnounced_WhenTheRollComesFromAnUnknownPlayer()
    {
        // Arrange
        JoinPlayerWithUnit("Winner", "#FF0000");
        SetPhase(PhaseNames.Initiative);

        // Act
        RollInitiative(Guid.NewGuid(), 10);

        // Assert
        InitiativeAnnouncements().ShouldBeEmpty();
    }

    [Fact]
    public void InitiativeAnnouncement_ComesAfterTheTurnAndBeforeThePhase()
    {
        var winner = JoinPlayerWithUnit("Winner", "#FF0000");
        var loser = JoinPlayerWithUnit("Loser", "#00FF00");
        SetPhase(PhaseNames.Initiative);
        _sut.TurnNotifications.Clear();

        // All three land before anything has been shown, so the queue has to order them itself.
        _game.HandleCommand(new TurnIncrementedCommand { GameOriginId = Guid.NewGuid(), TurnNumber = 2 });
        RollInitiative(winner.Id, 10);
        RollInitiative(loser.Id, 4);
        SetPhase(PhaseNames.Movement);

        _sut.TurnNotifications.Select(notification => notification.Kind).ShouldBe(
        [
            TurnNotificationKind.Turn,
            TurnNotificationKind.Initiative,
            TurnNotificationKind.Phase
        ]);
    }

    [Fact]
    public void IsLocalPlayerTurn_ShouldTrackWhoIsActive_AndNotifyOnChange()
    {
        // Arrange
        var localPlayer = JoinPlayer("Local", "#FF0000");
        var remotePlayer = JoinPlayer("Remote", "#0000FF", isLocal: false);
        var propertyChanged = new List<string?>();
        _sut.PropertyChanged += (_, args) => propertyChanged.Add(args.PropertyName);

        // Act: the local player becomes active.
        SetActivePlayer(localPlayer.Id);

        // Assert
        _sut.IsLocalPlayerTurn.ShouldBeTrue();
        propertyChanged.ShouldContain(nameof(BattleMapViewModel.IsLocalPlayerTurn));

        // Act: a remote player becomes active.
        propertyChanged.Clear();
        SetActivePlayer(remotePlayer.Id);

        // Assert
        _sut.IsLocalPlayerTurn.ShouldBeFalse();
        propertyChanged.ShouldContain(nameof(BattleMapViewModel.IsLocalPlayerTurn));
    }

    [Fact]
    public void TurnNotifications_AnnounceANewTurn()
    {
        _localizationService.GetString("BattleMap_Notification_Turn").Returns("turn {0}");

        _sut.Game!.HandleCommand(new TurnIncrementedCommand
        {
            GameOriginId = Guid.NewGuid(),
            TurnNumber = 3
        });

        var notification = _sut.TurnNotifications.ShouldHaveSingleItem();
        notification.Kind.ShouldBe(TurnNotificationKind.Turn);
        notification.Text.ShouldBe("TURN 3", "the localized string is lower case; the VM shapes it");
    }

    [Fact]
    public void TurnNotifications_AnnounceAPhaseChange()
    {
        _localizationService.GetString("BattleMap_Notification_Phase").Returns("{0} phase");
        _localizationService.GetString("Phase_Movement").Returns("Movement");

        _sut.Game!.HandleCommand(new ChangePhaseCommand
        {
            GameOriginId = Guid.NewGuid(),
            Phase = PhaseNames.Movement
        });

        _sut.TurnNotifications.ShouldHaveSingleItem().Text.ShouldBe("MOVEMENT PHASE");
    }

    [Fact]
    public void TurnNotifications_SayNothingAboutResolutionPhases()
    {
        // Resolution phases are book-keeping steps rather than phases a player acts in.
        _sut.Game!.HandleCommand(new ChangePhaseCommand
        {
            GameOriginId = Guid.NewGuid(),
            Phase = PhaseNames.WeaponAttackResolution
        });

        _sut.TurnNotifications.ShouldBeEmpty();
    }

    [Fact]
    public void TurnNotifications_AnnounceOurOwnTurn()
    {
        _localizationService.GetString("BattleMap_Notification_YourTurn").Returns("your turn");
        var player = JoinPlayer("Local", "#FF0000");

        SetActivePlayer(player.Id);

        var notification = _sut.TurnNotifications.Last();
        notification.Kind.ShouldBe(TurnNotificationKind.ActivePlayer);
        notification.Text.ShouldBe("YOUR TURN");
        notification.Tint.ShouldBe("#FF0000");
    }

    [Fact]
    public void TurnNotifications_NameTheOpponentWhoseTurnItIs()
    {
        _localizationService.GetString("BattleMap_Notification_PlayersTurn").Returns("{0}'s turn");
        JoinPlayer("Local", "#FF0000");
        var remotePlayer = JoinPlayer("Remote", "#0000FF", isLocal: false);

        SetActivePlayer(remotePlayer.Id);

        _sut.TurnNotifications.Last().Text.ShouldBe("REMOTE'S TURN");
    }

    [Fact]
    public void TurnNotifications_DoNotRepeatTheSameActivePlayer()
    {
        _localizationService.GetString("BattleMap_Notification_YourTurn").Returns("your turn");
        var player = JoinPlayer("Local", "#FF0000");

        SetActivePlayer(player.Id);
        SetActivePlayer(player.Id);
        _sut.NotifyStateChanged();

        _sut.TurnNotifications.Count(n => n.Kind == TurnNotificationKind.ActivePlayer)
            .ShouldBe(1, "several commands can arrive while one player is still active");
    }

    [Fact]
    public void TurnNotifications_DoNotAnnounceInitiativeAssignments()
    {
        // The server assigns each roller as active so the roll can be attributed to them, but no
        // player acts in the initiative phase. Those assignments must not queue "your turn".
        _localizationService.GetString("BattleMap_Notification_YourTurn").Returns("your turn");
        var local = JoinPlayerWithUnit("Local", "#FF0000");
        var remote = JoinPlayer("Remote", "#0000FF", isLocal: false);

        SetPhase(PhaseNames.Initiative);
        SetActivePlayer(local);
        SetActivePlayer(remote);

        _sut.TurnNotifications.ShouldNotContain(n => n.Kind == TurnNotificationKind.ActivePlayer);
    }

    [Fact]
    public void TurnNotifications_AnnounceTheFirstMovementPlayerWhenTheyWereAlreadyActiveBeforeInitiative()
    {
        // A player can be last active at the end of one turn and first in the next. Entering
        // initiative clears the de-duplication so the new turn still announces their movement.
        _localizationService.GetString("BattleMap_Notification_YourTurn").Returns("your turn");
        var local = JoinPlayerWithUnit("Local", "#FF0000");

        SetPhase(PhaseNames.Movement);
        SetActivePlayer(local);
        _sut.TurnNotifications.Clear();

        SetPhase(PhaseNames.Initiative);
        SetActivePlayer(local);
        SetPhase(PhaseNames.Movement);
        SetActivePlayer(local);

        _sut.TurnNotifications
            .Where(n => n.Kind == TurnNotificationKind.ActivePlayer)
            .ShouldHaveSingleItem()
            .Text.ShouldBe("YOUR TURN");
    }

    [Fact]
    public void TurnNotifications_AnnounceASimultaneousTurnStartInOrder()
    {
        _localizationService.GetString("BattleMap_Notification_Turn").Returns("turn {0}");
        _localizationService.GetString("BattleMap_Notification_Phase").Returns("{0} phase");
        _localizationService.GetString("Phase_Movement").Returns("Movement");
        _localizationService.GetString("BattleMap_Notification_YourTurn").Returns("your turn");
        var player = JoinPlayer("Local", "#FF0000");

        // Arrive in an awkward order: whose turn it is, then the phase, then the turn itself.
        SetActivePlayer(player.Id);
        _sut.Game!.HandleCommand(new ChangePhaseCommand
        {
            GameOriginId = Guid.NewGuid(),
            Phase = PhaseNames.Movement
        });
        _sut.Game.HandleCommand(new TurnIncrementedCommand
        {
            GameOriginId = Guid.NewGuid(),
            TurnNumber = 2
        });

        _sut.TurnNotifications.Select(n => n.Kind).ShouldBe([
            TurnNotificationKind.Turn,
            TurnNotificationKind.Phase,
            TurnNotificationKind.ActivePlayer
        ]);
    }

    [Fact]
    public void TurnNotificationShownCommand_RemovesTheNotificationItWasGiven()
    {
        _localizationService.GetString("BattleMap_Notification_Turn").Returns("turn {0}");
        _sut.Game!.HandleCommand(new TurnIncrementedCommand
        {
            GameOriginId = Guid.NewGuid(),
            TurnNumber = 4
        });
        var notification = _sut.TurnNotifications.ShouldHaveSingleItem();

        _sut.TurnNotificationShownCommand.Execute(notification);

        _sut.TurnNotifications.ShouldBeEmpty();
    }

    [Fact]
    public void ProcessCommand_GameEndedCommand_SetsPropertiesAndNotifies()
    {
        // Arrange
        var propertyChangedEvents = new List<string>();
        _sut.PropertyChanged += (_, e) => propertyChangedEvents.Add(e.PropertyName ?? string.Empty);
        var game = CreateClientGame();
        game.SetBattleMap(BattleMapFactory.GenerateMap(2, 2, new SingleTerrainGenerator(2, 2, new ClearTerrain())));
        _sut.Game = game;
        var command = new GameEndedCommand { GameOriginId = Guid.NewGuid(), Reason = GameEndReason.Victory };

        // Act
        game.HandleCommand(command);

        // Assert
        _sut.IsGameOver.ShouldBeTrue();
        _sut.GameEndReason.ShouldBe(GameEndReason.Victory);
        propertyChangedEvents.ShouldContain(nameof(_sut.Turn)); // NotifyStateChanged is called
    }

    [Fact]
    public void ProcessCommand_BridgeCollapsedCommand_LogsAndUpdatesTerrain()
    {
        // Arrange
        var game = CreateClientGame();
        game.SetBattleMap(BattleMapFactory.GenerateMap(2, 2, new SingleTerrainGenerator(2, 2, new ClearTerrain())));
        _sut.Game = game;
        var hex = game.BattleMap!.GetHexes().First();
        hex.AddTerrain(new BridgeTerrain(2, 40));
        hex.HasTerrain(MakaMekTerrains.Bridge).ShouldBeTrue();

        var command = new BridgeCollapsedCommand
        {
            GameOriginId = Guid.NewGuid(),
            Coordinates = hex.Coordinates.ToData(),
            ConstructionFactor = 40,
            TotalTonnage = 100,
            TriggeringUnitId = Guid.NewGuid()
        };

        // Act
        game.HandleCommand(command);

        // Assert - hex terrain updated
        hex.HasTerrain(MakaMekTerrains.Bridge).ShouldBeFalse();
        hex.HasTerrain(MakaMekTerrains.Rubble).ShouldBeTrue();
        // Assert - command is logged
        _sut.CommandLog.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task NavigateToEndGame_NavigatesToRoot_WhenNotVictory()
    {
        // Arrange
        var navigationService = Substitute.For<INavigationService>();
        var game = CreateClientGame();
        game.SetBattleMap(BattleMapFactory.GenerateMap(2, 2, new SingleTerrainGenerator(2, 2, new ClearTerrain())));
        _sut.Game = game;
        _sut.SetNavigationService(navigationService);
        game.HandleCommand(new GameEndedCommand { GameOriginId = Guid.NewGuid(), Reason = GameEndReason.PlayersLeft });

        // Act
        await _sut.NavigateToEndGame();

        // Assert
        await navigationService.Received(1).NavigateToRootAsync();
    }
    
    [Fact]
    public async Task NavigateToEndGame_GetsEndGameViewModel_WhenVictory()
    {
        // Arrange
        var navigationService = Substitute.For<INavigationService>();
        var endGameViewModel = new EndGameViewModel(_localizationService, _mechFactory,
            Substitute.For<IBattleValueCalculator>(), Substitute.For<IImageService>());
        navigationService.GetNewViewModelAsync<EndGameViewModel>().Returns(endGameViewModel);
        var game = CreateClientGame();
        game.SetBattleMap(BattleMapFactory.GenerateMap(2, 2, new SingleTerrainGenerator(2, 2, new ClearTerrain())));
        _sut.Game = game;
        _sut.SetNavigationService(navigationService);
        game.HandleCommand(new GameEndedCommand { GameOriginId = Guid.NewGuid(), Reason = GameEndReason.Victory });

        // Act
        await _sut.NavigateToEndGame();

        // Assert
        await navigationService.Received(1).GetNewViewModelAsync<EndGameViewModel>();
        await navigationService.Received(1).NavigateToViewModelAsync(endGameViewModel);
    }

    [Fact]
    public async Task NavigateToEndGame_NavigatesToRoot_WhenEndGameViewModelIsNull()
    {
        // Arrange
        var navigationService = Substitute.For<INavigationService>();
        navigationService.GetNewViewModelAsync<EndGameViewModel>().Returns((EndGameViewModel?)null);
        var game = CreateClientGame();
        game.SetBattleMap(BattleMapFactory.GenerateMap(2, 2, new SingleTerrainGenerator(2, 2, new ClearTerrain())));
        _sut.Game = game;
        _sut.SetNavigationService(navigationService);
        game.HandleCommand(new GameEndedCommand { GameOriginId = Guid.NewGuid(), Reason = GameEndReason.Victory });

        // Act
        await _sut.NavigateToEndGame();

        // Assert
        await navigationService.Received(1).GetNewViewModelAsync<EndGameViewModel>();
        await navigationService.Received(1).NavigateToRootAsync();
    }

    [Fact]
    public async Task ProcessGameEnded_NonVictoryReason_ShowsDialogAndNavigatesToRootWhenOkSelected()
    {
        // Arrange
        var navigationService = Substitute.For<INavigationService>();
        navigationService.AskForActionAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<UiAction>())
            .Returns(ci => ((UiAction[])ci.Args()[2])[0]);
        var game = CreateClientGame();
        game.SetBattleMap(BattleMapFactory.GenerateMap(2, 2, new SingleTerrainGenerator(2, 2, new ClearTerrain())));
        _sut.Game = game;
        _sut.SetNavigationService(navigationService);

        // Act
        game.HandleCommand(new GameEndedCommand { GameOriginId = Guid.NewGuid(), Reason = GameEndReason.HostDisconnected });
        await WaitForAsync(() => navigationService.ReceivedCalls().Any(
            c => c.GetMethodInfo().Name == nameof(INavigationService.NavigateToRootAsync)));

        // Assert
        await navigationService.Received(1).NavigateToRootAsync();
        navigationService.ReceivedCalls().ShouldContain(
            c => c.GetMethodInfo().Name == nameof(INavigationService.AskForActionAsync));
    }

    [Fact]
    public async Task ProcessGameEnded_NonVictoryReason_DoesNotNavigateWhenDialogDismissed()
    {
        // Arrange
        var navigationService = Substitute.For<INavigationService>();
        navigationService.AskForActionAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<UiAction>())
            .Returns(new UiAction { Title = "Cancel" });
        var game = CreateClientGame();
        game.SetBattleMap(BattleMapFactory.GenerateMap(2, 2, new SingleTerrainGenerator(2, 2, new ClearTerrain())));
        _sut.Game = game;
        _sut.SetNavigationService(navigationService);

        // Act
        game.HandleCommand(new GameEndedCommand { GameOriginId = Guid.NewGuid(), Reason = GameEndReason.PlayersLeft });
        await WaitForAsync(() => navigationService.ReceivedCalls().Any(
            c => c.GetMethodInfo().Name == nameof(INavigationService.AskForActionAsync)));
        await Task.Delay(50);

        // Assert
        await navigationService.DidNotReceive().NavigateToRootAsync();
    }

    [Fact]
    public async Task ProcessGameEnded_PlayersLeft_LocalPlayerId_DoesNotShowDialogOrNavigate()
    {
        // Arrange
        var navigationService = Substitute.For<INavigationService>();
        navigationService.AskForActionAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<UiAction>())
            .Returns(ci => ((UiAction[])ci.Args()[2])[0]);
        var game = CreateClientGame();
        game.SetBattleMap(BattleMapFactory.GenerateMap(2, 2, new SingleTerrainGenerator(2, 2, new ClearTerrain())));
        var playerId = Guid.NewGuid();
        await game.JoinGameWithUnits(new Player(playerId, "Player1", PlayerControlType.Human), [], []);
        _sut.Game = game;
        _sut.SetNavigationService(navigationService);

        // Act
        game.HandleCommand(new GameEndedCommand { GameOriginId = Guid.NewGuid(), Reason = GameEndReason.PlayersLeft, PlayerId = playerId });
        await Task.Delay(100);

        // Assert
        await navigationService.DidNotReceive().AskForActionAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<UiAction>());
        await navigationService.DidNotReceive().NavigateToRootAsync();
    }

    [Fact]
    public async Task ProcessGameEnded_PlayersLeft_NonLocalPlayerId_ShowsDialogAndNavigatesToRoot()
    {
        // Arrange
        var navigationService = Substitute.For<INavigationService>();
        navigationService.AskForActionAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<UiAction>())
            .Returns(ci => ((UiAction[])ci.Args()[2])[0]);
        var game = CreateClientGame();
        game.SetBattleMap(BattleMapFactory.GenerateMap(2, 2, new SingleTerrainGenerator(2, 2, new ClearTerrain())));
        await game.JoinGameWithUnits(new Player(Guid.NewGuid(), "Player1", PlayerControlType.Human), [], []);
        _sut.Game = game;
        _sut.SetNavigationService(navigationService);

        // Act
        game.HandleCommand(new GameEndedCommand { GameOriginId = Guid.NewGuid(), Reason = GameEndReason.PlayersLeft, PlayerId = Guid.NewGuid() });
        await WaitForAsync(() => navigationService.ReceivedCalls().Any(
            c => c.GetMethodInfo().Name == nameof(INavigationService.NavigateToRootAsync)));

        // Assert
        await navigationService.Received(1).NavigateToRootAsync();
        navigationService.ReceivedCalls().ShouldContain(
            c => c.GetMethodInfo().Name == nameof(INavigationService.AskForActionAsync));
    }

    [Theory]
    [InlineData(1, "Select Unit",true)]
    [InlineData(0, "", false)]
    public void UnitsToDeploy_ShouldBeVisible_WhenItsPlayersTurnToDeploy_AndThereAreUnitsToDeploy(
        int unitsToMove, 
        string actionLabel,
        bool expectedVisible)
    {
        // Arrange
        var playerId = Guid.NewGuid();
        var player = new Player(playerId, "Player1", PlayerControlType.Human);
        var unitData = MechFactoryTests.CreateDummyMechData();

        _game = CreateClientGame();
        _game.JoinGameWithUnits(player,[unitData],[]);
        _game.SetBattleMap(BattleMapFactory.GenerateMap(2, 2,
                                                         new SingleTerrainGenerator(2, 2, new ClearTerrain())));
        _sut.Game = _game;

        _game.HandleCommand(new ChangePhaseCommand()
        {
            Phase = PhaseNames.Deployment,
            GameOriginId = Guid.NewGuid()
        });
        _game.HandleCommand(new JoinGameCommand()
        {
            PlayerId = player.Id,
            Units = [unitData],
            PlayerName = player.Name,
            GameOriginId = Guid.NewGuid(),
            Tint = "#FF0000",
            PilotAssignments = [],
            IdempotencyKey = _idempotencyKey
        });

        // Act
        _game.HandleCommand(new ChangeActivePlayerCommand
        {
            PlayerId = player.Id,
            GameOriginId = Guid.NewGuid(),
            UnitsToPlay = unitsToMove
        });
        
        // Assert
        if (expectedVisible)
        {
            _sut.UnitsToDeploy.ShouldHaveSingleItem();
        }
        else
        {
            _sut.UnitsToDeploy.ShouldBeEmpty();
        }
        _sut.AreUnitsToDeployVisible.ShouldBe(expectedVisible);
        _sut.ActionInfoLabel.ShouldBe(actionLabel);
        _sut.IsUserActionLabelVisible.ShouldBe(expectedVisible);
    }
    
    [Fact]
    public void Units_ReturnsAllUnitsFromPlayers()
    {
        // Arrange
        var player1 = new Player(Guid.NewGuid(), "Player1", PlayerControlType.Human);
        var player2 = new Player(Guid.NewGuid(), "Player2", PlayerControlType.Human);

        var mechData = MechFactoryTests.CreateDummyMechData();
    
        _game.JoinGameWithUnits(player1, [mechData],[]);
        _game.HandleCommand(new JoinGameCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player1.Id,
            PlayerName = player1.Name,
            Units = [mechData],
            Tint = player1.Tint,
            PilotAssignments = []
        });
        _game.JoinGameWithUnits(player2, [mechData,mechData],[]);
        _game.HandleCommand(new JoinGameCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player2.Id,
            PlayerName = player2.Name,
            Units = [mechData,mechData],
            Tint = player2.Tint,
            PilotAssignments = []
        });

        // Act
        var units = _sut.Units.ToList();

        // Assert
        units.Count.ShouldBe(3);
    }

    [Fact]
    public void CommandLog_ShouldBeEmpty_WhenGameIsNotClientGame()
    {
        // Assert
        _sut.CommandLog.ShouldBeEmpty();
    }

    [Fact]
    public void CommandLog_ShouldUpdateWithNewCommands_WhenClientGameReceivesCommands()
    {
        // Arrange
        var playerId = Guid.NewGuid();
        var player = new Player(playerId, "Player1", PlayerControlType.Human);
        var clientGame = CreateClientGame();
        clientGame.JoinGameWithUnits(player, [],[]);
        clientGame.SetBattleMap(BattleMapFactory.GenerateMap(2, 2, new SingleTerrainGenerator(2, 2, new ClearTerrain())) );
        _sut.Game = clientGame;

        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player2",
            GameOriginId = Guid.NewGuid(),
            Units = [],
            Tint = "#FF0000",
            PilotAssignments = []
        };

        // Act
        clientGame.HandleCommand(joinCommand);

        // Assert
        _sut.CommandLog.Count.ShouldBe(1);
        _sut.CommandLog.First().ShouldBeEquivalentTo(joinCommand.Render(_localizationService, clientGame));
    }

    [Fact]
    public void CommandLog_ShouldPreserveCommandOrder_WhenMultipleCommandsReceived()
    {
        // Arrange
        var playerId = Guid.NewGuid();
        var player = new Player(playerId, "Player1", PlayerControlType.Human);
        var clientGame = CreateClientGame();
        clientGame.JoinGameWithUnits(player,[],[]);
        clientGame.SetBattleMap(BattleMapFactory.GenerateMap(2, 2, new SingleTerrainGenerator(2, 2, new ClearTerrain())));
        _sut.Game = clientGame;

        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player2",
            GameOriginId = Guid.NewGuid(),
            Units = [],
            Tint = "#FF0000",
            PilotAssignments = []
        };

        var phaseCommand = new ChangePhaseCommand
        {
            Phase = PhaseNames.Deployment,
            GameOriginId = Guid.NewGuid()
        };

        // Act
        clientGame.HandleCommand(joinCommand);
        clientGame.HandleCommand(phaseCommand);

        // Assert
        _sut.CommandLog.Count.ShouldBe(2);
        _sut.CommandLog.First().ShouldBeEquivalentTo(joinCommand.Render(_localizationService,clientGame));
        _sut.CommandLog.Last().ShouldBeEquivalentTo(phaseCommand.Render(_localizationService,clientGame));
    }

    [Fact]
    public void HexConfiguration_ShouldNotBeNull_AfterConstruction()
    {
        // Assert
        _sut.HexConfiguration.ShouldNotBeNull();
    }

    [Fact]
    public void AttachHandlers_RestoresHexConfigurationPropertyChangedSubscription()
    {
        // Arrange
        var propertyChangedEvents = new List<string>();
        _sut.PropertyChanged += (_, e) => propertyChangedEvents.Add(e.PropertyName ?? string.Empty);

        // Pre-assert - detached handler does not notify about HexConfiguration changes
        _sut.DetachHandlers();
        _sut.HexConfiguration.ShowOutline = false;
        propertyChangedEvents.ShouldNotContain(nameof(_sut.HexConfiguration));

        // Act
        _sut.AttachHandlers();

        // Assert - handler restored after re-attachment
        _sut.HexConfiguration.ShowHighlightLabels = true;
        propertyChangedEvents.ShouldContain(nameof(_sut.HexConfiguration));
    }

    [Fact]
    public void TerrainAssetService_ShouldBeInitialized_FromConstructor()
    {
        // Arrange & Act - _sut is already constructed in the test setup
        var terrainAssetService = _sut.TerrainAssetService;

        // Assert
        terrainAssetService.ShouldNotBeNull();
    }

    [Fact]
    public void ImageService_ShouldBeInitialized_FromConstructor()
    {
        // Arrange
        var imageService = Substitute.For<IImageService>();
        var dispatcherService = Substitute.For<IDispatcherService>();
        dispatcherService.RunOnUIThread(Arg.InvokeDelegate<Action>());
        dispatcherService.Scheduler.Returns(Scheduler.Immediate);

        // Act
        var viewModel = TestHelpers.BattleMapViewModelTestFactory.Create(
            imageService,
            Substitute.For<ITerrainAssetService>(),
            _localizationService,
            dispatcherService,
            Substitute.For<IRulesProvider>(),
            Substitute.For<IPlatformService>(),
            TestCombatUiStateFactory.Create(_localizationService),
            Substitute.For<ICommandPublisher>(),
            Substitute.For<ILogger<BattleMapViewModel>>());

        // Assert
        viewModel.ImageService.ShouldBe(imageService);
    }

    [Fact]
    public void UnitSpriteService_ShouldBeNull_WhenNotProvided()
    {
        // Arrange & Act - _sut is constructed without unitSpriteService parameter
        var unitSpriteService = _sut.UnitSpriteService;

        // Assert
        unitSpriteService.ShouldBeNull();
    }

    [Fact]
    public void UnitSpriteService_ShouldBeInitialized_WhenProvided()
    {
        // Arrange
        var unitSpriteService = Substitute.For<IUnitSpriteService>();
        var dispatcherService = Substitute.For<IDispatcherService>();
        dispatcherService.RunOnUIThread(Arg.InvokeDelegate<Action>());
        dispatcherService.Scheduler.Returns(Scheduler.Immediate);

        // Act
        var viewModel = TestHelpers.BattleMapViewModelTestFactory.Create(
            Substitute.For<IImageService>(),
            Substitute.For<ITerrainAssetService>(),
            _localizationService,
            dispatcherService,
            Substitute.For<IRulesProvider>(),
            Substitute.For<IPlatformService>(),
            TestCombatUiStateFactory.Create(_localizationService),
            Substitute.For<ICommandPublisher>(),
            Substitute.For<ILogger<BattleMapViewModel>>(),
            unitSpriteService: unitSpriteService);

        // Assert
        viewModel.UnitSpriteService.ShouldBe(unitSpriteService);
    }

    [Fact]
    public void TerrainBitmaskService_ShouldBeNull_WhenNotProvided()
    {
        // Arrange & Act - _sut is constructed without terrainBitmaskService parameter
        var terrainBitmaskService = _sut.TerrainBitmaskService;

        // Assert
        terrainBitmaskService.ShouldBeNull();
    }

    [Fact]
    public void TerrainBitmaskService_ShouldBeInitialized_WhenProvided()
    {
        // Arrange
        var imageService = Substitute.For<IImageService>();
        var terrainAssetService = Substitute.For<ITerrainAssetService>();
        var terrainBitmaskService = Substitute.For<ITerrainBitmaskService>();
        var dispatcherService = Substitute.For<IDispatcherService>();
        dispatcherService.RunOnUIThread(Arg.InvokeDelegate<Action>());
        dispatcherService.Scheduler.Returns(Scheduler.Immediate);

        // Act
        var viewModel = TestHelpers.BattleMapViewModelTestFactory.Create(
            imageService,
            terrainAssetService,
            _localizationService,
            dispatcherService,
            Substitute.For<IRulesProvider>(),
            Substitute.For<IPlatformService>(),
            TestCombatUiStateFactory.Create(_localizationService),
            Substitute.For<ICommandPublisher>(),
            Substitute.For<ILogger<BattleMapViewModel>>(),
            terrainBitmaskService: terrainBitmaskService);

        // Assert
        viewModel.TerrainBitmaskService.ShouldNotBeNull();
        viewModel.TerrainBitmaskService.ShouldBe(terrainBitmaskService);
    }

    [Fact]
    public void HighlightCoordinates_ComputesBoundaryOutlinesForProvidedCoordinates()
    {
        // Arrange
        var viewModel = CreateViewModel(new TerrainBitmaskService());
        var game = CreateClientGame();
        game.SetBattleMap(BattleMapFactory.GenerateMap(3, 3, new SingleTerrainGenerator(3, 3, new ClearTerrain())));
        viewModel.Game = game;

        var centerCoords = new HexCoordinates(1, 2);
        var topCoords = centerCoords.GetNeighbour(HexDirection.Top);
        var coordinates = new HashSet<HexCoordinates> { centerCoords, topCoords };

        // Act
        viewModel.HighlightCoordinates(coordinates, new MovementReachableHighlight(MovementType.Walk));

        // Assert
        viewModel.HighlightBoundaryOutlines.Count.ShouldBe(2);
        viewModel.HighlightBoundaryOutlines[centerCoords].EdgeMask.ShouldBe((byte)0b111110);
        viewModel.HighlightBoundaryOutlines[topCoords].EdgeMask.ShouldBe((byte)0b110111);
        viewModel.HighlightBoundaryOutlines[centerCoords].HighlightType.ShouldBeOfType<MovementReachableHighlight>();
        viewModel.Highlights.Has<MovementReachableHighlight>(centerCoords).ShouldBeTrue();
        viewModel.Highlights.Has<MovementReachableHighlight>(topCoords).ShouldBeTrue();
    }

    [Fact]
    public void ClearHighlights_ClearsBoundaryOutlines()
    {
        // Arrange
        var viewModel = CreateViewModel(new TerrainBitmaskService());
        var game = CreateClientGame();
        game.SetBattleMap(BattleMapFactory.GenerateMap(3, 3, new SingleTerrainGenerator(3, 3, new ClearTerrain())));
        viewModel.Game = game;

        var centerCoords = new HexCoordinates(1, 1);
        viewModel.HighlightCoordinates(
            new HashSet<HexCoordinates> { centerCoords },
            new MovementReachableHighlight(MovementType.Walk));

        // Act
        viewModel.ClearHighlights();

        // Assert
        viewModel.HighlightBoundaryOutlines.ShouldBeEmpty();
    }

    [Fact]
    public void HighlightCoordinates_MergesBoundaryOutlines_WhenCalledWithDifferentHighlightTypes()
    {
        // Arrange
        var viewModel = CreateViewModel(new TerrainBitmaskService());
        var game = CreateClientGame();
        game.SetBattleMap(BattleMapFactory.GenerateMap(3, 3, new SingleTerrainGenerator(3, 3, new ClearTerrain())));
        viewModel.Game = game;

        var movementCoords = new HexCoordinates(1, 1);
        var attackCoords = new HexCoordinates(2, 2);
        var attackTopCoords = attackCoords.GetNeighbour(HexDirection.Top);
        var movementSet = new HashSet<HexCoordinates> { movementCoords };
        var attackSet = new HashSet<HexCoordinates> { attackCoords, attackTopCoords };

        // Act
        viewModel.HighlightCoordinates(movementSet, new MovementReachableHighlight(MovementType.Walk));
        viewModel.HighlightCoordinates(attackSet, new AttackReachableHighlight(new List<string> { "Medium Laser" }));

        // Assert
        viewModel.HighlightBoundaryOutlines.Count.ShouldBe(3);
        viewModel.HighlightBoundaryOutlines[movementCoords].HighlightType.ShouldBeOfType<MovementReachableHighlight>();
        viewModel.HighlightBoundaryOutlines[attackCoords].HighlightType.ShouldBeOfType<AttackReachableHighlight>();
        viewModel.HighlightBoundaryOutlines[attackTopCoords].HighlightType.ShouldBeOfType<AttackReachableHighlight>();
        viewModel.Highlights.Has<MovementReachableHighlight>(movementCoords).ShouldBeTrue();
        viewModel.Highlights.Has<AttackReachableHighlight>(attackCoords).ShouldBeTrue();
        viewModel.Highlights.Has<AttackReachableHighlight>(attackTopCoords).ShouldBeTrue();
    }

    [Fact]
    public void HighlightRegions_ComputesBoundaryOutlinesForProvidedRegions()
    {
        // Arrange
        var viewModel = CreateViewModel(new TerrainBitmaskService());
        var game = CreateClientGame();
        game.SetBattleMap(BattleMapFactory.GenerateMap(3, 3, new SingleTerrainGenerator(3, 3, new ClearTerrain())));
        viewModel.Game = game;

        var movementCoords = new HexCoordinates(1, 1);
        var attackCoords = new HexCoordinates(2, 2);
        var attackNeighbour = attackCoords.GetNeighbour(HexDirection.Top);
        var regions = new Dictionary<HexCoordinates, IHexHighlightType>
        {
            { movementCoords, new MovementReachableHighlight(MovementType.Walk) },
            { attackCoords, new AttackReachableHighlight(new List<string> { "Medium Laser" }) },
            { attackNeighbour, new AttackReachableHighlight(new List<string> { "Medium Laser" }) }
        };

        // Act
        viewModel.HighlightRegions(regions);

        // Assert
        viewModel.HighlightBoundaryOutlines.Count.ShouldBe(3);
        viewModel.HighlightBoundaryOutlines[movementCoords].HighlightType.ShouldBeOfType<MovementReachableHighlight>();
        viewModel.HighlightBoundaryOutlines[attackCoords].HighlightType.ShouldBeOfType<AttackReachableHighlight>();
        viewModel.HighlightBoundaryOutlines[attackNeighbour].HighlightType.ShouldBeOfType<AttackReachableHighlight>();
        viewModel.Highlights.Has<MovementReachableHighlight>(movementCoords).ShouldBeTrue();
        viewModel.Highlights.Has<AttackReachableHighlight>(attackCoords).ShouldBeTrue();
        viewModel.Highlights.Has<AttackReachableHighlight>(attackNeighbour).ShouldBeTrue();
    }

    [Fact]
    public void HighlightRegions_DoesNothing_WhenDictionaryIsEmpty()
    {
        // Arrange
        var viewModel = CreateViewModel(new TerrainBitmaskService());
        var game = CreateClientGame();
        game.SetBattleMap(BattleMapFactory.GenerateMap(3, 3, new SingleTerrainGenerator(3, 3, new ClearTerrain())));
        viewModel.Game = game;

        viewModel.HighlightCoordinates(
            new HashSet<HexCoordinates> { new(1, 1) },
            new MovementReachableHighlight(MovementType.Walk));

        // Act
        viewModel.HighlightRegions(new Dictionary<HexCoordinates, IHexHighlightType>());

        // Assert
        viewModel.HighlightBoundaryOutlines.ShouldNotBeEmpty();
        viewModel.Highlights.Has<MovementReachableHighlight>(new HexCoordinates(1, 1)).ShouldBeTrue();
    }

    [Fact]
    public void HighlightCoordinates_ClearsBoundaryOutlines_WhenTerrainBitmaskServiceIsNull()
    {
        // Arrange
        var viewModel = CreateViewModel();
        var game = CreateClientGame();
        game.SetBattleMap(BattleMapFactory.GenerateMap(3, 3, new SingleTerrainGenerator(3, 3, new ClearTerrain())));
        viewModel.Game = game;

        var coordinates = new HashSet<HexCoordinates> { new(1, 1) };

        // Act
        viewModel.HighlightCoordinates(
            coordinates,
            new MovementReachableHighlight(MovementType.Walk));

        // Assert
        viewModel.HighlightBoundaryOutlines.ShouldBeEmpty();
        viewModel.Highlights.Has<MovementReachableHighlight>(new HexCoordinates(1, 1)).ShouldBeTrue();
    }

    [Fact]
    public void HighlightRegions_ClearsBoundaryOutlines_WhenTerrainBitmaskServiceIsNull()
    {
        // Arrange
        var viewModel = CreateViewModel();
        var game = CreateClientGame();
        game.SetBattleMap(BattleMapFactory.GenerateMap(3, 3, new SingleTerrainGenerator(3, 3, new ClearTerrain())));
        viewModel.Game = game;

        var regions = new Dictionary<HexCoordinates, IHexHighlightType>
        {
            { new HexCoordinates(1, 1), new MovementReachableHighlight(MovementType.Walk) }
        };

        // Act
        viewModel.HighlightRegions(regions);

        // Assert
        viewModel.HighlightBoundaryOutlines.ShouldBeEmpty();
        viewModel.Highlights.Has<MovementReachableHighlight>(new HexCoordinates(1, 1)).ShouldBeTrue();
    }

    [Fact]
    public void RemoveHighlight_RemovesSpecificHighlightFromCoordinates()
    {
        // Arrange
        var viewModel = CreateViewModel(new TerrainBitmaskService());
        var game = CreateClientGame();
        game.SetBattleMap(BattleMapFactory.GenerateMap(3, 3, new SingleTerrainGenerator(3, 3, new ClearTerrain())));
        viewModel.Game = game;

        var coords1 = new HexCoordinates(1, 1);
        var coords2 = new HexCoordinates(1, 2);
        viewModel.HighlightCoordinates(
            new HashSet<HexCoordinates> { coords1, coords2 },
            new MovementReachableHighlight(MovementType.Walk));

        // Act
        viewModel.RemoveHighlight<MovementReachableHighlight>(new HashSet<HexCoordinates> { coords1 });

        // Assert
        viewModel.HighlightBoundaryOutlines.Count.ShouldBe(1);
        viewModel.HighlightBoundaryOutlines.ContainsKey(coords1).ShouldBeFalse();
        viewModel.HighlightBoundaryOutlines.ContainsKey(coords2).ShouldBeTrue();
        viewModel.Highlights.Has<MovementReachableHighlight>(coords1).ShouldBeFalse();
        viewModel.Highlights.Has<MovementReachableHighlight>(coords2).ShouldBeTrue();
    }

    [Fact]
    public void RemoveHighlight_DoesNothing_WhenCoordinatesAreNotHighlighted()
    {
        // Arrange
        var viewModel = CreateViewModel(new TerrainBitmaskService());
        var game = CreateClientGame();
        game.SetBattleMap(BattleMapFactory.GenerateMap(3, 3, new SingleTerrainGenerator(3, 3, new ClearTerrain())));
        viewModel.Game = game;

        var coords = new HexCoordinates(1, 1);
        viewModel.HighlightCoordinates(
            new HashSet<HexCoordinates> { coords },
            new MovementReachableHighlight(MovementType.Walk));

        // Pre-assert
        viewModel.HighlightBoundaryOutlines.Count.ShouldBe(1);

        // Act
        viewModel.RemoveHighlight<MovementReachableHighlight>(new HashSet<HexCoordinates> { new(9, 9) });

        // Assert
        viewModel.HighlightBoundaryOutlines.Count.ShouldBe(1);
        viewModel.Highlights.Has<MovementReachableHighlight>(coords).ShouldBeTrue();
    }

    [Fact]
    public void Scheduler_ShouldReturnDispatcherServiceScheduler()
    {
        var scheduler = _sut.Scheduler;
        scheduler.ShouldBe(Scheduler.Immediate);
    }

    [Fact]
    public void IsMapSettingsPanelVisible_ShouldBeFalse_ByDefault()
    {
        // Assert
        _sut.IsMapSettingsPanelVisible.ShouldBeFalse();
    }

    [Fact]
    public void ToggleMapSettings_ShouldToggleIsMapSettingsPanelVisible()
    {
        // Arrange
        var propertyChangedEvents = new List<string>();
        _sut.PropertyChanged += (_, e) => propertyChangedEvents.Add(e.PropertyName ?? string.Empty);

        // Act & Assert - First toggle
        _sut.ToggleMapSettings();
        _sut.IsMapSettingsPanelVisible.ShouldBeTrue();
        propertyChangedEvents.ShouldContain(nameof(BattleMapViewModel.IsMapSettingsPanelVisible));

        // Clear events for the second test
        propertyChangedEvents.Clear();

        // Act & Assert - Second toggle
        _sut.ToggleMapSettings();
        _sut.IsMapSettingsPanelVisible.ShouldBeFalse();
        propertyChangedEvents.ShouldContain(nameof(BattleMapViewModel.IsMapSettingsPanelVisible));
    }

    [Fact]
    public void IsCommandLogExpanded_ShouldBeFalse_ByDefault()
    {
        // Assert
        _sut.IsCommandLogExpanded.ShouldBeFalse();
    }

    [Fact]
    public void ToggleCommandLog_ShouldToggleIsCommandLogExpanded()
    {
        // Arrange
        var propertyChangedEvents = new List<string>();
        _sut.PropertyChanged += (_, e) => propertyChangedEvents.Add(e.PropertyName ?? string.Empty);

        // Act & Assert - First toggle
        _sut.ToggleCommandLog();
        _sut.IsCommandLogExpanded.ShouldBeTrue();
        propertyChangedEvents.ShouldContain(nameof(BattleMapViewModel.IsCommandLogExpanded));

        // Clear events for the second test
        propertyChangedEvents.Clear();

        // Act & Assert - Second toggle
        _sut.ToggleCommandLog();
        _sut.IsCommandLogExpanded.ShouldBeFalse();
        propertyChangedEvents.ShouldContain(nameof(BattleMapViewModel.IsCommandLogExpanded));
    }

    [Fact]
    public void MovementPhase_WithActivePlayer_ShouldShowCorrectActionLabel()
    {
        // Arrange
        var player = new Player(Guid.NewGuid(), "Player1", PlayerControlType.Human);
        _game = CreateClientGame();
        _game.JoinGameWithUnits(player,[],[]);
        _game.SetBattleMap(BattleMapFactory.GenerateMap(2, 2,
                                                         new SingleTerrainGenerator(2, 2, new ClearTerrain())));
        _sut.Game = _game;

        _game.HandleCommand(new ChangePhaseCommand()
        {
            Phase = PhaseNames.Movement,
            GameOriginId = Guid.NewGuid()
        });
        _game.HandleCommand(new JoinGameCommand()
        {
            PlayerId = player.Id,
            Units = [MechFactoryTests.CreateDummyMechData()],
            PlayerName = player.Name,
            GameOriginId = Guid.NewGuid(),
            Tint = "#FF0000",
            PilotAssignments = [],
            IdempotencyKey = _idempotencyKey
        });
        
        // Act
        _game.HandleCommand(new ChangeActivePlayerCommand
        {
            PlayerId = player.Id,
            GameOriginId = Guid.NewGuid(),
            UnitsToPlay = 1
        });
        
        // Assert
        _sut.ActionInfoLabel.ShouldBe("Select unit to move");
        _sut.IsUserActionLabelVisible.ShouldBeTrue();
    }

    [Fact]
    public void WeaponsAttackPhase_WithUnitsToPlay_ShouldShowCorrectActionLabel()
    {
        // Arrange
        var player = new Player(Guid.NewGuid(), "Player1", PlayerControlType.Human);
        _game = CreateClientGame();
        _game.JoinGameWithUnits(player,[],[]);
        _game.SetBattleMap(BattleMapFactory.GenerateMap(2, 2,
            new SingleTerrainGenerator(2, 2, new ClearTerrain())));
        _sut.Game = _game;
        _game.HandleCommand(new JoinGameCommand()
        {
            PlayerId = player.Id,
            Units = [MechFactoryTests.CreateDummyMechData()],
            PlayerName = player.Name,
            GameOriginId = Guid.NewGuid(),
            Tint = "#FF0000",
            PilotAssignments = [],
            IdempotencyKey = _idempotencyKey
        });
        _game.HandleCommand(new ChangePhaseCommand()
        {
            Phase = PhaseNames.WeaponsAttack,
            GameOriginId = Guid.NewGuid()
        });
        
        // Act
        _game.HandleCommand(new ChangeActivePlayerCommand
        {
            PlayerId = player.Id,
            GameOriginId = Guid.NewGuid(),
            UnitsToPlay = 1
        });
        
        // Assert
        _sut.ActionInfoLabel.ShouldBe("Select unit to fire weapons");
        _sut.IsUserActionLabelVisible.ShouldBeTrue();
    }

    [Fact]
    public void WeaponsAttackPhase_WithNoUnitsToPlay_ShouldBeIdle()
    {
        // Arrange
        var player = new Player(Guid.NewGuid(), "Player1", PlayerControlType.Human);
        _game = CreateClientGame();
        _game.JoinGameWithUnits(player,[],[]);
        _game.SetBattleMap(BattleMapFactory.GenerateMap(2, 2,
            new SingleTerrainGenerator(2, 2, new ClearTerrain())));
        _sut.Game = _game;

        _game.HandleCommand(new ChangePhaseCommand()
        {
            Phase = PhaseNames.WeaponsAttack,
            GameOriginId = Guid.NewGuid()
        });
        _game.HandleCommand(new JoinGameCommand()
        {
            PlayerId = player.Id,
            Units = [],
            PlayerName = player.Name,
            GameOriginId = Guid.NewGuid(),
            Tint = "#FF0000",
            PilotAssignments = []
        });
        
        // Act
        _game.HandleCommand(new ChangeActivePlayerCommand
        {
            PlayerId = player.Id,
            GameOriginId = Guid.NewGuid(),
            UnitsToPlay = 0
        });
        
        // Assert
        _sut.ActionInfoLabel.ShouldBe("Wait");
        _sut.IsUserActionLabelVisible.ShouldBeFalse();
    }

    [Fact]
    public void ShowDirectionSelector_SetsPositionAndDirections()
    {
        // Arrange
        var position = new HexCoordinates(1, 1);
        var directions = new[] { HexDirection.Top, HexDirection.Bottom };

        // Act
        _sut.ShowDirectionSelector(position, directions);

        // Assert
        _sut.DirectionSelectorPosition.ShouldBe(position);
        _sut.IsDirectionSelectorVisible.ShouldBeTrue();
        _sut.AvailableDirections.ShouldBeEquivalentTo(directions);
    }

    [Fact]
    public void HideDirectionSelector_ClearsDirectionsAndVisibility()
    {
        // Arrange
        var position = new HexCoordinates(1, 1);
        var directions = new[] { HexDirection.Top, HexDirection.Bottom };
        _sut.ShowDirectionSelector(position, directions);

        // Act
        _sut.HideDirectionSelector();

        // Assert
        _sut.IsDirectionSelectorVisible.ShouldBeFalse();
        _sut.AvailableDirections.ShouldBeNull();
    }

    [Fact]
    public void ShowSurfaceSelector_SetsPositionViewModelAndVisibility()
    {
        // Arrange
        var position = new HexCoordinates(2, 3);
        var surfaceSelector = new SurfaceSelectorViewModel(
            [],
            _ => { },
            _localizationService);

        // Act
        _sut.ShowSurfaceSelector(position, surfaceSelector);

        // Assert
        _sut.SurfaceSelectorPosition.ShouldBe(position);
        _sut.SurfaceSelector.ShouldBe(surfaceSelector);
        _sut.IsSurfaceSelectorVisible.ShouldBeTrue();
    }

    [Fact]
    public void HideSurfaceSelector_ClearsVisibilityViewModelAndPosition()
    {
        // Arrange
        var position = new HexCoordinates(2, 3);
        var surfaceSelector = new SurfaceSelectorViewModel(
            [],
            _ => { },
            _localizationService);
        _sut.ShowSurfaceSelector(position, surfaceSelector);

        // Act
        _sut.HideSurfaceSelector();

        // Assert
        _sut.IsSurfaceSelectorVisible.ShouldBeFalse();
        _sut.SurfaceSelector.ShouldBeNull();
        _sut.SurfaceSelectorPosition.ShouldBeNull();
    }

    [Fact]
    public void HideSurfaceSelectorCommand_ExecutesHideSurfaceSelector()
    {
        // Arrange
        var position = new HexCoordinates(2, 3);
        var surfaceSelector = new SurfaceSelectorViewModel(
            [],
            _ => { },
            _localizationService);
        _sut.ShowSurfaceSelector(position, surfaceSelector);

        // Act
        _sut.HideSurfaceSelectorCommand.Execute(null);

        // Assert
        _sut.IsSurfaceSelectorVisible.ShouldBeFalse();
        _sut.SurfaceSelector.ShouldBeNull();
        _sut.SurfaceSelectorPosition.ShouldBeNull();
    }

    [Fact]
    public void HideSurfaceSelectorCommand_ReturnsTheSameInstance_OnSubsequentReads()
    {
        // Act
        var first = _sut.HideSurfaceSelectorCommand;
        var second = _sut.HideSurfaceSelectorCommand;

        // Assert
        second.ShouldBeSameAs(first);
    }

    [Fact]
    public void SurfaceSelectedCommand_CallsSelectSurfaceOnSelector()
    {
        // Arrange
        var hexSurface = HexSurface.Bridge;
        var selectedSurfaces = new List<HexSurface>();
        var surfaceSelector = new SurfaceSelectorViewModel(
            [],
            surface => selectedSurfaces.Add(surface),
            _localizationService);
        _sut.ShowSurfaceSelector(new HexCoordinates(1, 1), surfaceSelector);

        // Act
        _sut.SurfaceSelectedCommand.Execute(hexSurface);

        // Assert
        selectedSurfaces.ShouldHaveSingleItem();
        selectedSurfaces[0].ShouldBe(hexSurface);
    }

    [Theory]
    [InlineData(HexDirection.Top)]
    [InlineData(HexDirection.Bottom)]
    [InlineData(HexDirection.TopRight)]
    public void DirectionSelectedCommand_CallsHandleFacingSelectionOnCurrentState(HexDirection direction)
    {
        // Arrange
        var mockState = Substitute.For<IUiState>();
        SetCurrentState(_sut, mockState);

        // Act
        _sut.DirectionSelectedCommand.Execute(direction);

        // Assert
        mockState.Received(1).HandleFacingSelection(direction);
    }

    [Fact]
    public void IsSurfaceSelectorVisible_DefaultsToFalse()
    {
        // Act & Assert
        _sut.IsSurfaceSelectorVisible.ShouldBeFalse();
        _sut.SurfaceSelector.ShouldBeNull();
        _sut.SurfaceSelectorPosition.ShouldBeNull();
    }

    [Fact]
    public void IsRecordSheetButtonVisible_NoSelectedUnit_ReturnsFalse()
    {
        // Arrange
        _game.HandleCommand(new ChangePhaseCommand { GameOriginId = Guid.NewGuid(), Phase = PhaseNames.End });
        _sut.SelectedUnit = null;
        _sut.IsRecordSheetExpanded = false;

        // Act & Assert
        _sut.IsRecordSheetButtonVisible.ShouldBeFalse();
    }
    
    [Fact]
    public void IsRecordSheetPanelVisible_NoSelectedUnit_ReturnsFalse()
    {
        // Arrange
        _game.HandleCommand(new ChangePhaseCommand { GameOriginId = Guid.NewGuid(), Phase = PhaseNames.End });
        _sut.SelectedUnit = null;
        _sut.IsRecordSheetExpanded = false;

        // Act & Assert
        _sut.IsRecordSheetPanelVisible.ShouldBeFalse();
    }

    [Fact]
    public void IsRecordSheetButtonVisible_HasSelectedUnitButExpanded_ReturnsFalse()
    {
        var mockState = Substitute.For<IUiState>();
        var unit = new Mech("Mech", "MK1",20,[]);
        mockState.SelectedUnit.Returns(unit);
        SetCurrentState(_sut, mockState);
        _sut.IsRecordSheetExpanded = true;

        // Act & Assert
        _sut.IsRecordSheetButtonVisible.ShouldBeFalse();
    }

    [Fact]
    public void IsRecordSheetButtonVisible_HasSelectedUnitNotExpanded_ReturnsTrue()
    {
        var mockState = Substitute.For<IUiState>();
        var unit = new Mech("Mech", "MK1",20,[]);
        mockState.SelectedUnit.Returns(unit);
        SetCurrentState(_sut, mockState);
        _sut.IsRecordSheetExpanded = false;

        // Act & Assert
        _sut.IsRecordSheetButtonVisible.ShouldBeTrue();
    }
    
    [Fact]
    public void IsRecordSheetPanelVisible_HasSelectedUnitButExpanded_ReturnsTrue()
    {
        var mockState = Substitute.For<IUiState>();
        var unit = new Mech("Mech", "MK1",20,[]);
        mockState.SelectedUnit.Returns(unit);
        SetCurrentState(_sut, mockState);
        _sut.IsRecordSheetExpanded = true;

        // Act & Assert
        _sut.IsRecordSheetPanelVisible.ShouldBeTrue();
    }

    [Fact]
    public void IsRecordSheetPanelVisible_HasSelectedUnitNotExpanded_ReturnsFalse()
    {
        var mockState = Substitute.For<IUiState>();
        var unit = new Mech("Mech", "MK1",20,[]);
        mockState.SelectedUnit.Returns(unit);
        SetCurrentState(_sut, mockState);
        _sut.IsRecordSheetExpanded = false;

        // Act & Assert
        _sut.IsRecordSheetPanelVisible.ShouldBeFalse();
    }

    [Fact]
    public void ToggleRecordSheet_TogglesIsRecordSheetExpanded()
    {
        // Arrange
        _sut.IsRecordSheetExpanded = false;

        // Act
        _sut.ToggleRecordSheet();

        // Assert
        _sut.IsRecordSheetExpanded.ShouldBeTrue();

        // Act again
        _sut.ToggleRecordSheet();

        // Assert
        _sut.IsRecordSheetExpanded.ShouldBeFalse();
    }

    [Fact]
    public void ShouldAnimateMovementDots_AnimatesOnlyTheSelectedLocalMovementUnit()
    {
        // Arrange
        var (_, units) = SetUpMovementPhase(unitCount: 2);
        var opponentPlayer = JoinRemotePlayerWithUnit("Opponent", "#00FF00");
        var opponent = _game.Players.Single(p => p.Id == opponentPlayer.Id).Units.Single();
        AssignConsciousPilot(opponent);
        var opponentPosition = new HexPosition(new HexCoordinates(4, 4), HexDirection.Top);
        opponent.Deploy(opponentPosition, _game.BattleMap!.GetHex(opponentPosition.Coordinates));

        _sut.ShouldAnimateMovementDots(units[0]).ShouldBeFalse();
        _sut.ShouldAnimateMovementDots(units[1]).ShouldBeFalse();
        _sut.ShouldAnimateMovementDots(opponent).ShouldBeFalse();

        // Act - selection identifies the one movement unit whose dots animate.
        _sut.SelectedUnit = units[0];

        // Assert
        _sut.ShouldAnimateMovementDots(units[0]).ShouldBeTrue();
        _sut.ShouldAnimateMovementDots(units[1]).ShouldBeFalse("same-player unselected units stay static");
        _sut.ShouldAnimateMovementDots(opponent).ShouldBeFalse("opponent paths stay static");
    }

    [Fact]
    public void ShouldAnimateMovementDots_RejectsDisabledUndeployedAndImmobileUnits()
    {
        // Arrange
        var (player, units) = SetUpMovementPhase();
        var selected = units[0];
        _sut.SelectedUnit = selected;
        _sut.ShouldAnimateMovementDots(selected).ShouldBeTrue();

        IUnit EligibleCandidate()
        {
            var candidate = Substitute.For<IUnit>();
            candidate.Id.Returns(selected.Id);
            candidate.Owner.Returns((IPlayer)player);
            candidate.Position.Returns(selected.Position);
            return candidate;
        }

        var undeployed = EligibleCandidate();
        undeployed.Position.Returns((HexPosition?)null);
        _sut.ShouldAnimateMovementDots(undeployed).ShouldBeFalse("a unit without a deployed position has no path");

        var destroyed = EligibleCandidate();
        destroyed.IsDestroyed.Returns(true);
        _sut.ShouldAnimateMovementDots(destroyed).ShouldBeFalse("destroyed units cannot move");

        var outOfCommission = EligibleCandidate();
        outOfCommission.IsOutOfCommission.Returns(true);
        _sut.ShouldAnimateMovementDots(outOfCommission).ShouldBeFalse("out-of-commission units cannot move");

        var shutdown = EligibleCandidate();
        shutdown.IsShutdown.Returns(true);
        _sut.ShouldAnimateMovementDots(shutdown).ShouldBeFalse("shutdown units cannot move");

        var immobile = EligibleCandidate();
        immobile.IsImmobile.Returns(true);
        _sut.ShouldAnimateMovementDots(immobile).ShouldBeFalse("immobile units cannot move");
    }

    [Fact]
    public void ShouldAnimateMovementDots_AllowsDeferredContinuationAndProneRecovery()
    {
        // Arrange
        var (_, units) = SetUpMovementPhase();
        var unit = units[0];
        _sut.SelectedUnit = unit;
        var state = _sut.CurrentState.ShouldBeOfType<MovementState>();

        // Prone units are still eligible while the session allows their recovery.
        ((Mech)unit).SetProne();
        _sut.ShouldAnimateMovementDots(unit).ShouldBeTrue();
        state.Session.Step = MovementStep.ConfirmMovementAttack;
        _sut.ShouldAnimateMovementDots(unit).ShouldBeTrue();

        // A completed move normally rests, even for the still-selected unit.
        unit.Move(MovementPath.CreateSingleSegmentPath(unit.Position!), null, isCompleted: true);
        unit.HasMoved.ShouldBeTrue();
        _sut.ShouldAnimateMovementDots(unit).ShouldBeFalse();

        // The deferred continuation is the one HasMoved unit that can keep moving.
        state.Session.DeferredUnitId = unit.Id;
        _sut.ShouldAnimateMovementDots(unit).ShouldBeTrue();

        // Once the movement step is complete nothing animates.
        state.Session.Step = MovementStep.Completed;
        _sut.ShouldAnimateMovementDots(unit).ShouldBeFalse();
    }

    [Fact]
    public void ShouldAnimateMovementDots_StopsOnPhaseOrActivePlayerChanges()
    {
        // Arrange
        var (_, units) = SetUpMovementPhase();
        _sut.SelectedUnit = units[0];
        _sut.ShouldAnimateMovementDots(units[0]).ShouldBeTrue();

        // Act & assert - leaving the Movement phase stops the motion.
        SetPhase(PhaseNames.WeaponsAttack);
        _sut.ShouldAnimateMovementDots(units[0]).ShouldBeFalse();

        // Arrange - re-enter Movement with a different active player.
        SetPhase(PhaseNames.Movement);
        _sut.SelectedUnit = units[0];
        var opponentPlayer = JoinRemotePlayerWithUnit("Opponent", "#00FF00");
        var changed = new List<string>();
        _sut.PropertyChanged += (_, args) => changed.Add(args.PropertyName ?? string.Empty);

        // Act
        SetActivePlayerWithUnits(opponentPlayer.Id, 1);

        // Assert
        _sut.ShouldAnimateMovementDots(units[0]).ShouldBeFalse();
        changed.ShouldContain(nameof(BattleMapViewModel.AnimatePreviewMovementDots));
    }

    [Fact]
    public void ShouldAnimateMovementDots_StopsWhilePresentationCatchesUp()
    {
        // Arrange
        var (_, units) = SetUpMovementPhase();
        var unit = units[0];
        _sut.SelectedUnit = unit;
        _sut.ShowMovementPath(CreateMovementPreviewPath());
        _sut.AnimatePreviewMovementDots.ShouldBeTrue();
        _sut.NotifyPhaseAnimationStarted(TimeSpan.FromMinutes(5));

        // Act - a deferred phase change holds the presentation on Movement while catching up.
        SetPhase(PhaseNames.WeaponsAttack);
        _sut.IsPresentationCatchingUp.ShouldBeTrue();
        _sut.ShouldAnimateMovementDots(unit).ShouldBeFalse();
        _sut.AnimatePreviewMovementDots.ShouldBeFalse();

        // Assert - once caught up the phase change stops the motion as well.
        _sut.ExpirePhaseAnimationDeadline();
        _sut.IsPresentationCatchingUp.ShouldBeFalse();
        _sut.ShouldAnimateMovementDots(unit).ShouldBeFalse();
        _sut.AnimatePreviewMovementDots.ShouldBeFalse();
    }

    [Fact]
    public void AnimatePreviewMovementDots_TracksThePreviewOwnerAndNotifies()
    {
        // Arrange
        var (_, units) = SetUpMovementPhase();
        _sut.SelectedUnit = units[0];
        var changed = new List<string>();
        _sut.PropertyChanged += (_, args) => changed.Add(args.PropertyName ?? string.Empty);

        // Act
        _sut.ShowMovementPath(CreateMovementPreviewPath());

        // Assert
        _sut.AnimatePreviewMovementDots.ShouldBeTrue();
        changed.ShouldContain(nameof(BattleMapViewModel.AnimatePreviewMovementDots));

        // Act - clearing selection clears the movement owner as well.
        changed.Clear();
        _sut.SelectedUnit = null;

        // Assert
        _sut.HideMovementPath();
        _sut.AnimatePreviewMovementDots.ShouldBeFalse();
        changed.ShouldContain(nameof(BattleMapViewModel.AnimatePreviewMovementDots));
    }

    [Fact]
    public void AnimatePreviewMovementDots_WithoutAMovementOwnerRendersStatic()
    {
        // Arrange - Idle state has no movement unit to own a preview.
        var path = CreateMovementPreviewPath();

        // Act
        _sut.ShowMovementPath(path);

        // Assert
        _sut.MovementPath.ShouldNotBeNull();
        _sut.AnimatePreviewMovementDots.ShouldBeFalse();
    }

    [Fact]
    public async Task AnimatePreviewMovementDots_TracksPendingCommandsWithoutReplacingGeometry()
    {
        // Arrange
        var (player, units) = SetUpMovementPhase();
        var unit = units[0];
        _sut.SelectedUnit = unit;
        _sut.ShowMovementPath(CreateMovementPreviewPath());
        var path = _sut.MovementPath;
        _sut.AnimatePreviewMovementDots.ShouldBeTrue();
        var changed = new List<string>();
        _sut.PropertyChanged += (_, args) => changed.Add(args.PropertyName ?? string.Empty);
        MoveUnitCommand? published = null;
        _commandPublisher.When(publisher => publisher.PublishCommand(Arg.Any<IGameCommand>()))
            .Do(callInfo =>
            {
                if (callInfo.Arg<IGameCommand>() is MoveUnitCommand command)
                    published = command;
            });

        // Act - a pending command suspends local action permission.
        var pending = _game.MoveUnit(CreateWalkMove(unit.Id, player.Id));

        // Assert
        _game.HasPendingCommands.ShouldBeTrue();
        _sut.AnimatePreviewMovementDots.ShouldBeFalse();
        _sut.MovementPath.ShouldBeSameAs(path, "eligibility changes must not replace preview geometry");
        changed.ShouldContain(nameof(BattleMapViewModel.AnimatePreviewMovementDots));
        changed.ShouldNotContain(nameof(BattleMapViewModel.MovementPath));

        // Act - the rejected command restores permission without touching geometry.
        changed.Clear();
        var errorKey = published.ShouldNotBeNull().IdempotencyKey.ShouldNotBeNull();
        _game.HandleCommand(new ErrorCommand
        {
            GameOriginId = Guid.NewGuid(),
            IdempotencyKey = errorKey,
            ErrorCode = ErrorCode.ValidationFailed
        });
        (await pending).ShouldBeFalse();

        // Assert
        _sut.AnimatePreviewMovementDots.ShouldBeTrue();
        _sut.MovementPath.ShouldBeSameAs(path);
        changed.ShouldContain(nameof(BattleMapViewModel.AnimatePreviewMovementDots));
        changed.ShouldNotContain(nameof(BattleMapViewModel.MovementPath));
    }

    [Fact]
    public async Task DetachHandlers_StopsObservingPendingCommands()
    {
        // Arrange
        var (player, units) = SetUpMovementPhase();
        _sut.SelectedUnit = units[0];
        _sut.ShowMovementPath(CreateMovementPreviewPath());
        MoveUnitCommand? published = null;
        _commandPublisher.When(publisher => publisher.PublishCommand(Arg.Any<IGameCommand>()))
            .Do(callInfo =>
            {
                if (callInfo.Arg<IGameCommand>() is MoveUnitCommand command)
                    published = command;
            });
        _sut.DetachHandlers();
        var changed = new List<string>();
        _sut.PropertyChanged += (_, args) => changed.Add(args.PropertyName ?? string.Empty);

        // Act
        var pending = _game.MoveUnit(CreateWalkMove(units[0].Id, player.Id));

        // Assert
        changed.ShouldNotContain(nameof(BattleMapViewModel.AnimatePreviewMovementDots));

        var errorKey = published.ShouldNotBeNull().IdempotencyKey.ShouldNotBeNull();
        _game.HandleCommand(new ErrorCommand
        {
            GameOriginId = Guid.NewGuid(),
            IdempotencyKey = errorKey,
            ErrorCode = ErrorCode.ValidationFailed
        });
        await pending;
    }

    [Fact]
    public void ShowMovementPath_SetsMovementPathProperty()
    {
        // Arrange
        var path = new List<PathSegment>
        {
            new(
                new HexPosition(new HexCoordinates(1, 1), HexDirection.Top),
                new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom),
                [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }])
        };

        // Act
        _sut.ShowMovementPath(new MovementPath(path, MovementType.Walk));

        // Assert
        _sut.MovementPath.ShouldNotBeNull();
        _sut.MovementPath[0].From.ShouldBe(path[0].From);
        _sut.MovementPath[0].To.ShouldBe(path[0].To);
    }

    [Fact]
    public void ShowMovementPath_WithNull_ClearsMovementPath()
    {
        // Arrange
        var path = new List<PathSegment>
        {
            new(
                new HexPosition(new HexCoordinates(1, 1), HexDirection.Top),
                new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom),
                [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }])
        };
        _sut.ShowMovementPath(new MovementPath(path, MovementType.Walk));

        // Act
        _sut.ShowMovementPath(null);

        // Assert
        _sut.MovementPath.ShouldBeNull();
    }
    
    [Fact]
    public void ShowMovementPath_WithCostLessPath_ClearsMovementPath()
    {
        // Arrange
        var path = new List<PathSegment>
        {
            new(
                new HexPosition(new HexCoordinates(1, 1), HexDirection.Top),
                new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom),
                [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }])
        };
        _sut.ShowMovementPath(new MovementPath(path, MovementType.Walk));

        // Act
        _sut.ShowMovementPath(new MovementPath(new List<PathSegment>
        {
            new(
                new HexPosition(new HexCoordinates(1, 1), HexDirection.Top),
                new HexPosition(new HexCoordinates(1, 1), HexDirection.Top),
                [])
        }, MovementType.Walk));

        // Assert
        _sut.MovementPath.ShouldBeNull();
    }

    [Fact]
    public void ShowMovementPath_NotifiesPropertyChanged()
    {
        // Arrange
        var path = new List<PathSegment>
        {
            new(
                new HexPosition(new HexCoordinates(1, 1), HexDirection.Top),
                new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom),
                [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }])
        };
        var propertyChanged = false;
        _sut.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(BattleMapViewModel.MovementPath))
                propertyChanged = true;
        };

        // Act
        _sut.ShowMovementPath(new MovementPath(path, MovementType.Walk));

        // Assert
        propertyChanged.ShouldBeTrue();
    }

    [Fact]
    public void HideMovementPath_ClearsPathAndNotifiesChange()
    {
        // Arrange
        var path = new List<PathSegment>
        {
            new(
                new HexPosition(new HexCoordinates(1, 1), HexDirection.Top),
                new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom),
                [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }])
        };
        _sut.ShowMovementPath(new MovementPath(path, MovementType.Jump));
        var propertyChanged = false;
        _sut.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(BattleMapViewModel.MovementPath))
                propertyChanged = true;
        };

        // Act
        _sut.HideMovementPath();

        // Assert
        _sut.MovementPath.ShouldBeNull();
        propertyChanged.ShouldBeTrue();
    }

    [Fact]
    public void WeaponSelectionItems_WhenNotInWeaponsAttackState_ReturnsEmptyList()
    {
        // Act
        var items = _sut.WeaponSelectionItems;

        // Assert
        items.ShouldBeEmpty();
    }

    [Fact]
    public void WeaponSelectionItems_WhenInWeaponsAttackState_ReturnsWeaponsFromState()
    {
        // Arrange
        var mechData = MechFactoryTests.CreateDummyMechData();
        var battleMap = BattleMapFactory.GenerateMap(
            2, 11,
            new SingleTerrainGenerator(2, 11, new ClearTerrain()));
        var player = new Player(Guid.NewGuid(), "Player1", PlayerControlType.Human);
        var game = CreateClientGame();
        game.JoinGameWithUnits(player,[],[]);
        game.SetBattleMap(battleMap);
        _sut.Game = game;
        game.HandleCommand(new JoinGameCommand
        {
            PlayerName = "Player1",
            Units = [mechData],
            Tint = "#FF0000",
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            PilotAssignments = [],
            IdempotencyKey = _idempotencyKey
        });
        game.HandleCommand(new UpdatePlayerStatusCommand
        {
            PlayerStatus = PlayerStatus.Ready,
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id
        });
        game.HandleCommand(new ChangePhaseCommand
        {
            GameOriginId = Guid.NewGuid(),
            Phase = PhaseNames.WeaponsAttack
        });
        game.HandleCommand(new ChangeActivePlayerCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            UnitsToPlay = 1
        });
        
        // Place unit
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unit = _sut.Units.First();
        unit.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        unit.Deploy(position, null);
        
        // Select unit
        _sut.HandleHexSelection(game.BattleMap!.GetHexes().First(h=>h.Coordinates==position.Coordinates));

        // Act
        var items = _sut.WeaponSelectionItems.ToList();

        // Assert
        items.ShouldNotBeEmpty();
        items.Count.ShouldBe(unit.Parts.Values.Sum(p => p.GetComponents<Weapon>().Count()));
    }

    [Fact]
    public void IsWeaponSelectionVisible_WhenNotInWeaponsAttackState_ReturnsFalse()
    {
        // Act & Assert
        _sut.IsWeaponSelectionVisible.ShouldBeFalse();
    }

    [Fact]
    public void IsWeaponSelectionVisible_WhenInWeaponsAttackStateWithoutTarget_ReturnsFalse()
    {
        // Arrange
        var mechData = MechFactoryTests.CreateDummyMechData();
        var battleMap = BattleMapFactory.GenerateMap(
            2, 11,
            new SingleTerrainGenerator(2, 11, new ClearTerrain()));
        var player = new Player(Guid.NewGuid(), "Player1", PlayerControlType.Human);
        var game = CreateClientGame();
        game.JoinGameWithUnits(player,[],[]);
        game.SetBattleMap(battleMap);
        _sut.Game = game;
        game.HandleCommand(new JoinGameCommand
        {
            PlayerName = "Player1",
            Units = [mechData],
            Tint = "#FF0000",
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            PilotAssignments = []
        });
        game.HandleCommand(new UpdatePlayerStatusCommand
        {
            PlayerStatus = PlayerStatus.Ready,
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id
        });
        game.HandleCommand(new ChangeActivePlayerCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            UnitsToPlay = 1
        });
        game.HandleCommand(new ChangePhaseCommand
        {
            GameOriginId = Guid.NewGuid(),
            Phase = PhaseNames.WeaponsAttack
        });

        // Place unit
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unit = _sut.Units.First();
        unit.Deploy(position, null);
        
        // Select unit
        _sut.HandleHexSelection(game.BattleMap!.GetHexes().First(h=>h.Coordinates==position.Coordinates));
        
        // Act & Assert
        _sut.IsWeaponSelectionVisible.ShouldBeFalse();
    }

    [Fact]
    public void IsWeaponSelectionVisible_WhenInWeaponsAttackStateWithTarget_ReturnsTrue()
    {
        // Arrange
        var mechData = MechFactoryTests.CreateDummyMechData();
        var battleMap = BattleMapFactory.GenerateMap(
            2, 11,
            new SingleTerrainGenerator(2, 11, new ClearTerrain()));
        var player1 = new Player(Guid.NewGuid(), "Player1", PlayerControlType.Human);
        var player2 = new Player(Guid.NewGuid(), "Player2", PlayerControlType.Human);
        var game = CreateClientGame();
        game.JoinGameWithUnits(player1,[],[]);
        game.HandleCommand(new JoinGameCommand
        {
            PlayerName = "Player1",
            Units = [mechData],
            Tint = "#FF0000",
            GameOriginId = Guid.NewGuid(),
            PlayerId = player1.Id,
            PilotAssignments = [],
            IdempotencyKey = _idempotencyKey
        });
        game.JoinGameWithUnits(player2,[],[]);
        game.SetBattleMap(battleMap);
        
        _sut.Game = game;
        
        game.HandleCommand(new JoinGameCommand
        {
            PlayerName = "Player2",
            Units = [mechData],
            Tint = "#00FF00",
            GameOriginId = Guid.NewGuid(),
            PlayerId = player2.Id,
            PilotAssignments = [],
            IdempotencyKey = _idempotencyKey
        });
        game.HandleCommand(new UpdatePlayerStatusCommand
        {
            PlayerStatus = PlayerStatus.Ready,
            GameOriginId = Guid.NewGuid(),
            PlayerId = player1.Id
        });
        game.HandleCommand(new UpdatePlayerStatusCommand
        {
            PlayerStatus = PlayerStatus.Ready,
            GameOriginId = Guid.NewGuid(),
            PlayerId = player2.Id
        });
        game.HandleCommand(new ChangePhaseCommand
        {
            GameOriginId = Guid.NewGuid(),
            Phase = PhaseNames.WeaponsAttack
        });
        game.HandleCommand(new ChangeActivePlayerCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player1.Id,
            UnitsToPlay = 1
        });


        // Place units
        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var attacker = _sut.Units.First(u => u.Owner!.Id == player1.Id);
        var pilot = Substitute.For<IPilot>();
        pilot.IsConscious.Returns(true);
        attacker.AssignPilot(pilot);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        attacker.Deploy(attackerPosition, null);
        
        var targetPosition = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);
        var target = _sut.Units.First(u => u.Owner!.Id == player2.Id);
        target.Deploy(targetPosition, null);
        
        // Select attacker
        _sut.HandleHexSelection(game.BattleMap!.GetHexes().First(h=>h.Coordinates==attackerPosition.Coordinates));
        
        _sut.HandleHexSelection(game.BattleMap.GetHexes().First(h=>h.Coordinates==targetPosition.Coordinates));
        
        // Act & Assert
        _sut.IsWeaponSelectionVisible.ShouldBeTrue();

        // The firing-arc legend follows the attacker, which this state has.
        _sut.IsAttackOverlayVisible.ShouldBeTrue();
    }

    [Fact]
    public void IsWeaponSelectionVisible_CanBeClosedAndReopened()
    {
        // Arrange
        var mechData = MechFactoryTests.CreateDummyMechData();
        var battleMap = BattleMapFactory.GenerateMap(
            2, 11,
            new SingleTerrainGenerator(2, 11, new ClearTerrain()));
        var player1 = new Player(Guid.NewGuid(), "Player1", PlayerControlType.Human);
        var player2 = new Player(Guid.NewGuid(), "Player2", PlayerControlType.Human);
        var game = CreateClientGame();
        game.JoinGameWithUnits(player1,[],[]);
        game.HandleCommand(new JoinGameCommand
        {
            PlayerName = "Player1",
            Units = [mechData],
            Tint = "#FF0000",
            GameOriginId = Guid.NewGuid(),
            PlayerId = player1.Id,
            PilotAssignments = [],
            IdempotencyKey = _idempotencyKey
        });
        game.JoinGameWithUnits(player2,[],[]);
        game.SetBattleMap(battleMap);
        
        _sut.Game = game;
        
        game.HandleCommand(new JoinGameCommand
        {
            PlayerName = "Player2",
            Units = [mechData],
            Tint = "#00FF00",
            GameOriginId = Guid.NewGuid(),
            PlayerId = player2.Id,
            PilotAssignments = [],
            IdempotencyKey = _idempotencyKey
        });
        game.HandleCommand(new UpdatePlayerStatusCommand
        {
            PlayerStatus = PlayerStatus.Ready,
            GameOriginId = Guid.NewGuid(),
            PlayerId = player1.Id
        });
        game.HandleCommand(new UpdatePlayerStatusCommand
        {
            PlayerStatus = PlayerStatus.Ready,
            GameOriginId = Guid.NewGuid(),
            PlayerId = player2.Id
        });
        game.HandleCommand(new ChangePhaseCommand
        {
            GameOriginId = Guid.NewGuid(),
            Phase = PhaseNames.WeaponsAttack
        });
        game.HandleCommand(new ChangeActivePlayerCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player1.Id,
            UnitsToPlay = 1
        });


        // Place units
        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var attacker = _sut.Units.First(u => u.Owner!.Id == player1.Id);
        var pilot = Substitute.For<IPilot>();
        pilot.IsConscious.Returns(true);
        attacker.AssignPilot(pilot);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        attacker.Deploy(attackerPosition, null);
        
        var targetPosition = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);
        var target = _sut.Units.First(u => u.Owner!.Id == player2.Id);
        target.Deploy(targetPosition, null);
        
        // Select attacker
        _sut.HandleHexSelection(game.BattleMap!.GetHexes().First(h=>h.Coordinates==attackerPosition.Coordinates));
        
        _sut.HandleHexSelection(game.BattleMap.GetHexes().First(h=>h.Coordinates==targetPosition.Coordinates));
        
        // Act & Assert - Initially visible
        _sut.IsWeaponSelectionVisible.ShouldBeTrue();

        // Act & Assert - Can be closed
        _sut.CloseWeaponSelectionCommand();
        _sut.IsWeaponSelectionVisible.ShouldBeFalse();

        // Act & Assert - Can be reopened
        _sut.HandleHexSelection(game.BattleMap.GetHexes().First(h=>h.Coordinates==targetPosition.Coordinates));
        _sut.IsWeaponSelectionVisible.ShouldBeTrue();

        // Act & Assert - Stays closed when changing phase
        _sut.IsWeaponSelectionVisible = false;
        game.HandleCommand(new ChangePhaseCommand
        {
            GameOriginId = Guid.NewGuid(),
            Phase = PhaseNames.Movement
        });
        _sut.IsWeaponSelectionVisible.ShouldBeFalse();
    }

    [Fact]
    public void Attacker_ShouldBeStateAttacker_DuringWeaponsAttack()
    {
        // Arrange
        var mechData = MechFactoryTests.CreateDummyMechData();
        var battleMap = BattleMapFactory.GenerateMap(
            2, 11,
            new SingleTerrainGenerator(2, 11, new ClearTerrain()));
        var player1 = new Player(Guid.NewGuid(), "Player1", PlayerControlType.Human);
        var game = CreateClientGame();
        game.JoinGameWithUnits(player1,[],[]);
        game.SetBattleMap(battleMap);

        _sut.Game = game;
        game.HandleCommand(new JoinGameCommand
        {
            PlayerName = "Player1",
            Units = [mechData],
            Tint = "#FF0000",
            GameOriginId = Guid.NewGuid(),
            PlayerId = player1.Id,
            PilotAssignments = [],
            IdempotencyKey = _idempotencyKey
        });
        game.HandleCommand(new UpdatePlayerStatusCommand
        {
            PlayerStatus = PlayerStatus.Ready,
            GameOriginId = Guid.NewGuid(),
            PlayerId = player1.Id
        });
        game.HandleCommand(new ChangePhaseCommand
        {
            GameOriginId = Guid.NewGuid(),
            Phase = PhaseNames.WeaponsAttack
        });
        game.HandleCommand(new ChangeActivePlayerCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player1.Id,
            UnitsToPlay = 1
        });

        // Place units
        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var attacker = _sut.Units.First(u => u.Owner!.Id == player1.Id);
        attacker.Deploy(attackerPosition, null);

        // Act Select attacker
        _sut.HandleHexSelection(game.BattleMap!.GetHexes()
            .First(h => h.Coordinates == attackerPosition.Coordinates));
        
        // Assert
        _sut.Attacker.ShouldBe(attacker);
    }
    
    [Fact]
    public void Attacker_ShouldBeNull_WhenNotInWeaponsAttack()
    {
        // Arrange
        var mechData = MechFactoryTests.CreateDummyMechData();
        var battleMap = BattleMapFactory.GenerateMap(
            2, 11,
            new SingleTerrainGenerator(2, 11, new ClearTerrain()));
        var player1 = new Player(Guid.NewGuid(), "Player1", PlayerControlType.Human);
        var game = CreateClientGame();
        game.JoinGameWithUnits(player1, [],[]);
        game.SetBattleMap(battleMap);

        _sut.Game = game;
        game.HandleCommand(new JoinGameCommand
        {
            PlayerName = "Player1",
            Units = [mechData],
            Tint = "#FF0000",
            GameOriginId = Guid.NewGuid(),
            PlayerId = player1.Id,
            PilotAssignments = []
        });
        game.HandleCommand(new UpdatePlayerStatusCommand
        {
            PlayerStatus = PlayerStatus.Ready,
            GameOriginId = Guid.NewGuid(),
            PlayerId = player1.Id
        });
        
        // Assert
        _sut.Attacker.ShouldBeNull();
    }

    [Fact]
    public void WeaponAttackVisuals_ArePublished_WhenUnitAnimationsAreEnabled()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        var attackerPlayer = JoinPlayerWithUnit("Attacker", "#FF0000");
        var targetPlayer = JoinPlayerWithUnit("Target", "#00FF00");
        var attacker = _game.Players.Single(p => p.Id == attackerPlayer.Id).Units.Single();
        var target = _game.Players.Single(p => p.Id == targetPlayer.Id).Units.Single();
        DeployOnFreshMap(attacker);
        var targetPosition = new HexPosition(new HexCoordinates(1, 0), HexDirection.Top);
        target.Deploy(targetPosition, _game.BattleMap!.GetHex(targetPosition.Coordinates));

        WeaponAttackVisualRequest? received = null;
        using var subscription = _sut.WeaponAttackVisuals.Subscribe(request => received = request);

        // Act
        _game.HandleCommand(new WeaponAttackResolutionCommand
        {
            ResolutionId = Guid.NewGuid(),
            PlayerId = attackerPlayer.Id,
            AttackerId = attacker.Id,
            TargetId = target.Id,
            WeaponData = new ComponentData
            {
                Type = MakaMekComponent.MediumLaser,
                Assignments = [new LocationSlotAssignment(PartLocation.LeftTorso, 1, 1)]
            },
            ResolutionData = new AttackResolutionData(
                ToHitNumber: 7,
                AttackRoll: [new DiceResult(6)],
                IsHit: true,
                AttackDirection: HitDirection.Front,
                ExternalHeat: 0),
            GameOriginId = Guid.NewGuid()
        });

        // Assert
        received.ShouldNotBeNull();
        received.AttackerId.ShouldBe(attacker.Id);
        received.TargetId.ShouldBe(target.Id);
        received.WeaponComponent.ShouldBe(MakaMekComponent.MediumLaser);
        received.MountedPart.ShouldBe(PartLocation.LeftTorso);
        received.TargetPart.ShouldBe(PartLocation.CenterTorso);
        received.Style.Kind.ShouldBe(WeaponAttackVisualKind.Laser);
    }

    [Fact]
    public void WeaponAttackVisuals_CarryTheFiringWeaponClusters()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        var equipment = new List<ComponentData>
        {
            new()
            {
                Type = MakaMekComponent.LRM10,
                Assignments = [new LocationSlotAssignment(PartLocation.RightArm, 1, 1)]
            }
        };
        var attackerPlayer = JoinPlayerWithUnit("Attacker", "#FF0000", equipment: equipment);
        var targetPlayer = JoinPlayerWithUnit("Target", "#00FF00");
        var attacker = _game.Players.Single(p => p.Id == attackerPlayer.Id).Units.Single();
        var target = _game.Players.Single(p => p.Id == targetPlayer.Id).Units.Single();
        DeployOnFreshMap(attacker);
        var targetPosition = new HexPosition(new HexCoordinates(1, 0), HexDirection.Top);
        target.Deploy(targetPosition, _game.BattleMap!.GetHex(targetPosition.Coordinates));

        var resolution = new AttackResolutionData(
            ToHitNumber: 7,
            AttackRoll: [new DiceResult(6)],
            IsHit: true,
            AttackDirection: HitDirection.Front,
            ExternalHeat: 0,
            HitLocationsData: new AttackHitLocationsData([], 10, [], 10));

        WeaponAttackVisualRequest? received = null;
        using var subscription = _sut.WeaponAttackVisuals.Subscribe(request => received = request);

        // Act
        _game.HandleCommand(new WeaponAttackResolutionCommand
        {
            ResolutionId = Guid.NewGuid(),
            PlayerId = attackerPlayer.Id,
            AttackerId = attacker.Id,
            TargetId = target.Id,
            WeaponData = new ComponentData
            {
                Type = MakaMekComponent.LRM10,
                Assignments = [new LocationSlotAssignment(PartLocation.RightArm, 1, 1)]
            },
            ResolutionData = resolution,
            GameOriginId = Guid.NewGuid()
        });

        // Assert
        received.ShouldNotBeNull();
        received.ClusterSize.ShouldBe(5, "the visual reads the cluster size from the fired weapon");
        received.ClusterCount.ShouldBe(2, "the visual reads the cluster count from the fired weapon");
        received.SalvoCount.ShouldBe(10);
    }

    [Fact]
    public void WeaponAttackVisuals_UseTheDamagedLocation_AsTheTargetPart()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        var attackerPlayer = JoinPlayerWithUnit("Attacker", "#FF0000");
        var targetPlayer = JoinPlayerWithUnit("Target", "#00FF00");
        var attacker = _game.Players.Single(p => p.Id == attackerPlayer.Id).Units.Single();
        var target = _game.Players.Single(p => p.Id == targetPlayer.Id).Units.Single();
        DeployOnFreshMap(attacker);
        var targetPosition = new HexPosition(new HexCoordinates(1, 0), HexDirection.Top);
        target.Deploy(targetPosition, _game.BattleMap!.GetHex(targetPosition.Coordinates));

        var hitLocations = new AttackHitLocationsData(
            [
                new LocationHitData(
                    [new LocationDamageData(PartLocation.LeftArm, 5, 0, false)],
                    [],
                    [],
                    PartLocation.CenterTorso)
            ],
            5,
            [],
            1);
        var resolution = new AttackResolutionData(
            ToHitNumber: 7,
            AttackRoll: [new DiceResult(6)],
            IsHit: true,
            AttackDirection: HitDirection.Front,
            ExternalHeat: 0,
            HitLocationsData: hitLocations);

        WeaponAttackVisualRequest? received = null;
        using var subscription = _sut.WeaponAttackVisuals.Subscribe(request => received = request);

        // Act
        _game.HandleCommand(CreateWeaponAttackResolution(attacker, target, attackerPlayer.Id, resolution));

        // Assert
        received.ShouldNotBeNull();
        received.TargetPart.ShouldBe(PartLocation.LeftArm);
    }

    [Fact]
    public void WeaponAttackVisuals_UseTheInitialLocation_WhenTheHitLocationHasNoDamage()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        var attackerPlayer = JoinPlayerWithUnit("Attacker", "#FF0000");
        var targetPlayer = JoinPlayerWithUnit("Target", "#00FF00");
        var attacker = _game.Players.Single(p => p.Id == attackerPlayer.Id).Units.Single();
        var target = _game.Players.Single(p => p.Id == targetPlayer.Id).Units.Single();
        DeployOnFreshMap(attacker);
        var targetPosition = new HexPosition(new HexCoordinates(1, 0), HexDirection.Top);
        target.Deploy(targetPosition, _game.BattleMap!.GetHex(targetPosition.Coordinates));

        var hitLocations = new AttackHitLocationsData(
            [new LocationHitData([], [], [], PartLocation.RightTorso)],
            0,
            [],
            0);
        var resolution = new AttackResolutionData(
            ToHitNumber: 7,
            AttackRoll: [new DiceResult(6)],
            IsHit: true,
            AttackDirection: HitDirection.Front,
            ExternalHeat: 0,
            HitLocationsData: hitLocations);

        WeaponAttackVisualRequest? received = null;
        using var subscription = _sut.WeaponAttackVisuals.Subscribe(request => received = request);

        // Act
        _game.HandleCommand(CreateWeaponAttackResolution(attacker, target, attackerPlayer.Id, resolution));

        // Assert
        received.ShouldNotBeNull();
        received.TargetPart.ShouldBe(PartLocation.RightTorso);
    }

    [Fact]
    public void WeaponAttackVisuals_AreNotPublished_WhenUnitAnimationsAreDisabled()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(false);
        var attackerPlayer = JoinPlayerWithUnit("Attacker", "#FF0000");
        var targetPlayer = JoinPlayerWithUnit("Target", "#00FF00");
        var attacker = _game.Players.Single(p => p.Id == attackerPlayer.Id).Units.Single();
        var target = _game.Players.Single(p => p.Id == targetPlayer.Id).Units.Single();
        DeployOnFreshMap(attacker);
        var targetPosition = new HexPosition(new HexCoordinates(1, 0), HexDirection.Top);
        target.Deploy(targetPosition, _game.BattleMap!.GetHex(targetPosition.Coordinates));

        WeaponAttackVisualRequest? received = null;
        using var subscription = _sut.WeaponAttackVisuals.Subscribe(request => received = request);

        // Act
        _game.HandleCommand(new WeaponAttackResolutionCommand
        {
            ResolutionId = Guid.NewGuid(),
            PlayerId = attackerPlayer.Id,
            AttackerId = attacker.Id,
            TargetId = target.Id,
            WeaponData = new ComponentData
            {
                Type = MakaMekComponent.MediumLaser,
                Assignments = [new LocationSlotAssignment(PartLocation.LeftTorso, 1, 1)]
            },
            ResolutionData = new AttackResolutionData(
                ToHitNumber: 7,
                AttackRoll: [new DiceResult(6)],
                IsHit: true,
                AttackDirection: HitDirection.Front,
                ExternalHeat: 0),
            GameOriginId = Guid.NewGuid()
        });

        // Assert
        received.ShouldBeNull();
    }

    [Fact]
    public void ReplayedWeaponAttackEffect_RearmsThePhaseGate()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        _localizationService.GetString("Phase_Movement").Returns("Movement");
        _localizationService.GetString("Phase_WeaponsAttack").Returns("Weapons Attack");
        try
        {
            var attackerPlayer = JoinPlayerWithUnit("Attacker", "#FF0000");
            var targetPlayer = JoinPlayerWithUnit("Target", "#00FF00");
            var attacker = _game.Players.Single(p => p.Id == attackerPlayer.Id).Units.Single();
            var target = _game.Players.Single(p => p.Id == targetPlayer.Id).Units.Single();
            DeployOnFreshMap(attacker);
            var targetPosition = new HexPosition(new HexCoordinates(1, 0), HexDirection.Top);
            target.Deploy(targetPosition, _game.BattleMap!.GetHex(targetPosition.Coordinates));
            SetPhase(PhaseNames.Movement);
            SetActivePlayerWithUnits(attackerPlayer.Id, 1);
            _sut.CurrentState.ShouldBeOfType<MovementState>();

            _sut.NotifyPhaseAnimationStarted(TimeSpan.FromSeconds(5));
            SetPhase(PhaseNames.WeaponsAttack);
            _sut.IsPresentationCatchingUp.ShouldBeTrue();

            var visuals = 0;
            using var subscription = _sut.WeaponAttackVisuals.Subscribe(_ =>
            {
                visuals++;
                // The view arms the gate when the effect it just created starts playing.
                _sut.NotifyPhaseAnimationStarted(TimeSpan.FromSeconds(5));
            });

            var resolution = new AttackResolutionData(
                ToHitNumber: 7,
                AttackRoll: [new DiceResult(6)],
                IsHit: true,
                AttackDirection: HitDirection.Front,
                ExternalHeat: 0);
            _game.HandleCommand(CreateWeaponAttackResolution(attacker, target, attackerPlayer.Id, resolution));
            _sut.IsPresentationCatchingUp.ShouldBeTrue();

            // Act - the deadline expires and replays the queued resolution, whose effect plays.
            _sut.ExpirePhaseAnimationDeadline();

            // Assert - the replayed effect holds the rest of the catch-up until its deadline passes.
            visuals.ShouldBe(1);
            _sut.IsPresentationCatchingUp.ShouldBeTrue();
            _sut.IsPhaseAnimationActive.ShouldBeTrue();

            _sut.ExpirePhaseAnimationDeadline();

            _sut.IsPresentationCatchingUp.ShouldBeFalse();
        }
        finally
        {
            _gamePresentation.SetUnitAnimationEnabled(false);
        }
    }

    [Fact]
    public void WeaponAttackIndicators_ShouldBePopulated_WhenWeaponAttackDeclarationCommandReceived()
    {
        // Arrange
        var playerId = Guid.NewGuid();
        var player = new Player(playerId, "Player1", PlayerControlType.Human);
        var targetPlayerId = Guid.NewGuid();
        var targetPlayer = new Player(targetPlayerId, "Player2", PlayerControlType.Human);
        
        var mechData = MechFactoryTests.CreateDummyMechData();
        mechData.Id = Guid.NewGuid();
        // Create a game with the players
        var game = CreateClientGame();
        game.JoinGameWithUnits(player, [],[]);
        game.JoinGameWithUnits(targetPlayer, [],[]);
        game.SetBattleMap(BattleMapFactory.GenerateMap(3, 3, new SingleTerrainGenerator(3, 3, new ClearTerrain())));
        
        _sut.Game = game;
        game.HandleCommand(new JoinGameCommand
        {
            PlayerName = "Player1",
            Units = [mechData],
            Tint = "#ffffff",
            GameOriginId = Guid.NewGuid(),
            PlayerId = playerId,
            PilotAssignments = []
        });
        mechData.Id = Guid.NewGuid();
        game.HandleCommand(new JoinGameCommand
        {
            PlayerName = "Player2",
            Units = [mechData],
            Tint = "#FF0000",
            GameOriginId = Guid.NewGuid(),
            PlayerId = targetPlayerId,
            PilotAssignments = []
        });
        game.HandleCommand(new UpdatePlayerStatusCommand
        {
            PlayerStatus = PlayerStatus.Ready,
            GameOriginId = Guid.NewGuid(),
            PlayerId = playerId
        });
        game.HandleCommand(new UpdatePlayerStatusCommand
        {
            PlayerStatus = PlayerStatus.Ready,
            GameOriginId = Guid.NewGuid(),
            PlayerId = targetPlayerId
        });
        
        // Deploy units to positions
        var attackerPosition = new HexPosition(new HexCoordinates(2, 2), HexDirection.Top);
        var targetPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var attacker = _sut.Units.First(u => u.Owner!.Id == playerId);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        var target = _sut.Units.First(u => u.Owner!.Id == targetPlayerId);
        attacker.Deploy(attackerPosition, null);
        target.Deploy(targetPosition, null);
        
        // Get a weapon from the attacker to use in the command
        var weapon = attacker.Parts.Values.SelectMany(p => p.GetComponents<Weapon>()).First();
        
        // Create weapon target data
        var weaponTargetData = new WeaponTargetData
        {
            TargetId = target.Id,
            Weapon = new ComponentData
            {
                Name = weapon.Name,
                Type = weapon.ComponentType,
                Assignments = [new LocationSlotAssignment(weapon.MountedOn[0].Location, weapon.MountedAtFirstLocationSlots.First(), weapon.MountedAtFirstLocationSlots.Length)]
            },
            IsPrimaryTarget = true
        };
        
        // Create the weapon attack declaration command
        var weaponAttackCommand = new WeaponAttackDeclarationCommand
        {
            PlayerId = playerId,
            UnitId = attacker.Id,
            WeaponTargets = [weaponTargetData],
            GameOriginId = Guid.NewGuid()
        };
        
        // Act
        game.HandleCommand(weaponAttackCommand);
        
        // Assert
        _sut.WeaponAttackIndicators.ShouldNotBeNull();
        _sut.WeaponAttackIndicators.Count.ShouldBe(1);
        
        var attack = _sut.WeaponAttackIndicators.First();
        attack.From.ShouldBe(attackerPosition.Coordinates);
        attack.To.ShouldBe(targetPosition.Coordinates);
        attack.Weapon.ShouldBe(weapon);
        attack.AttackerTint.ShouldBe(player.Tint);
        attack.LineOffset.ShouldBe(5);
    }
    
    [Fact]
    public void WeaponAttackIndicators_ShouldAccumulate_WhenMultipleWeaponAttackDeclarationCommandsReceived()
    {
        // Arrange
        var playerId = Guid.NewGuid();
        var activePlayer = new Player(playerId, "Player1", PlayerControlType.Human);
        var targetPlayerId = Guid.NewGuid();
        var targetPlayer = new Player(targetPlayerId, "Player2", PlayerControlType.Human);
        
        var mechData = MechFactoryTests.CreateDummyMechData();
        mechData.Id = Guid.NewGuid();
        
        // Create a game with the players
        var game = CreateClientGame();
        game.JoinGameWithUnits(activePlayer, [],[]);
        game.JoinGameWithUnits(targetPlayer, [],[]);
        game.SetBattleMap(BattleMapFactory.GenerateMap(3, 3, new SingleTerrainGenerator(3, 3, new ClearTerrain())));
        _sut.Game = game;
        
        // Create a second attacker for the same player
        var mechData2 = MechFactoryTests.CreateDummyMechData();
        mechData2.Id = Guid.NewGuid();
        // Add units to the game via commands
        game.HandleCommand(new JoinGameCommand
        {
            PlayerName = "Player1",
            Units = [mechData,mechData2],
            Tint = "#ffffff",
            GameOriginId = Guid.NewGuid(),
            PlayerId = playerId,
            PilotAssignments = []
        });
        
        // Create a target unit
        var targetMechData = MechFactoryTests.CreateDummyMechData();
        targetMechData.Id = Guid.NewGuid();
        game.HandleCommand(new JoinGameCommand
        {
            PlayerName = "Player2",
            Units = [targetMechData],
            Tint = "#FF0000",
            GameOriginId = Guid.NewGuid(),
            PlayerId = targetPlayerId,
            PilotAssignments = []
        });
        
        // Set player statuses
        game.HandleCommand(new UpdatePlayerStatusCommand
        {
            PlayerStatus = PlayerStatus.Ready,
            GameOriginId = Guid.NewGuid(),
            PlayerId = playerId
        });
        game.HandleCommand(new UpdatePlayerStatusCommand
        {
            PlayerStatus = PlayerStatus.Ready,
            GameOriginId = Guid.NewGuid(),
            PlayerId = targetPlayerId
        });
        
        // Deploy units to positions
        var attacker1Position = new HexPosition(new HexCoordinates(0, 0), HexDirection.Top);
        var attacker2Position = new HexPosition(new HexCoordinates(0, 1), HexDirection.Top);
        var targetPosition = new HexPosition(new HexCoordinates(1, 0), HexDirection.Top);
        
        // Get the units from the game
        var attackers = _sut.Units.Where(u => u.Owner!.Id == playerId).ToList();
        var attacker1 = attackers[0];
        attacker1.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        var attacker2 = attackers[1];
        attacker2.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        var target = _sut.Units.First(u => u.Owner!.Id == targetPlayerId);
        
        // Deploy the units
        attacker1.Deploy(attacker1Position, null);
        attacker2.Deploy(attacker2Position, null);
        target.Deploy(targetPosition, null);
        
        // Get weapons from the attackers
        var weapon1 = attacker1.Parts.Values.SelectMany(p => p.GetComponents<Weapon>()).First();
        var weapon2 = attacker2.Parts.Values.SelectMany(p => p.GetComponents<Weapon>()).First();
        
        // Create weapon target data
        var weaponTargetData1 = new WeaponTargetData
        {
            TargetId = target.Id,
            Weapon = new ComponentData
            {
                Name = weapon1.Name,
                Type = weapon1.ComponentType,
                Assignments = [new LocationSlotAssignment(weapon1.MountedOn[0].Location, weapon1.MountedAtFirstLocationSlots.First(), weapon1.MountedAtFirstLocationSlots.Length)]
            },
            IsPrimaryTarget = true
        };
        
        var weaponTargetData2 = new WeaponTargetData
        {
            TargetId = target.Id,
            Weapon = new ComponentData
            {
                Name = weapon2.Name,
                Type = weapon2.ComponentType,
                Assignments = [new LocationSlotAssignment(weapon2.MountedOn[0].Location, weapon2.MountedAtFirstLocationSlots.First(), weapon2.MountedAtFirstLocationSlots.Length)]
            },
            IsPrimaryTarget = true
        };
        
        // Create the weapon attack declaration commands
        var weaponAttackCommand1 = new WeaponAttackDeclarationCommand
        {
            PlayerId = playerId,
            UnitId = attacker1.Id,
            WeaponTargets = [weaponTargetData1],
            GameOriginId = Guid.NewGuid()
        };
        
        var weaponAttackCommand2 = new WeaponAttackDeclarationCommand
        {
            PlayerId = playerId,
            UnitId = attacker2.Id,
            WeaponTargets = [weaponTargetData2],
            GameOriginId = Guid.NewGuid()
        };
        
        // Act
        game.HandleCommand(weaponAttackCommand1);
        game.HandleCommand(weaponAttackCommand2);
        
        // Assert
        _sut.WeaponAttackIndicators.ShouldNotBeNull();
        _sut.WeaponAttackIndicators.Count.ShouldBe(2);
        
        var attack1 = _sut.WeaponAttackIndicators[0];
        attack1.From.ShouldBe(attacker1Position.Coordinates);
        attack1.To.ShouldBe(targetPosition.Coordinates);
        attack1.Weapon.ShouldBe(weapon1);
        attack1.AttackerTint.ShouldBe(activePlayer.Tint);
        attack1.LineOffset.ShouldBe(5);
        
        var attack2 = _sut.WeaponAttackIndicators[1];
        attack2.From.ShouldBe(attacker2Position.Coordinates);
        attack2.To.ShouldBe(targetPosition.Coordinates);
        attack2.Weapon.ShouldBe(weapon2);
        attack2.AttackerTint.ShouldBe(activePlayer.Tint);
        attack2.LineOffset.ShouldBe(5);
    }
    
    [Fact]
    public void WeaponAttackIndicators_ShouldRemoveSpecificAttack_WhenWeaponAttackResolutionCommandReceived()
    {
        // Arrange
        var playerId = Guid.NewGuid();
        var player = new Player(playerId, "Player1", PlayerControlType.Human);
        var targetPlayerId = Guid.NewGuid();
        var targetPlayer = new Player(targetPlayerId, "Player2", PlayerControlType.Human);
        
        var mechData = MechFactoryTests.CreateDummyMechData();
        mechData.Id = Guid.NewGuid();
        
        // Create a game with the players
        var game = CreateClientGame();
        game.JoinGameWithUnits(player, [mechData],[]);
        game.JoinGameWithUnits(targetPlayer, [],[]);
        game.SetBattleMap(BattleMapFactory.GenerateMap(3, 3, new SingleTerrainGenerator(3, 3, new ClearTerrain())));
        _sut.Game = game;
        
        // Add units to the game via commands
        game.HandleCommand(new JoinGameCommand
        {
            PlayerName = "Player1",
            Units = [mechData],
            Tint = "#ffffff",
            GameOriginId = Guid.NewGuid(),
            PlayerId = playerId,
            PilotAssignments = []
        });
        
        // Create a target unit
        var targetMechData = MechFactoryTests.CreateDummyMechData();
        targetMechData.Id = Guid.NewGuid();
        game.HandleCommand(new JoinGameCommand
        {
            PlayerName = "Player2",
            Units = [targetMechData],
            Tint = "#FF0000",
            GameOriginId = Guid.NewGuid(),
            PlayerId = targetPlayerId,
            PilotAssignments = []
        });
        game.HandleCommand(new UpdatePlayerStatusCommand
        {
            PlayerStatus = PlayerStatus.Ready,
            GameOriginId = Guid.NewGuid(),
            PlayerId = playerId
        });
        game.HandleCommand(new UpdatePlayerStatusCommand
        {
            PlayerStatus = PlayerStatus.Ready,
            GameOriginId = Guid.NewGuid(),
            PlayerId = targetPlayerId
        });
        
        // Deploy units to positions
        var attackerPosition = new HexPosition(new HexCoordinates(0, 0), HexDirection.Top);
        var targetPosition = new HexPosition(new HexCoordinates(1, 0), HexDirection.Top);
        
        // Get the units from the game
        var attacker = _sut.Units.First(u => u.Owner!.Id == playerId);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        attacker.Parts[PartLocation.RightTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        var target = _sut.Units.First(u => u.Owner!.Id == targetPlayerId);
        
        // Deploy the units
        attacker.Deploy(attackerPosition, null);
        target.Deploy(targetPosition, null);
        
        // Get two weapons from the attacker
        var weapons = attacker.Parts.Values.SelectMany(p => p.GetComponents<Weapon>()).Take(2).ToList();
        var weapon1 = weapons[0];
        var weapon2 = weapons.Count > 1 ? weapons[1] : weapons[0]; // Fallback in case there's only one weapon
        
        // Create weapon target data for two weapons
        var weaponTargetData1 = new WeaponTargetData
        {
            TargetId = target.Id,
            Weapon = new ComponentData
            {
                Name = weapon1.Name,
                Type = weapon1.ComponentType,
                Assignments = [new LocationSlotAssignment(weapon1.MountedOn[0].Location, weapon1.MountedAtFirstLocationSlots.First(), weapon1.MountedAtFirstLocationSlots.Length)]
            },
            IsPrimaryTarget = true
        };
        
        var weaponTargetData2 = new WeaponTargetData
        {
            TargetId = target.Id,
            Weapon = new ComponentData
            {
                Name = weapon2.Name,
                Type = weapon2.ComponentType,
                Assignments = [new LocationSlotAssignment(weapon2.MountedOn[0].Location, weapon2.MountedAtFirstLocationSlots.First(), weapon2.MountedAtFirstLocationSlots.Length)]
            },
            IsPrimaryTarget = true
        };
        
        // Create and handle the weapon attack declaration command with two weapons
        var weaponAttackCommand = new WeaponAttackDeclarationCommand
        {
            PlayerId = playerId,
            UnitId = attacker.Id,
            WeaponTargets = [weaponTargetData1, weaponTargetData2],
            GameOriginId = Guid.NewGuid()
        };

        // Malformed assignment data should be ignored by the presentation layer.
        game.HandleCommand(weaponAttackCommand with
        {
            WeaponTargets = [weaponTargetData1 with
            {
                Weapon = weaponTargetData1.Weapon with { Assignments = [] }
            }]
        });
        _sut.WeaponAttackIndicators.ShouldBeEmpty();
        
        game.HandleCommand(weaponAttackCommand);
        
        // Verify both attacks are present
        _sut.WeaponAttackIndicators.ShouldNotBeNull();
        _sut.WeaponAttackIndicators.Count.ShouldBe(2);
        
        // Create a resolution command for the first weapon
        var resolutionCommand = new WeaponAttackResolutionCommand
        {
            ResolutionId = Guid.NewGuid(),
            PlayerId = playerId,
            AttackerId = attacker.Id,
            TargetId = target.Id,
            WeaponData = weaponTargetData1.Weapon,
            ResolutionData = new AttackResolutionData(
                ToHitNumber: 7,
                AttackDirection: HitDirection.Front,
                AttackRoll: [new DiceResult(6)],
                IsHit: true,
                ExternalHeat: 0),
            GameOriginId = Guid.NewGuid()
        };

        // A malformed resolution must not abort processing or remove an unrelated attack.
        game.HandleCommand(resolutionCommand with
        {
            WeaponData = resolutionCommand.WeaponData with { Assignments = [] }
        });
        _sut.WeaponAttackIndicators.Count.ShouldBe(2);
        
        // Act
        game.HandleCommand(resolutionCommand);
        
        // Assert
        _sut.WeaponAttackIndicators.Count.ShouldBe(1); // Only one attack should remain
        
        // The remaining attack should be for weapon2
        var remainingAttack = _sut.WeaponAttackIndicators.First();
        remainingAttack.Weapon.ShouldBe(weapon2);
        remainingAttack.TargetId.ShouldBe(target.Id);
    }
    
    [Fact]
    public void UpdateGamePhase_ShouldTransitionToEndState_WhenPhaseIsEnd()
    {
        // Arrange
        var playerId = Guid.NewGuid();
        var player = new Player(playerId, "Player1", PlayerControlType.Human);
        var clientGame = CreateClientGame();
        clientGame.JoinGameWithUnits(player, [],[]);
        clientGame.SetBattleMap(BattleMapFactory.GenerateMap(2, 2, new SingleTerrainGenerator(2, 2, new ClearTerrain())));
        _sut.Game = clientGame;

        _localizationService.GetString("EndPhase_ActionLabel").Returns("End your turn");
        clientGame.HandleCommand(new JoinGameCommand
        {
            PlayerName = player.Name,
            Units = [],
            Tint = "#FF0000",
            GameOriginId = Guid.NewGuid(),
            PlayerId = playerId,
            PilotAssignments = []
        });

        // Act
        clientGame.HandleCommand(new ChangePhaseCommand
        {
            GameOriginId = Guid.NewGuid(),
            Phase = PhaseNames.End
        });
        // Set the player as an active player
        clientGame.HandleCommand(new ChangeActivePlayerCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = playerId,
            UnitsToPlay = 1
        });

        // Assert
        _sut.CurrentState.ShouldBeOfType<EndState>();
        _sut.ActionInfoLabel.ShouldBe("End your turn");
    }

    [Fact]
    public void UpdateGamePhase_WhenPhysicalAttackWithUnitsToPlay_UsesPhysicalAttackState()
    {
        // Arrange
        _localizationService.GetString("Action_SelectUnitToAttack").Returns("Select unit to attack");
        var player = JoinPlayerWithUnit("Player1", "#FF0000");

        // Act
        SetPhase(PhaseNames.PhysicalAttack);
        SetActivePlayerWithUnits(player.Id, 1);

        // Assert
        _sut.CurrentState.ShouldBeOfType<PhysicalAttackState>();
        _sut.ActionInfoLabel.ShouldBe("Select unit to attack");
    }

    [Fact]
    public void UpdateGamePhase_WhenPhysicalAttackHasNoUnitsToPlay_UsesIdleState()
    {
        // Arrange
        var player = JoinPlayerWithUnit("Player1", "#FF0000");

        // Act
        SetPhase(PhaseNames.PhysicalAttack);
        SetActivePlayerWithUnits(player.Id, 0);

        // Assert
        _sut.CurrentState.ShouldBeOfType<IdleState>();
        _sut.ActionInfoLabel.ShouldBe("Wait");
    }

    [Fact]
    public void UpdateGamePhase_WhenPhysicalAttackResolution_UsesIdleState()
    {
        // Arrange
        var player = JoinPlayerWithUnit("Player1", "#FF0000");

        // Act
        SetPhase(PhaseNames.PhysicalAttackResolution);
        SetActivePlayerWithUnits(player.Id, 1);

        // Assert
        _sut.CurrentState.ShouldBeOfType<IdleState>();
    }

    [Fact]
    public void PhysicalAttackResolutionCommand_AddsALocalizedLogEntry()
    {
        // Arrange
        var attacker = JoinPlayerWithUnit("Attacker", "#FF0000");
        var defender = JoinPlayerWithUnit("Defender", "#00FF00");
        var attackerUnit = _game.Players.Single(player => player.Id == attacker.Id).Units.Single();
        var targetUnit = _game.Players.Single(player => player.Id == defender.Id).Units.Single();

        _localizationService.GetString("PhysicalAttackType_Punch").Returns("Punch");
        _localizationService.GetString("MechPart_LeftArm").Returns("Left Arm");
        _localizationService.GetString("Command_WeaponAttackResolution_Miss")
            .Returns("{0}'s {1} misses {3}'s {4} with {2} (ToHit {5}, rolled {6})");

        var command = new PhysicalAttackResolutionCommand
        {
            ResolutionId = Guid.NewGuid(),
            GameOriginId = Guid.NewGuid(),
            PlayerId = attacker.Id,
            AttackerId = attackerUnit.Id,
            TargetId = targetUnit.Id,
            ResolutionData = new PhysicalAttackResolutionData(
                PhysicalAttackType.Punch,
                PartLocation.LeftArm,
                2,
                new AttackResolutionData(
                    ToHitNumber: 7,
                    AttackRoll: [new DiceResult(1), new DiceResult(2)],
                    IsHit: false,
                    AttackDirection: HitDirection.Front,
                    ExternalHeat: 0),
                [])
        };

        // Act
        _game.HandleCommand(command);

        // Assert
        var entry = _sut.CommandLog.Last();
        entry.ShouldBe(command.Render(_localizationService, _game));
        entry.ShouldContain("Punch (Left Arm)");
    }

    [Fact]
    public void PhysicalAttackDeclaration_AddsAnIndicatorWithTheDeclaredAttack()
    {
        // Arrange
        var (attacker, target) = DeployPhysicalAttackers();

        // Act
        DeclarePhysicalAttack(attacker, target, PhysicalAttackType.Punch,
            [PartLocation.LeftArm, PartLocation.RightArm]);

        // Assert
        var indicator = _sut.PhysicalAttackIndicators.ShouldHaveSingleItem();
        indicator.AttackerId.ShouldBe(attacker.Id);
        indicator.TargetId.ShouldBe(target.Id);
        indicator.AttackType.ShouldBe(PhysicalAttackType.Punch);
        indicator.From.ShouldBe(new HexCoordinates(0, 0));
        indicator.To.ShouldBe(new HexCoordinates(1, 0));
        indicator.AttackerTint.ShouldBe("#FF0000");
        indicator.PendingLimbs.ShouldBe([PartLocation.LeftArm, PartLocation.RightArm]);
    }

    [Fact]
    public void PhysicalAttackDeclaration_WithoutADeclaration_AddsNoIndicator()
    {
        // Arrange
        var (attacker, _) = DeployPhysicalAttackers();

        // Act - a null declaration is how a unit says it attacks nothing this turn
        _game.HandleCommand(new PhysicalAttackCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = attacker.Owner!.Id,
            UnitId = attacker.Id,
            Declaration = null
        });

        // Assert
        _sut.PhysicalAttackIndicators.ShouldBeNull();
    }

    [Fact]
    public void PhysicalAttackDeclaration_TwiceForTheSameAttacker_KeepsOneIndicator()
    {
        // Arrange
        var (attacker, target) = DeployPhysicalAttackers();
        DeclarePhysicalAttack(attacker, target, PhysicalAttackType.Punch, [PartLocation.LeftArm]);

        // Act
        DeclarePhysicalAttack(attacker, target, PhysicalAttackType.Kick, [PartLocation.LeftLeg]);

        // Assert
        var indicator = _sut.PhysicalAttackIndicators.ShouldHaveSingleItem();
        indicator.AttackType.ShouldBe(PhysicalAttackType.Kick);
        indicator.PendingLimbs.ShouldBe([PartLocation.LeftLeg]);
    }

    [Fact]
    public void PhysicalAttackResolution_WhileALimbIsStillPending_KeepsTheIndicator()
    {
        // Arrange
        var (attacker, target) = DeployPhysicalAttackers();
        DeclarePhysicalAttack(attacker, target, PhysicalAttackType.Punch,
            [PartLocation.LeftArm, PartLocation.RightArm]);

        // Act - the first arm of a two-arm punch
        ResolvePhysicalAttack(attacker, target, PhysicalAttackType.Punch, PartLocation.LeftArm);

        // Assert
        var indicator = _sut.PhysicalAttackIndicators.ShouldHaveSingleItem();
        indicator.PendingLimbs.ShouldBe([PartLocation.RightArm]);
    }

    [Fact]
    public void PhysicalAttackResolution_OfTheLastLimb_RemovesTheIndicator()
    {
        // Arrange
        var (attacker, target) = DeployPhysicalAttackers();
        DeclarePhysicalAttack(attacker, target, PhysicalAttackType.Punch,
            [PartLocation.LeftArm, PartLocation.RightArm]);
        ResolvePhysicalAttack(attacker, target, PhysicalAttackType.Punch, PartLocation.LeftArm);

        // Act
        ResolvePhysicalAttack(attacker, target, PhysicalAttackType.Punch, PartLocation.RightArm);

        // Assert
        _sut.PhysicalAttackIndicators.ShouldBeEmpty();
    }

    [Fact]
    public void PhysicalAttackResolution_OfAPairedArmPush_RemovesTheIndicatorInOneGo()
    {
        // Arrange - a Push resolves as one attack for the whole declaration
        var (attacker, target) = DeployPhysicalAttackers();
        DeclarePhysicalAttack(attacker, target, PhysicalAttackType.Push,
            [PartLocation.LeftArm, PartLocation.RightArm]);

        // Act
        ResolvePhysicalAttack(attacker, target, PhysicalAttackType.Push, PartLocation.LeftArm);

        // Assert
        _sut.PhysicalAttackIndicators.ShouldBeEmpty();
    }

    [Fact]
    public void PhysicalAttackResolution_OfACharge_RemovesTheIndicatorInOneGo()
    {
        // Arrange - a charge resolves once for the whole declaration and has no limb
        var (attacker, target) = DeployPhysicalAttackers();
        SendChargeMove(attacker, target);
        _sut.PhysicalAttackIndicators.ShouldHaveSingleItem();

        // Act
        ResolvePhysicalAttack(attacker, target, PhysicalAttackType.Charge, PartLocation.LeftArm);

        // Assert
        _sut.PhysicalAttackIndicators.ShouldBeEmpty();
    }

    [Fact]
    public void PhysicalAttackResolution_OfAChargeAgainstAReplacementTarget_RemovesTheDeclaredBadge()
    {
        // Arrange - the badge tracks the target the charge was declared against, while the
        // resolution names the unit that replaced it in the target hex
        var (attacker, target) = DeployPhysicalAttackers();
        var replacementPlayer = JoinPlayerWithUnit("Replacement", "#0000FF");
        var replacement = _sut.Units.First(unit => unit.Owner!.Id == replacementPlayer.Id);
        replacement.Deploy(new HexPosition(new HexCoordinates(2, 0), HexDirection.Top), null);
        SendChargeMove(attacker, target);
        _sut.PhysicalAttackIndicators.ShouldHaveSingleItem().TargetId.ShouldBe(target.Id);

        // Act
        ResolvePhysicalCharge(attacker, replacement, target.Id);

        // Assert
        _sut.PhysicalAttackIndicators.ShouldBeEmpty();
    }

    [Fact]
    public void PhysicalAttackResolution_OfADfaAgainstAReplacementTarget_RemovesTheDeclaredBadge()
    {
        // Arrange - the badge tracks the target the DFA was declared against, while the
        // resolution names the unit that replaced it in the target hex
        var (attacker, target) = DeployPhysicalAttackers();
        var replacementPlayer = JoinPlayerWithUnit("Replacement", "#0000FF");
        var replacement = _sut.Units.First(unit => unit.Owner!.Id == replacementPlayer.Id);
        replacement.Deploy(new HexPosition(new HexCoordinates(2, 0), HexDirection.Top), null);
        SendDfaMove(attacker, target);
        _sut.PhysicalAttackIndicators.ShouldHaveSingleItem().TargetId.ShouldBe(target.Id);

        // Act
        ResolvePhysicalDfa(attacker, replacement, target.Id);

        // Assert
        _sut.PhysicalAttackIndicators.ShouldBeEmpty();
    }

    [Fact]
    public void PhysicalAttackResolution_OfAMiss_RemovesTheIndicator()
    {
        // Arrange
        var (attacker, target) = DeployPhysicalAttackers();
        DeclarePhysicalAttack(attacker, target, PhysicalAttackType.Kick, [PartLocation.LeftLeg]);

        // Act
        ResolvePhysicalAttack(attacker, target, PhysicalAttackType.Kick, PartLocation.LeftLeg, isHit: false);

        // Assert
        _sut.PhysicalAttackIndicators.ShouldBeEmpty();
    }

    [Fact]
    public void PhysicalAttackResolution_OfAnAlreadyResolvedLimb_ChangesNothing()
    {
        // Arrange
        var (attacker, target) = DeployPhysicalAttackers();
        DeclarePhysicalAttack(attacker, target, PhysicalAttackType.Punch,
            [PartLocation.LeftArm, PartLocation.RightArm]);
        ResolvePhysicalAttack(attacker, target, PhysicalAttackType.Punch, PartLocation.LeftArm);
        var propertiesChanged = 0;
        _sut.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(BattleMapViewModel.PhysicalAttackIndicators)) propertiesChanged++;
        };

        // Act - the same resolution delivered twice
        ResolvePhysicalAttack(attacker, target, PhysicalAttackType.Punch, PartLocation.LeftArm);

        // Assert
        _sut.PhysicalAttackIndicators.ShouldHaveSingleItem().PendingLimbs.ShouldBe([PartLocation.RightArm]);
        propertiesChanged.ShouldBe(0);
    }

    [Fact]
    public void PhysicalAttackResolution_ForAnotherTarget_LeavesTheIndicatorsAlone()
    {
        // Arrange
        var (attacker, target) = DeployPhysicalAttackers();
        var (otherAttacker, otherTarget) = DeployPhysicalAttackers();
        DeclarePhysicalAttack(attacker, target, PhysicalAttackType.Punch, [PartLocation.LeftArm]);
        DeclarePhysicalAttack(otherAttacker, otherTarget, PhysicalAttackType.Kick, [PartLocation.LeftLeg]);

        // Act - a resolution the declared attack does not match
        ResolvePhysicalAttack(otherAttacker, target, PhysicalAttackType.Kick, PartLocation.LeftLeg);

        // Assert
        _sut.PhysicalAttackIndicators!.Count.ShouldBe(2);
    }

    [Fact]
    public void PhysicalAttackIndicators_SurvivePhasesUntilThePhysicalAttackResolutionEnds()
    {
        // Arrange
        var (attacker, target) = DeployPhysicalAttackers();
        SetPhase(PhaseNames.Movement);
        DeclarePhysicalAttack(attacker, target, PhysicalAttackType.Punch, [PartLocation.LeftArm]);

        // Act and assert - a declaration made before the physical phases (a charge or a death from
        // above is declared while moving) is not dropped by the phases in between
        SetPhase(PhaseNames.Initiative);
        _sut.PhysicalAttackIndicators.ShouldHaveSingleItem();

        SetPhase(PhaseNames.WeaponsAttack);
        _sut.PhysicalAttackIndicators.ShouldHaveSingleItem();

        SetPhase(PhaseNames.PhysicalAttack);
        SetPhase(PhaseNames.PhysicalAttackResolution);
        _sut.PhysicalAttackIndicators.ShouldHaveSingleItem();

        // Act - the phase the declarations are resolved in is over
        SetPhase(PhaseNames.Heat);

        // Assert
        _sut.PhysicalAttackIndicators.ShouldBeEmpty();
    }

    [Fact]
    public void PhysicalAttackDeclaration_ForAnUndeployedTarget_AddsNoIndicator()
    {
        // Arrange
        var (attacker, target) = DeployPhysicalAttackers();
        target.RemoveFromBoard();

        // Act
        DeclarePhysicalAttack(attacker, target, PhysicalAttackType.Punch, [PartLocation.LeftArm]);

        // Assert
        _sut.PhysicalAttackIndicators.ShouldBeNull();
    }

    [Fact]
    public void MoveWithAChargeDeclaration_AddsAnIndicatorBetweenTheApproachHexAndTheTarget()
    {
        // Arrange
        var (attacker, target) = DeployPhysicalAttackers();
        var approachHex = attacker.Position!.Coordinates;

        // Act - the charge waits in front of the target until it resolves
        SendChargeMove(attacker, target);

        // Assert
        var indicator = _sut.PhysicalAttackIndicators.ShouldHaveSingleItem();
        indicator.AttackType.ShouldBe(PhysicalAttackType.Charge);
        indicator.AttackerId.ShouldBe(attacker.Id);
        indicator.TargetId.ShouldBe(target.Id);
        indicator.From.ShouldBe(approachHex);
        indicator.To.ShouldBe(target.Position!.Coordinates);
        attacker.Position.Coordinates.ShouldBe(approachHex,
            "the attacker does not enter the target hex until the attack resolves");
    }

    [Fact]
    public void ChargeIndicator_SurvivesTheWeaponsPhases()
    {
        // Arrange
        var (attacker, target) = DeployPhysicalAttackers();
        SendChargeMove(attacker, target);

        // Act & Assert
        SetPhase(PhaseNames.WeaponsAttack);
        _sut.PhysicalAttackIndicators.ShouldHaveSingleItem();

        SetPhase(PhaseNames.WeaponAttackResolution);
        _sut.PhysicalAttackIndicators.ShouldHaveSingleItem();
    }

    [Fact]
    public void ChargeIndicator_IsRemovedWhenTheAttackerIsDestroyed()
    {
        // Arrange
        var (attacker, target) = DeployPhysicalAttackers();
        SendChargeMove(attacker, target);
        _sut.PhysicalAttackIndicators.ShouldHaveSingleItem();

        // Act - the destruction clears the declaration without a resolution
        attacker.Parts[PartLocation.Head].BlowOff().ShouldBeTrue();
        attacker.UpdateDestroyedStatus();
        attacker.IsDestroyed.ShouldBeTrue();
        SetPhase(PhaseNames.WeaponsAttack);

        // Assert
        _sut.PhysicalAttackIndicators.ShouldBeEmpty();
    }

    [Fact]
    public void ChargeIndicator_IsClearedWhenThePhysicalAttackResolutionEnds()
    {
        // Arrange
        var (attacker, target) = DeployPhysicalAttackers();
        SendChargeMove(attacker, target);
        SetPhase(PhaseNames.WeaponsAttack);
        SetPhase(PhaseNames.PhysicalAttack);
        SetPhase(PhaseNames.PhysicalAttackResolution);
        _sut.PhysicalAttackIndicators.ShouldHaveSingleItem();

        // Act
        SetPhase(PhaseNames.Heat);

        // Assert
        _sut.PhysicalAttackIndicators.ShouldBeEmpty();
    }

    private void SendChargeMove(IUnit attacker, IUnit target)
        => _game.HandleCommand(new MoveUnitCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = attacker.Owner!.Id,
            UnitId = attacker.Id,
            MovementType = MovementType.Walk,
            IsCompleted = true,
            MovementPath =
            [
                new PathSegment(
                    new HexPosition(attacker.Position!.Coordinates, HexDirection.Top),
                    new HexPosition(target.Position!.Coordinates, HexDirection.Top),
                    [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }]).ToData()
            ],
            Declaration = new PhysicalAttackDeclarationData
            {
                AttackType = PhysicalAttackType.Charge,
                AttackerLimbs = [],
                TargetId = target.Id,
                HexesMoved = 1
            }
        });

    private (IUnit Attacker, IUnit Target) DeployPhysicalAttackers()
    {
        var attackerPlayer = JoinPlayerWithUnit("Attacker", "#FF0000");
        var targetPlayer = JoinPlayerWithUnit("Defender", "#00FF00");
        var attacker = _sut.Units.First(unit => unit.Owner!.Id == attackerPlayer.Id);
        var target = _sut.Units.First(unit => unit.Owner!.Id == targetPlayer.Id);
        attacker.Deploy(new HexPosition(new HexCoordinates(0, 0), HexDirection.Top), null);
        target.Deploy(new HexPosition(new HexCoordinates(1, 0), HexDirection.Top), null);
        return (attacker, target);
    }

    private void DeclarePhysicalAttack(IUnit attacker, IUnit target, PhysicalAttackType attackType,
        IReadOnlyList<PartLocation> limbs)
        => _game.HandleCommand(new PhysicalAttackCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = attacker.Owner!.Id,
            UnitId = attacker.Id,
            Declaration = new PhysicalAttackDeclarationData
            {
                AttackType = attackType,
                AttackerLimbs = limbs,
                TargetId = target.Id
            }
        });

    private void ResolvePhysicalAttack(IUnit attacker, IUnit target, PhysicalAttackType attackType,
        PartLocation limb, bool isHit = true)
        => _game.HandleCommand(new PhysicalAttackResolutionCommand
        {
            ResolutionId = Guid.NewGuid(),
            GameOriginId = Guid.NewGuid(),
            PlayerId = attacker.Owner!.Id,
            AttackerId = attacker.Id,
            TargetId = target.Id,
            ResolutionData = new PhysicalAttackResolutionData(
                attackType,
                limb,
                2,
                new AttackResolutionData(
                    ToHitNumber: 7,
                    AttackRoll: [new DiceResult(1), new DiceResult(6)],
                    IsHit: isHit,
                    AttackDirection: HitDirection.Front,
                    ExternalHeat: 0),
                [])
        });

    private void ResolvePhysicalCharge(IUnit attacker, IUnit resolvedTarget, Guid declaredTargetId)
        => _game.HandleCommand(new PhysicalAttackResolutionCommand
        {
            ResolutionId = Guid.NewGuid(),
            GameOriginId = Guid.NewGuid(),
            PlayerId = attacker.Owner!.Id,
            AttackerId = attacker.Id,
            TargetId = resolvedTarget.Id,
            ResolutionData = new PhysicalAttackResolutionData(
                PhysicalAttackType.Charge,
                null,
                10,
                new AttackResolutionData(
                    ToHitNumber: 7,
                    AttackRoll: [new DiceResult(3), new DiceResult(4)],
                    IsHit: true,
                    AttackDirection: HitDirection.Front,
                    ExternalHeat: 0),
                [],
                new ChargeResolutionData(
                    ChargeOutcome.Hit,
                    HexesMoved: 1,
                    IsReplacementTarget: declaredTargetId != resolvedTarget.Id,
                    OriginalTargetId: declaredTargetId))
        });

    private void SendDfaMove(IUnit attacker, IUnit target)
        => _game.HandleCommand(new MoveUnitCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = attacker.Owner!.Id,
            UnitId = attacker.Id,
            MovementType = MovementType.Jump,
            IsCompleted = true,
            MovementPath =
            [
                new PathSegment(
                    new HexPosition(attacker.Position!.Coordinates, HexDirection.Top),
                    new HexPosition(target.Position!.Coordinates, HexDirection.Top),
                    [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }]).ToData()
            ],
            Declaration = new PhysicalAttackDeclarationData
            {
                AttackType = PhysicalAttackType.DFA,
                AttackerLimbs = [],
                TargetId = target.Id
            }
        });

    private void ResolvePhysicalDfa(IUnit attacker, IUnit resolvedTarget, Guid declaredTargetId)
        => _game.HandleCommand(new PhysicalAttackResolutionCommand
        {
            ResolutionId = Guid.NewGuid(),
            GameOriginId = Guid.NewGuid(),
            PlayerId = attacker.Owner!.Id,
            AttackerId = attacker.Id,
            TargetId = resolvedTarget.Id,
            ResolutionData = new PhysicalAttackResolutionData(
                PhysicalAttackType.DFA,
                null,
                10,
                new AttackResolutionData(
                    ToHitNumber: 7,
                    AttackRoll: [new DiceResult(3), new DiceResult(4)],
                    IsHit: true,
                    AttackDirection: HitDirection.Rear,
                    ExternalHeat: 0),
                [],
                Dfa: new DfaResolutionData(
                    DfaOutcome.Hit,
                    OriginalTargetId: declaredTargetId,
                    IsReplacementTarget: declaredTargetId != resolvedTarget.Id))
        });

    [Fact]
    public void KickPilotingSkillRollCommand_AddsALocalizedLogEntry()
    {
        // Arrange
        var player = JoinPlayerWithUnit("Player1", "#FF0000");
        var unit = _game.Players.Single(p => p.Id == player.Id).Units.Single();

        _localizationService.GetString("Command_MechFalling_PsrIntro").Returns("{0} makes a piloting skill roll");
        _localizationService.GetString("Command_PilotingSkillRoll_Success").Returns("{0} succeeded");
        _localizationService.GetString("Command_PilotingSkillRoll_BasePilotingSkill")
            .Returns("Base piloting skill: {0}");
        _localizationService.GetString("Command_PilotingSkillRoll_TotalTargetNumber")
            .Returns("Modified piloting skill: {0}");
        _localizationService.GetString("Command_RollResult").Returns("Roll result: {0}");
        _localizationService.GetString("PilotingSkillRollType_KickHit").Returns("Kick hit");

        var command = new MechFallCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = unit.Id,
            DamageData = null,
            FallPilotingSkillRoll = new PilotingSkillRollData
            {
                RollContext = new KickHitRollContext(),
                DiceResults = [3, 4],
                IsSuccessful = true,
                PsrBreakdown = new PsrBreakdown
                {
                    BasePilotingSkill = 5,
                    Modifiers = []
                }
            }
        };

        // Act
        _game.HandleCommand(command);

        // Assert
        var entry = _sut.CommandLog.Last();
        entry.ShouldBe(command.Render(_localizationService, _game));
        entry.ShouldContain("Kick hit");
    }

    [Fact]
    public void UpdateGamePhase_ShouldPersistWeaponAttackIndicatorsBetweenWeaponsAttackAndResolutionPhases_AndClearOnEndPhase()
    {
        // Arrange
        var playerId = Guid.NewGuid();
        var player = new Player(playerId, "Player1", PlayerControlType.Human);
        var targetPlayerId = Guid.NewGuid();
        var targetPlayer = new Player(targetPlayerId, "Player2", PlayerControlType.Human);

        var mechData = MechFactoryTests.CreateDummyMechData();
        mechData.Id = Guid.NewGuid();

        // Create a game with the players
        var game = CreateClientGame();
        game.JoinGameWithUnits(player, [],[]);
        game.JoinGameWithUnits(targetPlayer, [],[]);
        game.SetBattleMap(BattleMapFactory.GenerateMap(3, 3, new SingleTerrainGenerator(3, 3, new ClearTerrain())));
        _sut.Game = game;

        // Add units to the game via commands
        game.HandleCommand(new JoinGameCommand
        {
            PlayerName = "Player1",
            Units = [mechData],
            Tint = "#ffffff",
            GameOriginId = Guid.NewGuid(),
            PlayerId = playerId,
            PilotAssignments = []
        });

        var targetMechData = MechFactoryTests.CreateDummyMechData();
        targetMechData.Id = Guid.NewGuid();
        game.HandleCommand(new JoinGameCommand
        {
            PlayerName = "Player2",
            Units = [targetMechData],
            Tint = "#FF0000",
            GameOriginId = Guid.NewGuid(),
            PlayerId = targetPlayerId,
            PilotAssignments = []
        });

        game.HandleCommand(new UpdatePlayerStatusCommand
        {
            PlayerStatus = PlayerStatus.Ready,
            GameOriginId = Guid.NewGuid(),
            PlayerId = playerId
        });
        game.HandleCommand(new UpdatePlayerStatusCommand
        {
            PlayerStatus = PlayerStatus.Ready,
            GameOriginId = Guid.NewGuid(),
            PlayerId = targetPlayerId
        });

        // Deploy units to positions
        var attackerPosition = new HexPosition(new HexCoordinates(0, 0), HexDirection.Top);
        var targetPosition = new HexPosition(new HexCoordinates(1, 0), HexDirection.Top);

        var attacker = _sut.Units.First(u => u.Owner!.Id == playerId);
        var target = _sut.Units.First(u => u.Owner!.Id == targetPlayerId);

        attacker.Deploy(attackerPosition, null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        target.Deploy(targetPosition, null);

        // Get a weapon from the attacker
        var weapon = attacker.Parts.Values.SelectMany(p => p.GetComponents<Weapon>()).First();

        // Create weapon target data
        var weaponTargetData = new WeaponTargetData
        {
            TargetId = target.Id,
            Weapon = new ComponentData
            {
                Name = weapon.Name,
                Type = weapon.ComponentType,
                Assignments = [new LocationSlotAssignment(weapon.MountedOn[0].Location, weapon.MountedAtFirstLocationSlots.First(), weapon.MountedAtFirstLocationSlots.Length)]
            },
            IsPrimaryTarget = true
        };

        // Start in the WeaponsAttack phase and declare an attack
        game.HandleCommand(new ChangePhaseCommand
        {
            GameOriginId = Guid.NewGuid(),
            Phase = PhaseNames.WeaponsAttack
        });

        var weaponAttackCommand = new WeaponAttackDeclarationCommand
        {
            PlayerId = playerId,
            UnitId = attacker.Id,
            WeaponTargets = [weaponTargetData],
            GameOriginId = Guid.NewGuid()
        };

        game.HandleCommand(weaponAttackCommand);

        // Verify weapon attack is present
        _sut.WeaponAttackIndicators.ShouldNotBeNull();
        _sut.WeaponAttackIndicators.Count.ShouldBe(1);

        // Act - Transition to WeaponAttackResolution phase
        game.HandleCommand(new ChangePhaseCommand
        {
            GameOriginId = Guid.NewGuid(),
            Phase = PhaseNames.WeaponAttackResolution
        });

        // Assert - Weapon attacks should persist during the resolution phase
        _sut.WeaponAttackIndicators.ShouldNotBeNull();
        _sut.WeaponAttackIndicators.Count.ShouldBe(1, "Weapon attacks should persist between WeaponsAttack and WeaponAttackResolution phases");

        // Act - Transition to End phase (two-stage protocol)
        game.HandleCommand(new ChangePhaseCommand
        {
            GameOriginId = Guid.NewGuid(),
            Phase = PhaseNames.End
        });

        game.HandleCommand(new StartPhaseCommand
        {
            GameOriginId = Guid.NewGuid(),
            Phase = PhaseNames.End
        });

        // Assert - Weapon attacks should be cleared when transitioning to the End phase
        _sut.WeaponAttackIndicators.ShouldBeEmpty("Weapon attacks should be cleared when transitioning to End phase");
    }

    [Fact]
    public void IsPlayerActionButtonVisible_ShouldReturnTrue_WhenInEndPhaseWithActivePlayer()
    {
        // Arrange
        var playerId = Guid.NewGuid();
        var player = new Player(playerId, "Player1", PlayerControlType.Human);
        var clientGame = CreateClientGame();
        clientGame.JoinGameWithUnits(player, [],[]);
        clientGame.SetBattleMap(BattleMapFactory.GenerateMap(2, 2, new SingleTerrainGenerator(2, 2, new ClearTerrain())));
        _sut.Game = clientGame;

        
        // Join player
        clientGame.HandleCommand(new JoinGameCommand
        {
            PlayerName = player.Name,
            Units = [MechFactoryTests.CreateDummyMechData()],
            Tint = "#FF0000",
            GameOriginId = Guid.NewGuid(),
            PlayerId = playerId,
            PilotAssignments = [],
            IdempotencyKey = _idempotencyKey
        });
        // Set up the game state for the End phase
        clientGame.HandleCommand(new ChangePhaseCommand
        {
            GameOriginId = Guid.NewGuid(),
            Phase = PhaseNames.End
        });
        
        // Set the player as an active player
        clientGame.HandleCommand(new ChangeActivePlayerCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = playerId,
            UnitsToPlay = 0
        });

        // Assert
        _sut.IsPlayerActionButtonVisible.ShouldBeTrue();
    }

    [Fact]
    public void IsPlayerActionButtonVisible_ShouldReturnFalse_WhenNotInEndOrStartPhase()
    {
        // Arrange
        var playerId = Guid.NewGuid();
        var player = new Player(playerId, "Player1", PlayerControlType.Human);
        var clientGame = CreateClientGame();
        clientGame.JoinGameWithUnits(player, [],[]);
        clientGame.SetBattleMap(BattleMapFactory.GenerateMap(2, 2, new SingleTerrainGenerator(2, 2, new ClearTerrain())));
        _sut.Game = clientGame;

        _localizationService.GetString("EndPhase_ActionLabel").Returns("End your turn");
        clientGame.HandleCommand(new JoinGameCommand
        {
            PlayerName = player.Name,
            Units = [],
            Tint = "#FF0000",
            GameOriginId = Guid.NewGuid(),
            PlayerId = playerId,
            PilotAssignments = []
        });
        // Set up the game state for the End phase
        clientGame.HandleCommand(new ChangePhaseCommand
        {
            GameOriginId = Guid.NewGuid(),
            Phase = PhaseNames.Movement
        });
        
        // Set the player as an active player
        clientGame.HandleCommand(new ChangeActivePlayerCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = playerId,
            UnitsToPlay = 1
        });

        // Act
        _sut.HandlePlayerAction();

        // Assert
        _sut.IsPlayerActionButtonVisible.ShouldBeFalse();
    }

    [Fact]
    public void IsCancelActionButtonVisible_RequiresBothThePrimaryActionAndStateCancellation()
    {
        var state = Substitute.For<IUiState>();
        SetCurrentState(_sut, state);

        state.CanExecutePlayerAction.Returns(false);
        state.CanCancelAction.Returns(true);
        _sut.IsCancelActionButtonVisible.ShouldBeFalse();

        state.CanExecutePlayerAction.Returns(true);
        state.CanCancelAction.Returns(false);
        _sut.IsCancelActionButtonVisible.ShouldBeFalse();

        state.CanCancelAction.Returns(true);
        _sut.IsCancelActionButtonVisible.ShouldBeTrue();
    }

    [Fact]
    public void HandleCancelAction_DelegatesToTheCurrentState()
    {
        var state = Substitute.For<IUiState>();
        SetCurrentState(_sut, state);

        _sut.HandleCancelAction();

        state.Received(1).CancelAction();
    }

    [Fact]
    public void HandleCancelAction_RefreshesSelectedUnitBindings_AfterTheStateCancels()
    {
        var unit = Substitute.For<IUnit>();
        var cancelled = false;
        var state = Substitute.For<IUiState>();
        state.SelectedUnit.Returns(_ => cancelled ? unit : null);
        state.When(s => s.CancelAction()).Do(_ => cancelled = true);
        SetCurrentState(_sut, state);
        _sut.IsRecordSheetExpanded = true;

        _sut.HandleCancelAction();

        state.Received(1).CancelAction();
        _sut.SelectedUnit.ShouldBe(unit);
        _sut.IsRecordSheetPanelVisible.ShouldBeTrue();
        _sut.SelectedUnitHeatProjection.Unit.ShouldBe(unit);
    }

    [Fact]
    public void AvailableActions_ExcludeThePrimaryConfirmationRenderedByTheActionPair()
    {
        var state = Substitute.For<IUiState>();
        var cancelable = new StateAction("Declare Attack", true, () => { }, IsPrimaryAction: true);
        var secondary = new StateAction("Turn Torso", true, () => { });
        state.GetAvailableActions().Returns([cancelable, secondary]);
        SetCurrentState(_sut, state);

        var actions = _sut.AvailableActions.ToList();
        actions.Count.ShouldBe(1);
        actions[0].Label.ShouldBe("Turn Torso");
        actions[0].IsPrimaryAction.ShouldBeFalse();
    }

    [Fact]
    public void AvailableActions_IgnoreRetainedActionAfterStateReplacement()
    {
        var executed = false;
        var state = Substitute.For<IUiState>();
        state.GetAvailableActions().Returns([new StateAction("Turn Torso", true, () => executed = true)]);
        SetCurrentState(_sut, state);
        var retainedAction = _sut.AvailableActions.Single();

        SetCurrentState(_sut, Substitute.For<IUiState>());
        retainedAction.OnExecute();

        executed.ShouldBeFalse();
    }

    [Fact]
    public void PlayerActionLabel_ReturnsCurrentStatePlayerActionLabel()
    {
        // Arrange
        var clientGame = CreateClientGame();
        var player = new Player(Guid.NewGuid(), "Player1", PlayerControlType.Human);
        clientGame.JoinGameWithUnits(player,[],[]);
        clientGame.HandleCommand(new JoinGameCommand
        {
            PlayerId = player.Id,
            PlayerName = player.Name,
            Units = [],
            Tint = "#FF0000",
            GameOriginId = Guid.NewGuid(),
            PilotAssignments = []
        });
        clientGame.SetBattleMap(BattleMapFactory.GenerateMap(2, 2, new SingleTerrainGenerator(2, 2, new ClearTerrain())));
        _sut.Game = clientGame;
        clientGame.HandleCommand(new ChangeActivePlayerCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            UnitsToPlay = 1
        });
        clientGame.HandleCommand(new ChangePhaseCommand
        {
            GameOriginId = Guid.NewGuid(),
            Phase = PhaseNames.End
        });
        
        // Act
        var result = _sut.PlayerActionLabel;
        
        // Assert - we expect an action label for the End phase
        result.ShouldBe("End turn");
    }

    [Fact]
    public void SelectedUnit_WhenSetWithEvents_ShouldUpdateSelectedUnitEvents()
    {
        // Arrange
        var unitId = Guid.NewGuid();
        var unitData = MechFactoryTests.CreateDummyMechData();
        unitData.Id = unitId;
        
        var player = new Player(Guid.NewGuid(), "Player1", PlayerControlType.Human);
        _game.JoinGameWithUnits(player, [unitData],[]);
        _game.HandleCommand(new JoinGameCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            PlayerName = player.Name,
            Units = [unitData],
            Tint = player.Tint,
            PilotAssignments = []
        });
        
        var unit = _game.Players[0].Units[0];
        
        // Add some events to the unit
        var damageEvent = new UiEvent(UiEventType.ArmorDamage, "10");
        var explosionEvent = new UiEvent(UiEventType.Explosion, "Ammo");
        unit.AddEvent(damageEvent);
        unit.AddEvent(explosionEvent);
        
        var mockState = Substitute.For<IUiState>();
        mockState.SelectedUnit.Returns(unit);
        SetCurrentState(_sut, mockState);

        // Act
        _sut.NotifySelectedUnitChanged();
        
        // Assert
        _sut.SelectedUnitEvents.ShouldNotBeNull();
        _sut.SelectedUnitEvents.Count.ShouldBe(2);
        _sut.SelectedUnitEvents[0].Type.ShouldBe(UiEventType.ArmorDamage);
        _sut.SelectedUnitEvents[1].Type.ShouldBe(UiEventType.Explosion);
    }

    [Fact]
    public void ProcessMechStandUp_ShouldCallResumeMovementAfterStandup_WhenInMovementStateWithMatchingUnit()
    {
        // Arrange
        var playerId = Guid.NewGuid();
        var player = new Player(playerId, "Player1", PlayerControlType.Human);
        var mechData = MechFactoryTests.CreateDummyMechData();
        mechData.Id = Guid.NewGuid();
        var game = CreateClientGame();
        game.JoinGameWithUnits(player, [mechData], []);
        game.SetBattleMap(BattleMapFactory.GenerateMap(2, 2,
            new SingleTerrainGenerator(2, 2, new ClearTerrain())));
        _sut.Game = game;

        game.HandleCommand(new JoinGameCommand
        {
            PlayerId = player.Id,
            Units = [mechData],
            PlayerName = player.Name,
            GameOriginId = Guid.NewGuid(),
            Tint = "#FF0000",
            PilotAssignments = [],
            IdempotencyKey = _idempotencyKey
        });

        game.HandleCommand(new ChangePhaseCommand
        {
            Phase = PhaseNames.Movement,
            GameOriginId = Guid.NewGuid()
        });

        game.HandleCommand(new ChangeActivePlayerCommand
        {
            PlayerId = player.Id,
            GameOriginId = Guid.NewGuid(),
            UnitsToPlay = 1
        });

        // Deploy and select a unit to enter MovementState
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unit = _sut.Units.First() as Mech;
        var pilot = Substitute.For<IPilot>();
        pilot.IsConscious.Returns(true);
        unit!.AssignPilot(pilot);
        unit.Deploy(position, null);
        unit.SetProne();
        _sut.HandleHexSelection(game.BattleMap!.GetHexes().First(h => h.Coordinates == position.Coordinates));
        
        game.PilotingSkillCalculator.GetPsrBreakdown(unit, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown
            {
                BasePilotingSkill = 4,
                Modifiers = []
            });

        // Verify we're in MovementState
        var movementState = _sut.CurrentState as MovementState;
        movementState.ShouldNotBeNull();
        _sut.SelectedUnit.ShouldBe(unit);
        var action = movementState.GetAvailableActions()
            .First(a=> a.Label.StartsWith("Walk"));
        action.OnExecute();

        var standUpCommand = new MechStandUpCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = unit.Id,
            PilotingSkillRoll = new PilotingSkillRollData
            {
                RollContext = new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt),
                DiceResults = [5, 6],
                IsSuccessful = true,
                PsrBreakdown = new PsrBreakdown
                {
                    BasePilotingSkill = 4,
                    Modifiers = []
                }
            },
            NewFacing = HexDirection.Top
        };

        // Act
        game.HandleCommand(standUpCommand);

        // Assert
        var highlightedHexes = game.BattleMap!.GetHexes().Where(h => _sut.Highlights.Has<MovementReachableHighlight>(h.Coordinates)).ToList();
        highlightedHexes.ShouldNotBeEmpty();
    }

    [Fact]
    public void ProcessMechFall_ShouldCallResumeMovementAfterFall_WhenInMovementStateWithMatchingUnit()
    {
        // Arrange
        var playerId = Guid.NewGuid();
        var player = new Player(playerId, "Player1", PlayerControlType.Human);
        var mechData = MechFactoryTests.CreateDummyMechData();
        mechData.Id = Guid.NewGuid();
        var game = CreateClientGame();
        game.JoinGameWithUnits(player, [mechData], []);
        game.SetBattleMap(BattleMapFactory.GenerateMap(2, 2,
            new SingleTerrainGenerator(2, 2, new ClearTerrain())));
        _sut.Game = game;

        game.HandleCommand(new JoinGameCommand
        {
            PlayerId = player.Id,
            Units = [mechData],
            PlayerName = player.Name,
            GameOriginId = Guid.NewGuid(),
            Tint = "#FF0000",
            PilotAssignments = [],
            IdempotencyKey = _idempotencyKey
        });

        game.HandleCommand(new ChangePhaseCommand
        {
            Phase = PhaseNames.Movement,
            GameOriginId = Guid.NewGuid()
        });

        game.HandleCommand(new ChangeActivePlayerCommand
        {
            PlayerId = player.Id,
            GameOriginId = Guid.NewGuid(),
            UnitsToPlay = 1
        });

        // Deploy and select a unit to enter MovementState
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unit = _sut.Units.First() as Mech;
        var pilot = Substitute.For<IPilot>();
        pilot.IsConscious.Returns(true);
        unit!.AssignPilot(pilot);
        unit.Deploy(position, null);
        // Unit starts standing
        
        _sut.HandleHexSelection(game.BattleMap!.GetHexes().First(h => h.Coordinates == position.Coordinates));
        
        // Mock Psr for Standup (needed if we end up checking standup availability)
        game.PilotingSkillCalculator.GetPsrBreakdown(unit, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown
            {
                BasePilotingSkill = 4,
                Modifiers = []
            });

        // Verify we're in MovementState
        var movementState = _sut.CurrentState as MovementState;
        movementState.ShouldNotBeNull();
        _sut.SelectedUnit.ShouldBe(unit);

        // Select Movement Type (e.g., Walk) to initialize _selectedPath
        var action = movementState.GetAvailableActions()
            .First(a => a.Label.StartsWith("Walk"));
        action.OnExecute();
        
        unit.Move(MovementPath.CreateSingleSegmentPath(position,MovementType.Walk), null, false);

        var fallCommand = new MechFallCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = unit.Id,
            LevelsFallen = 0,
            WasJumping = false,
            DamageData = new FallingDamageData(
                HexDirection.Top,
                new HitLocationsData([], 0),
                new DiceResult(1),
                HitDirection.Front
            )
        };

        // Act
        game.HandleCommand(fallCommand);

        // Assert
        _localizationService.GetString("Action_StayProne").Returns("StayProne");

        // Verify that there is only one option to continue movement
        var actions = movementState.GetAvailableActions().ToList();
        actions.Count.ShouldBe(3);
        actions.ShouldContain(a => a.Label.Contains("Walk"));
    }
    
    [Fact]
    public void ProcessMechFall_ShouldNotCallProcessMechStandUp_WhenDamageDataIsNull()
    {
        // Arrange
        var playerId = Guid.NewGuid();
        var player = new Player(playerId, "Player1", PlayerControlType.Human);
        var mechData = MechFactoryTests.CreateDummyMechData();
        mechData.Id = Guid.NewGuid();
        var game = CreateClientGame();
        game.JoinGameWithUnits(player, [mechData], []);
        game.SetBattleMap(BattleMapFactory.GenerateMap(2, 2,
            new SingleTerrainGenerator(2, 2, new ClearTerrain())));
        _sut.Game = game;

        game.HandleCommand(new JoinGameCommand
        {
            PlayerId = player.Id,
            Units = [mechData],
            PlayerName = player.Name,
            GameOriginId = Guid.NewGuid(),
            Tint = "#FF0000",
            PilotAssignments = [],
            IdempotencyKey = _idempotencyKey
        });

        game.HandleCommand(new ChangePhaseCommand
        {
            Phase = PhaseNames.Movement,
            GameOriginId = Guid.NewGuid()
        });

        game.HandleCommand(new ChangeActivePlayerCommand
        {
            PlayerId = player.Id,
            GameOriginId = Guid.NewGuid(),
            UnitsToPlay = 1
        });

        // Deploy and select a unit to enter MovementState
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unit = _sut.Units.First() as Mech;
        var pilot = Substitute.For<IPilot>();
        pilot.IsConscious.Returns(true);
        unit!.AssignPilot(pilot);
        unit.Deploy(position, null);
        // Unit starts standing

        _sut.HandleHexSelection(game.BattleMap!.GetHexes().First(h => h.Coordinates == position.Coordinates));

        // Verify we're in MovementState
        var movementState = _sut.CurrentState as MovementState;
        movementState.ShouldNotBeNull();
        _sut.SelectedUnit.ShouldBe(unit);

        // Select Movement Type to initialize _selectedPath
        var action = movementState.GetAvailableActions()
            .First(a => a.Label.StartsWith("Walk"));
        action.OnExecute();

        // Create a MechFallCommand with null DamageData (PSR succeeded, mech did not actually fall)
        var fallCommand = new MechFallCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = unit.Id,
            LevelsFallen = 0,
            WasJumping = false,
            DamageData = null,
            FallPilotingSkillRoll = new PilotingSkillRollData
            {
                RollContext = new PilotingSkillRollContext(PilotingSkillRollType.GyroHit),
                DiceResults = [5, 6],
                IsSuccessful = true,
                PsrBreakdown = new PsrBreakdown
                {
                    BasePilotingSkill = 4,
                    Modifiers = []
                }
            }
        };

        // Act
        game.HandleCommand(fallCommand);

        // Assert
        // Verify that we do NOT have the "StayProne" action, which would indicate the unit is not prone
        _localizationService.GetString("Action_StayProne").Returns("StayProne");
        var actions = movementState.GetAvailableActions();
        actions.ShouldNotContain(a => a.Label.Contains("StayProne"));
    }

    [Fact]
    public void ProcessCommand_EchoedStandupThenFailedFall_ShouldNotThrow_AndKeepMovementStateUsable()
    {
        // Arrange
        var playerId = Guid.NewGuid();
        var player = new Player(playerId, "Player1", PlayerControlType.Human);
        var mechData = MechFactoryTests.CreateDummyMechData();
        mechData.Id = Guid.NewGuid();
        var game = CreateClientGame();
        game.JoinGameWithUnits(player, [mechData], []);
        game.SetBattleMap(BattleMapFactory.GenerateMap(2, 2,
            new SingleTerrainGenerator(2, 2, new ClearTerrain())));
        _sut.Game = game;

        game.HandleCommand(new JoinGameCommand
        {
            PlayerId = player.Id,
            Units = [mechData],
            PlayerName = player.Name,
            GameOriginId = Guid.NewGuid(),
            Tint = "#FF0000",
            PilotAssignments = [],
            IdempotencyKey = _idempotencyKey
        });

        game.HandleCommand(new ChangePhaseCommand
        {
            Phase = PhaseNames.Movement,
            GameOriginId = Guid.NewGuid()
        });

        game.HandleCommand(new ChangeActivePlayerCommand
        {
            PlayerId = player.Id,
            GameOriginId = Guid.NewGuid(),
            UnitsToPlay = 1
        });

        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unit = _sut.Units.First() as Mech;
        var pilot = Substitute.For<IPilot>();
        pilot.IsConscious.Returns(true);
        unit!.AssignPilot(pilot);
        unit.Deploy(position, null);
        unit.SetProne();
        _sut.HandleHexSelection(game.BattleMap!.GetHexes().First(h => h.Coordinates == position.Coordinates));

        game.PilotingSkillCalculator.GetPsrBreakdown(unit, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown
            {
                BasePilotingSkill = 4,
                Modifiers = []
            });

        var movementState = _sut.CurrentState as MovementState;
        movementState.ShouldNotBeNull();
        _sut.SelectedUnit.ShouldBe(unit);
        var action = movementState.GetAvailableActions().First(a => a.Label.StartsWith("Walk"));
        action.OnExecute();
        _sut.DirectionSelectedCommand.Execute(HexDirection.Top);

        var standupEcho = new TryStandupCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = unit.Id,
            PlayerId = player.Id,
            NewFacing = HexDirection.Top,
            MovementTypeAfterStandup = MovementType.Walk,
            IdempotencyKey = _idempotencyKey
        };

        var failedFall = new MechFallCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = unit.Id,
            LevelsFallen = 0,
            WasJumping = false,
            DamageData = new FallingDamageData(
                HexDirection.Bottom,
                new HitLocationsData([], 0),
                new DiceResult(2),
                HitDirection.Front),
            FallPilotingSkillRoll = new PilotingSkillRollData
            {
                RollContext = new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt),
                DiceResults = [2, 3],
                IsSuccessful = false,
                PsrBreakdown = new PsrBreakdown
                {
                    BasePilotingSkill = 4,
                    Modifiers = []
                }
            }
        };

        // Act & Assert - the sequence from the crash log: echoed command then failed standup fall
        Should.NotThrow(() =>
        {
            game.HandleCommand(standupEcho);
            game.HandleCommand(failedFall);
        });

        unit.IsProne.ShouldBeTrue();
        var state = _sut.CurrentState as MovementState;
        state.ShouldNotBeNull();
        state.CurrentMovementStep.ShouldBe(MovementStep.SelectingMovementType);
    }

    [Fact]
    public void ProcessCommand_FailedStandupFallAfterStateRefresh_ShouldNotThrow_AndResumeMovementForFallenUnit()
    {
        // Arrange
        var playerId = Guid.NewGuid();
        var player = new Player(playerId, "Player1", PlayerControlType.Human);
        var mechData = MechFactoryTests.CreateDummyMechData();
        mechData.Id = Guid.NewGuid();
        var game = CreateClientGame();
        game.JoinGameWithUnits(player, [mechData], []);
        game.SetBattleMap(BattleMapFactory.GenerateMap(2, 2,
            new SingleTerrainGenerator(2, 2, new ClearTerrain())));
        _sut.Game = game;

        game.HandleCommand(new JoinGameCommand
        {
            PlayerId = player.Id,
            Units = [mechData],
            PlayerName = player.Name,
            GameOriginId = Guid.NewGuid(),
            Tint = "#FF0000",
            PilotAssignments = [],
            IdempotencyKey = _idempotencyKey
        });

        game.HandleCommand(new ChangePhaseCommand
        {
            Phase = PhaseNames.Movement,
            GameOriginId = Guid.NewGuid()
        });

        game.HandleCommand(new ChangeActivePlayerCommand
        {
            PlayerId = player.Id,
            GameOriginId = Guid.NewGuid(),
            UnitsToPlay = 1
        });

        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unit = _sut.Units.First() as Mech;
        var pilot = Substitute.For<IPilot>();
        pilot.IsConscious.Returns(true);
        unit!.AssignPilot(pilot);
        unit.Deploy(position, null);
        unit.SetProne();
        _sut.HandleHexSelection(game.BattleMap!.GetHexes().First(h => h.Coordinates == position.Coordinates));

        game.PilotingSkillCalculator.GetPsrBreakdown(unit, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown
            {
                BasePilotingSkill = 4,
                Modifiers = []
            });

        var movementState = _sut.CurrentState as MovementState;
        movementState.ShouldNotBeNull();
        var action = movementState.GetAvailableActions().First(a => a.Label.StartsWith("Walk"));
        action.OnExecute();
        _sut.DirectionSelectedCommand.Execute(HexDirection.Top);

        // a phase-step update recreates the movement state before the fall result arrives
        game.HandleCommand(new ChangeActivePlayerCommand
        {
            PlayerId = player.Id,
            GameOriginId = Guid.NewGuid(),
            UnitsToPlay = 1
        });

        var failedFall = new MechFallCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = unit.Id,
            LevelsFallen = 0,
            WasJumping = false,
            DamageData = new FallingDamageData(
                HexDirection.Bottom,
                new HitLocationsData([], 0),
                new DiceResult(2),
                HitDirection.Front),
            FallPilotingSkillRoll = new PilotingSkillRollData
            {
                RollContext = new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt),
                DiceResults = [2, 3],
                IsSuccessful = false,
                PsrBreakdown = new PsrBreakdown
                {
                    BasePilotingSkill = 4,
                    Modifiers = []
                }
            }
        };

        // Act & Assert
        Should.NotThrow(() => game.HandleCommand(failedFall));

        var state = _sut.CurrentState as MovementState;
        state.ShouldNotBeNull();
        state.CurrentMovementStep.ShouldBe(MovementStep.SelectingMovementType);
    }

    [Fact]
    public void ShowAimedShotLocationSelector_SetsUnitPartSelectorAndVisibility()
    {
        // Arrange
        var target = new Mech("Test Mech", "TM-1", 20, []);
        var headBreakdown = CreateTestBreakdown(8);
        var otherBreakdown = CreateTestBreakdown(5);
        var aimedShotSelector = new AimedShotLocationSelectorViewModel(
            target, headBreakdown, otherBreakdown, _ => { }, _localizationService);

        // Act
        _sut.ShowAimedShotLocationSelector(aimedShotSelector);

        // Assert
        _sut.UnitPartSelector.ShouldBe(aimedShotSelector);
        _sut.IsUnitPartSelectorVisible.ShouldBeTrue();
    }

    [Fact]
    public void HideAimedShotLocationSelector_ClearsUnitPartSelectorAndVisibility()
    {
        // Arrange
        var target = new Mech("Test Mech", "TM-1", 20, []);
        var headBreakdown = CreateTestBreakdown(8);
        var otherBreakdown = CreateTestBreakdown(5);
        var aimedShotSelector = new AimedShotLocationSelectorViewModel(
            target, headBreakdown, otherBreakdown, _ => { }, _localizationService);
        _sut.ShowAimedShotLocationSelector(aimedShotSelector);

        // Act
        _sut.HideAimedShotLocationSelector();

        // Assert
        _sut.UnitPartSelector.ShouldBeNull();
        _sut.IsUnitPartSelectorVisible.ShouldBeFalse();
    }

    [Fact]
    public void HideBodyPartSelectorCommand_ShouldHideAimedShotLocationSelector()
    {
        // Arrange
        var target = new Mech("Test Mech", "TM-1", 20, []);
        var headBreakdown = CreateTestBreakdown(8);
        var otherBreakdown = CreateTestBreakdown(5);
        var aimedShotSelector = new AimedShotLocationSelectorViewModel(
            target, headBreakdown, otherBreakdown, _ => { }, _localizationService);
        _sut.ShowAimedShotLocationSelector(aimedShotSelector);

        // Act
        _sut.HideBodyPartSelectorCommand.Execute(null);

        // Assert
        _sut.UnitPartSelector.ShouldBeNull();
        _sut.IsUnitPartSelectorVisible.ShouldBeFalse();
    }

    [Fact]
    public void IsUnitPartSelectorVisible_DefaultsToFalse()
    {
        // Act & Assert
        _sut.IsUnitPartSelectorVisible.ShouldBeFalse();
        _sut.UnitPartSelector.ShouldBeNull();
    }
    
    [Fact]
    public void LeaveGameCommand_ShouldPublishPlayerLeftCommand_WhenPromptIsApproved()
    {
        // Arrange
        _localizationService.GetString("Dialog_Yes").Returns("Yes");
        _localizationService.GetString("Dialog_No").Returns("No");
        var playerId = Guid.NewGuid();
        _game.JoinGameWithUnits(new Player(playerId, "Player1", PlayerControlType.Human), [],[]);
        _commandPublisher.ClearReceivedCalls();
        var navigationService = Substitute.For<INavigationService>();
        _sut.SetNavigationService(navigationService);
        navigationService
            .AskForActionAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<UiAction>(), Arg.Any<UiAction>())!
            .Returns(ci =>
            {
                var actions = (UiAction[])ci.Args()[2]; // third argument - actions
                return Task.FromResult(actions[0]); // first action - yes
            });
        
        // Act
        _sut.LeaveGameCommand.Execute(null);
        
        // Assert
        var capturedCommand = (PlayerLeftCommand)_commandPublisher.ReceivedCalls() 
            .First().GetArguments()[0]!;
        
        capturedCommand.PlayerId.ShouldBe(playerId);
        capturedCommand.GameOriginId.ShouldBe(_game.Id);
        
        _game.HandleCommand(capturedCommand with { GameOriginId = Guid.NewGuid() });
    }
    
    [Fact]
    public void LeaveGameCommand_ShouldNotPublishPlayerLeftCommand_WhenPromptIsCancelled()
    {
        // Arrange
        _localizationService.GetString("Dialog_Yes").Returns("Yes");
        _localizationService.GetString("Dialog_No").Returns("No");
        var playerId = Guid.NewGuid();
        _game.JoinGameWithUnits(new Player(playerId, "Player1", PlayerControlType.Human), [],[]);
        _commandPublisher.ClearReceivedCalls();
        var navigationService = Substitute.For<INavigationService>();
        _sut.SetNavigationService(navigationService);
        navigationService
            .AskForActionAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<UiAction>(), Arg.Any<UiAction>())!
            .Returns(ci =>
            {
                var actions = (UiAction[])ci.Args()[2]; // third argument - actions
                return Task.FromResult(actions[1]); // second action - no
            });
        
        // Act
        _sut.LeaveGameCommand.Execute(null);
        
        // Assert
        _commandPublisher.DidNotReceive().PublishCommand(Arg.Any<PlayerLeftCommand>());
    }

    private ToHitBreakdown CreateTestBreakdown(int total)
    {
        return new ToHitBreakdown
        {
            HasLineOfSight = true,
            GunneryBase = new GunneryRollModifier { Value = total },
            AttackerMovement = new AttackerMovementModifier
            {
                MovementType = MovementType.StandingStill,
                Value = 0
            },
            TargetMovement = new TargetMovementModifier
            {
                HexesMoved = 0,
                Value = 0
            },
            OtherModifiers = [],
            RangeModifier = new RangeRollModifier
            {
                Value = 0,
                Range = RangeBracket.Long,
                Distance = 5,
                WeaponName = "Test"
            },
            TerrainModifiers = []
        };
    }

    [Fact]
    public async Task LocallyRejectedCommand_ShowsFeedback()
    {
        // A command that fails client-side validation is never published, so no ErrorCommand comes
        // back for it and this is the only way the player is told.
        _localizationService.GetString("Command_Error_ValidationFailed").Returns("Validation failed");
        _localizationService.GetString("BattleMap_CommandRejected").Returns("Rejected: {0}");

        // The player never joined, so the status update fails validation.
        await _game.SetPlayerReady(new UpdatePlayerStatusCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = Guid.NewGuid(),
            PlayerStatus = PlayerStatus.Ready
        });

        _sut.CommandFeedbackLabel.ShouldBe("Rejected: Validation failed");
    }

    [Fact]
    public async Task LocallyRejectedCommand_ShowsNoFeedback_AfterTheHandlersAreDetached()
    {
        _localizationService.GetString("Command_Error_ValidationFailed").Returns("Validation failed");
        _localizationService.GetString("BattleMap_CommandRejected").Returns("Rejected: {0}");

        _sut.DetachHandlers();
        await _game.SetPlayerReady(new UpdatePlayerStatusCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = Guid.NewGuid(),
            PlayerStatus = PlayerStatus.Ready
        });

        _sut.CommandFeedbackLabel.ShouldBeNull();
    }

    [Fact]
    public async Task TimedOutCommand_ShowsFeedback()
    {
        _localizationService.GetString("BattleMap_CommandTimedOut").Returns("No response from the server");
        var game = CreateClientGameWithShortAckTimeout();
        _sut.Game = game;
        var player = new Player(Guid.NewGuid(), "Player1", PlayerControlType.Human, "#FF0000");

        // Nothing echoes the join back, so the acknowledgement times out.
        await game.JoinGameWithUnits(player, [], []);

        _sut.CommandFeedbackLabel.ShouldBe("No response from the server");
    }

    [Fact]
    public async Task TimedOutCommand_ShowsNoFeedback_AfterTheHandlersAreDetached()
    {
        // DetachHandlers drops the command subscriptions, so the timeout event has to go with
        // them. Left attached, a detached view model keeps reacting to a game it no longer shows.
        _localizationService.GetString("BattleMap_CommandTimedOut").Returns("No response from the server");
        var game = CreateClientGameWithShortAckTimeout();
        _sut.Game = game;
        var player = new Player(Guid.NewGuid(), "Player1", PlayerControlType.Human, "#FF0000");

        _sut.DetachHandlers();
        await game.JoinGameWithUnits(player, [], []);

        _sut.CommandFeedbackLabel.ShouldBeNull();
    }

    [Fact]
    public void ErrorForAnotherClientsCommand_ShowsNoFeedback()
    {
        // Errors are broadcast to every client; this client never sent the rejected command
        _localizationService.GetString("Command_Error_ValidationFailed").Returns("Validation failed");
        _localizationService.GetString("BattleMap_CommandRejected").Returns("Rejected: {0}");

        _game.HandleCommand(new ErrorCommand
        {
            GameOriginId = Guid.NewGuid(),
            IdempotencyKey = Guid.NewGuid(),
            ErrorCode = ErrorCode.ValidationFailed
        });

        _sut.CommandFeedbackLabel.ShouldBeNull();
    }

    /// <summary>
    /// Sends a join for a local human player, which stays pending, and has the server reject it.
    /// </summary>
    private void RejectOwnJoinCommand(ErrorCode errorCode)
    {
        var player = new Player(Guid.NewGuid(), "Player1", PlayerControlType.Human, "#FF0000");
        _ = _game.JoinGameWithUnits(player, [], []);
        _game.HandleCommand(new ErrorCommand
        {
            GameOriginId = Guid.NewGuid(),
            IdempotencyKey = _idempotencyKey,
            ErrorCode = errorCode
        });
    }

    [Fact]
    public void RejectedCommand_RemainsVisibleAfterQueuedCommandsReplay()
    {
        _gamePresentation.SetUnitAnimationEnabled(true);
        _localizationService.GetString("Command_Error_ValidationFailed").Returns("Validation failed");
        _localizationService.GetString("BattleMap_CommandRejected").Returns("Rejected: {0}");
        try
        {
            _sut.NotifyPhaseAnimationStarted(TimeSpan.FromSeconds(5));
            _game.HandleCommand(new TurnIncrementedCommand { GameOriginId = Guid.NewGuid(), TurnNumber = 1 });

            RejectOwnJoinCommand(ErrorCode.ValidationFailed);
            _sut.CommandFeedbackLabel.ShouldBe("Rejected: Validation failed");

            // Act - replay the earlier accepted command and the rejection after the animation.
            _sut.ExpirePhaseAnimationDeadline();

            // Assert
            _sut.CommandFeedbackLabel.ShouldBe("Rejected: Validation failed");
        }
        finally
        {
            _gamePresentation.SetUnitAnimationEnabled(false);
        }
    }

    [Fact]
    public void RejectedCommand_ShowsFeedbackThatTheNextAcceptedCommandClears()
    {
        _localizationService.GetString("Command_Error_ValidationFailed").Returns("Validation failed");
        _localizationService.GetString("BattleMap_CommandRejected").Returns("Rejected: {0}");

        RejectOwnJoinCommand(ErrorCode.ValidationFailed);

        _sut.CommandFeedbackLabel.ShouldBe("Rejected: Validation failed");
        _sut.IsCommandFeedbackVisible.ShouldBeTrue();

        // Any subsequent accepted command clears the banner
        _game.HandleCommand(new TurnIncrementedCommand { GameOriginId = Guid.NewGuid(), TurnNumber = 1 });

        _sut.CommandFeedbackLabel.ShouldBeNull();
        _sut.IsCommandFeedbackVisible.ShouldBeFalse();
    }

    [Fact]
    public void AcceptedCommandReplayedAfterRejectedCommand_ClearsFeedbackInArrivalOrder()
    {
        _gamePresentation.SetUnitAnimationEnabled(true);
        _localizationService.GetString("Command_Error_ValidationFailed").Returns("Validation failed");
        _localizationService.GetString("BattleMap_CommandRejected").Returns("Rejected: {0}");
        try
        {
            _sut.NotifyPhaseAnimationStarted(TimeSpan.FromSeconds(5));
            _game.HandleCommand(new TurnIncrementedCommand { GameOriginId = Guid.NewGuid(), TurnNumber = 1 });

            RejectOwnJoinCommand(ErrorCode.ValidationFailed);
            _game.HandleCommand(new TurnIncrementedCommand { GameOriginId = Guid.NewGuid(), TurnNumber = 2 });

            _sut.CommandFeedbackLabel.ShouldBe("Rejected: Validation failed");

            _sut.ExpirePhaseAnimationDeadline();

            _sut.CommandFeedbackLabel.ShouldBeNull();
            _sut.IsCommandFeedbackVisible.ShouldBeFalse();
        }
        finally
        {
            _gamePresentation.SetUnitAnimationEnabled(false);
        }
    }

    [Fact]
    public void CommandFeedback_IsCleared_WhenTheGameIsReplaced()
    {
        _localizationService.GetString("Command_Error_ValidationFailed").Returns("Validation failed");
        _localizationService.GetString("BattleMap_CommandRejected").Returns("Rejected: {0}");
        RejectOwnJoinCommand(ErrorCode.ValidationFailed);
        _sut.CommandFeedbackLabel.ShouldNotBeNull();

        // A rejection from a finished game must not carry into the next one.
        _sut.Game = null;

        _sut.CommandFeedbackLabel.ShouldBeNull();
    }

    /// <summary>
    /// A client game whose acknowledgement timeout expires almost immediately, so a command that
    /// is never acknowledged raises CommandTimedOut without the test waiting ten seconds.
    /// </summary>

    private ClientGame CreateClientGameWithShortAckTimeout() =>
        new(new TotalWarfareRulesProvider(),
            _mechFactory,
            _commandPublisher,
            Substitute.For<IToHitCalculator>(),
            Substitute.For<IPilotingSkillCalculator>(),
            Substitute.For<IConsciousnessCalculator>(),
            Substitute.For<IHeatEffectsCalculator>(),
            Substitute.For<IBattleValueCalculator>(),
            new PhysicalAttackEligibility(),
            Substitute.For<IPhysicalAttackCalculator>(),
            Substitute.For<IMovementAttackValidator>(),
            _mapFactory,
            _hashService,
            Substitute.For<ILogger<ClientGame>>(),
            ackTimeoutMilliseconds: 20);

    /// <summary>
    /// Makes a player active with units still to play. SetActivePlayer leaves UnitsToPlay at zero.
    /// </summary>
    private void SetActivePlayerWithUnits(Guid playerId, int unitsToPlay)
        => _game.HandleCommand(new ChangeActivePlayerCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = playerId,
            UnitsToPlay = unitsToPlay
        });

    private List<IUnit> SetUpSquadNavigation(PhaseNames phase, int unitCount = 1)
    {
        var player = JoinPlayerWithUnit("Player1", "#FF0000", unitCount);
        _game.SetBattleMap(BattleMapFactory.GenerateMap(4, 5,
            new SingleTerrainGenerator(4, 5, new ClearTerrain())));
        SetPhase(phase);
        SetActivePlayerWithUnits(player.Id, unitCount);
        var squad = _sut.LocalUnits.ToList();
        foreach (var unit in squad)
        {
            var pilot = Substitute.For<IPilot>();
            pilot.IsConscious.Returns(true);
            unit.AssignPilot(pilot);
        }
        return squad;
    }

    [Fact]
    public void SelectedUnit_UsesPhaseSelectionAndUpdatesSelectedUnitDetails_WithoutOpeningSheetOrPanning()
    {
        var unit = SetUpSquadNavigation(PhaseNames.End).Single();
        _sut.CurrentState.ShouldBeOfType<EndState>();
        unit.AddEvent(new UiEvent(UiEventType.ArmorDamage, "10"));
        var focused = new List<IUnit>();
        _sut.FocusUnit = focused.Add;
        var changed = new List<string>();
        _sut.PropertyChanged += (_, args) => changed.Add(args.PropertyName!);

        _sut.SelectedUnit = unit;

        _sut.SelectedUnit.ShouldBe(unit);
        _sut.CurrentState.SelectedUnit.ShouldBe(unit);
        _sut.SelectedUnitEvents.ShouldHaveSingleItem().Type.ShouldBe(UiEventType.ArmorDamage);
        _sut.SelectedUnitHeatProjection.Unit.ShouldBe(unit);
        changed.ShouldContain(nameof(BattleMapViewModel.SelectedUnit));
        changed.ShouldContain(nameof(BattleMapViewModel.IsRecordSheetPanelVisible));
        _sut.IsRecordSheetExpanded.ShouldBeFalse();
        _sut.IsRecordSheetPanelVisible.ShouldBeFalse();
        _sut.IsRecordSheetButtonVisible.ShouldBeTrue();
        focused.ShouldBeEmpty();
    }

    [Fact]
    public void SelectedUnit_WhenCanSelectUnitRejects_DoesNotChangeSelectionDetailsOrPan()
    {
        var squad = SetUpSquadNavigation(PhaseNames.End, 2);
        squad[0].AddEvent(new UiEvent(UiEventType.ArmorDamage, "10"));
        var state = Substitute.For<IUiState>();
        state.SelectedUnit.Returns(squad[0]);
        state.CanSelectUnit(squad[1]).Returns(false);
        SetCurrentState(_sut, state);
        _sut.NotifySelectedUnitChanged();
        _sut.IsRecordSheetExpanded = true;
        var events = _sut.SelectedUnitEvents;
        var focused = new List<IUnit>();
        _sut.FocusUnit = focused.Add;
        var changed = new List<string>();
        _sut.PropertyChanged += (_, args) => changed.Add(args.PropertyName!);

        _sut.SelectedUnit = squad[1];

        state.DidNotReceive().HandleUnitSelectionFromList(Arg.Any<IUnit>());
        _sut.SelectedUnit.ShouldBe(squad[0]);
        _sut.SelectedUnitEvents.ShouldBeSameAs(events);
        _sut.SelectedUnitHeatProjection.Unit.ShouldBe(squad[0]);
        _sut.IsRecordSheetPanelVisible.ShouldBeTrue();
        changed.ShouldBeEmpty();
        focused.ShouldBeEmpty();
    }

    [Fact]
    public void SelectedUnit_WhenWeaponsPhaseHandlerRejectsOwner_DoesNotChangeSelectionOrPan()
    {
        var first = JoinPlayerWithUnit("First", "#FF0000");
        var active = JoinPlayerWithUnit("Active", "#00FF00");
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayerWithUnits(active.Id, 1);
        var unit = _sut.LocalUnits.Single(u => u.Owner!.Id == active.Id);
        var rejectedUnit = _game.Players.Single(player => player.Id == first.Id).Units.Single();
        _sut.SelectedUnit = unit;
        _sut.IsRecordSheetExpanded = true;
        var focused = new List<IUnit>();
        _sut.FocusUnit = focused.Add;
        _sut.CurrentState.CanSelectUnit(rejectedUnit).ShouldBeTrue();

        _sut.SelectedUnit = rejectedUnit;

        _sut.CurrentState.ShouldBeOfType<WeaponsAttackState>().CurrentStep
            .ShouldBe(WeaponsAttackStep.ActionSelection);
        _sut.SelectedUnit.ShouldBe(unit);
        _sut.Attacker.ShouldBe(unit);
        _sut.SelectedUnitHeatProjection.Unit.ShouldBe(unit);
        _sut.IsRecordSheetPanelVisible.ShouldBeTrue();
        focused.ShouldBeEmpty();
    }

    [Fact]
    public async Task SelectSquadUnitCommand_SelectsTheUnitAndFocusesIt_WithoutOpeningSheet()
    {
        var squad = SetUpSquadNavigation(PhaseNames.End, 2);
        var focused = new List<IUnit>();
        _sut.FocusUnit = focused.Add;

        await ((AsyncCommand<IUnit>)_sut.SelectSquadUnitCommand).ExecuteAsync(squad[1]);

        _sut.SelectedUnit.ShouldBe(squad[1]);
        _sut.IsRecordSheetExpanded.ShouldBeFalse();
        focused.ShouldHaveSingleItem().ShouldBe(squad[1]);
    }

    [Fact]
    public void SelectSquadUnit_WhenTheUnitIsAlreadySelected_FocusesItAgain()
    {
        var squad = SetUpSquadNavigation(PhaseNames.End, 2);
        _sut.SelectedUnit = squad[0];
        var focused = new List<IUnit>();
        _sut.FocusUnit = focused.Add;

        _sut.SelectSquadUnit(squad[0]);

        focused.ShouldHaveSingleItem().ShouldBe(squad[0]);
    }

    [Fact]
    public void SelectSquadUnitCommand_CanExecute_OnlyForAnAvailableUnit()
    {
        var squad = SetUpSquadNavigation(PhaseNames.End, 2);
        squad[0].Shutdown(new ShutdownData { Reason = ShutdownReason.Heat, Turn = 1 });

        _sut.SelectSquadUnitCommand.CanExecute(squad[0]).ShouldBeFalse("a shutdown unit cannot be picked");
        _sut.SelectSquadUnitCommand.CanExecute(squad[1]).ShouldBeTrue();
        _sut.SelectSquadUnitCommand.CanExecute(null).ShouldBeFalse();
    }

    [Fact]
    public void SelectSquadUnitCommand_CanExecute_IsFalseForAUnitThatHasMoved()
    {
        var squad = SetUpSquadNavigation(PhaseNames.Movement, 2);
        var position = new HexPosition(1, 1, HexDirection.Bottom);
        squad[0].Deploy(position, null);
        squad[1].Deploy(new HexPosition(2, 2, HexDirection.Bottom), null);
        _sut.SelectSquadUnitCommand.CanExecute(squad[0]).ShouldBeTrue();
        squad[0].Move(MovementPath.CreateSingleSegmentPath(position), null, true);

        _sut.SelectSquadUnitCommand.CanExecute(squad[0]).ShouldBeFalse();
        _sut.SelectSquadUnitCommand.CanExecute(squad[1]).ShouldBeTrue();
    }

    [Fact]
    public void NotifyStateChanged_AsksTheSquadTilesToCheckAvailabilityAgain()
    {
        SetUpSquadNavigation(PhaseNames.End);
        var raised = 0;
        _sut.SelectSquadUnitCommand.CanExecuteChanged += (_, _) => raised++;

        _sut.NotifyStateChanged();

        raised.ShouldBe(1);
    }

    [Fact]
    public void SelectSquadUnit_WhenTheUnitIsAlreadySelected_DoesNotSelectItAgain()
    {
        // Selecting again is not a no-op for the states: it restarts an unfinished move or attack.
        var squad = SetUpSquadNavigation(PhaseNames.End, 2);
        var state = Substitute.For<IUiState>();
        state.SelectedUnit.Returns(squad[0]);
        state.CanSelectUnit(Arg.Any<IUnit>()).Returns(true);
        SetCurrentState(_sut, state);

        _sut.SelectSquadUnit(squad[0]);

        state.DidNotReceive().HandleUnitSelectionFromList(Arg.Any<IUnit?>());
    }

    [Fact]
    public void SelectSquadUnit_WhenAnotherUnitIsSelected_HandsTheNewUnitToTheState()
    {
        var squad = SetUpSquadNavigation(PhaseNames.End, 2);
        var state = Substitute.For<IUiState>();
        state.SelectedUnit.Returns(squad[0]);
        state.CanSelectUnit(Arg.Any<IUnit>()).Returns(true);
        SetCurrentState(_sut, state);

        _sut.SelectSquadUnit(squad[1]);

        state.Received(1).HandleUnitSelectionFromList(squad[1]);
    }

    [Fact]
    public void SelectSquadUnit_WhenTheStateRefusesTheUnit_KeepsTheSelection()
    {
        var squad = SetUpSquadNavigation(PhaseNames.End, 2);
        var state = Substitute.For<IUiState>();
        state.SelectedUnit.Returns(squad[0]);
        state.CanSelectUnit(squad[1]).Returns(false);
        SetCurrentState(_sut, state);

        var focused = new List<IUnit>();
        _sut.FocusUnit = focused.Add;

        _sut.SelectSquadUnit(squad[1]);

        state.DidNotReceive().HandleUnitSelectionFromList(Arg.Any<IUnit?>());
        _sut.SelectedUnit.ShouldBe(squad[0]);
        focused.ShouldBeEmpty("the map does not move to a unit that was not selected");
    }

    [Fact]
    public void SelectSquadUnit_WithNoUnit_DoesNotClearTheSelection()
    {
        var squad = SetUpSquadNavigation(PhaseNames.End, 2);
        _sut.SelectedUnit = squad[0];

        _sut.SelectSquadUnit(null);

        _sut.SelectedUnit.ShouldBe(squad[0]);
    }

    [Fact]
    public void RecordSheet_FollowsSelectedUnit_AndBecomesInvisibleWhenSelectionIsCleared()
    {
        var squad = SetUpSquadNavigation(PhaseNames.End, 2);
        squad[0].AddEvent(new UiEvent(UiEventType.ArmorDamage, "10"));
        squad[1].AddEvent(new UiEvent(UiEventType.Explosion, "Ammo"));
        _sut.SelectedUnit = squad[0];
        _sut.ToggleRecordSheet();
        _sut.IsRecordSheetPanelVisible.ShouldBeTrue();

        _sut.SelectedUnit = squad[1];

        _sut.SelectedUnit.ShouldBe(squad[1]);
        _sut.SelectedUnitHeatProjection.Unit.ShouldBe(squad[1]);
        _sut.SelectedUnitEvents.ShouldHaveSingleItem().Type.ShouldBe(UiEventType.Explosion);
        _sut.IsRecordSheetPanelVisible.ShouldBeTrue();

        _sut.SelectedUnit = null;

        _sut.SelectedUnit.ShouldBeNull();
        _sut.SelectedUnitHeatProjection.Unit.ShouldBeNull();
        _sut.SelectedUnitEvents.ShouldBeEmpty();
        _sut.IsRecordSheetPanelVisible.ShouldBeFalse();
        _sut.IsRecordSheetButtonVisible.ShouldBeFalse();
    }

    [Fact]
    public void LocalUnits_IsEmpty_BeforeAnyLocalPlayerJoins()
    {
        _sut.IsAttackOverlayVisible.ShouldBeFalse("nothing is attacking outside the attack state");
        _sut.LocalUnits.ShouldBeEmpty();
        _sut.IsSquadStatusBarVisible.ShouldBeFalse();
        _sut.IsNextAvailableUnitVisible.ShouldBeFalse();

        // And before a game is attached at all, which is how the map is first built.
        _sut.Game = null;

        _sut.LocalUnits.ShouldBeEmpty();
        _sut.IsSquadStatusBarVisible.ShouldBeFalse();
    }

    [Fact]
    public void LocalUnits_ContainsOnlyOurOwnUnits()
    {
        var player = JoinPlayerWithUnit("Player1", "#FF0000");
        var remote = new Player(Guid.NewGuid(), "Opponent", PlayerControlType.Human, "#00FF00");
        _game.HandleCommand(new JoinGameCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = remote.Id,
            PlayerName = remote.Name,
            Units = [MechFactoryTests.CreateDummyMechData()],
            Tint = remote.Tint,
            PilotAssignments = [],
            IdempotencyKey = Guid.NewGuid()
        });
        SetPhase(PhaseNames.End);
        SetActivePlayer(player.Id);

        _sut.LocalUnits.Count().ShouldBe(1);
        _sut.IsSquadStatusBarVisible.ShouldBeTrue();
        _sut.IsNextAvailableUnitVisible.ShouldBeTrue();
    }

    [Fact]
    public async Task SelectNextAvailableUnit_CyclesThroughTheSquadAndFocusesEachUnit()
    {
        var squad = SetUpSquadNavigation(PhaseNames.End, 2);
        _sut.CurrentState.ShouldBeOfType<EndState>();
        var focused = new List<IUnit>();
        _sut.FocusUnit = focused.Add;
        _sut.IsNextAvailableUnitVisible.ShouldBeTrue();

        await ((AsyncCommand)_sut.NextAvailableUnitCommand).ExecuteAsync();
        _sut.SelectedUnit.ShouldBe(squad[0]);
        _sut.IsRecordSheetExpanded.ShouldBeFalse();

        await _sut.SelectNextAvailableUnit();
        _sut.SelectedUnit.ShouldBe(squad[1]);
        _sut.IsRecordSheetExpanded.ShouldBeFalse();

        await _sut.SelectNextAvailableUnit();
        _sut.SelectedUnit.ShouldBe(squad[0]);
        focused.ShouldBe([squad[0], squad[1], squad[0]]);
        _sut.IsRecordSheetExpanded.ShouldBeFalse();
        _sut.IsRecordSheetPanelVisible.ShouldBeFalse();
    }

    [Fact]
    public async Task SquadBar_IsHidden_DuringARemotePlayersTurn()
    {
        SetUpSquadNavigation(PhaseNames.End);
        var remote = JoinPlayer("Opponent", "#00FF00", false);
        SetActivePlayer(remote.Id);
        _sut.CurrentState.IsActiveHumanPlayer().ShouldBeFalse();
        var focused = new List<IUnit>();
        _sut.FocusUnit = focused.Add;

        await _sut.SelectNextAvailableUnit();

        _sut.LocalUnits.ShouldBeEmpty();
        _sut.IsSquadStatusBarVisible.ShouldBeFalse();
        _sut.IsNextAvailableUnitVisible.ShouldBeFalse();
        _sut.SelectedUnit.ShouldBeNull();
        focused.ShouldBeEmpty();
    }

    [Fact]
    public void SquadBar_IsHidden_DuringALocalBotsTurn()
    {
        SetUpSquadNavigation(PhaseNames.End);
        var bot = new Player(Guid.NewGuid(), "Bot", PlayerControlType.Bot, "#00FF00");
        _game.JoinGameWithUnits(bot, [MechFactoryTests.CreateDummyMechData() with { Id = Guid.NewGuid() }], []);
        _game.HandleCommand(new JoinGameCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = bot.Id,
            PlayerName = bot.Name,
            Units = [MechFactoryTests.CreateDummyMechData() with { Id = Guid.NewGuid() }],
            Tint = bot.Tint,
            PilotAssignments = [],
            IdempotencyKey = Guid.NewGuid()
        });
        _game.LocalPlayers.ShouldContain(bot.Id);

        SetActivePlayer(bot.Id);

        _sut.LocalUnits.ShouldBeEmpty();
        _sut.IsSquadStatusBarVisible.ShouldBeFalse();
    }

    [Fact]
    public void LocalUnits_WithTwoLocalPlayers_ListsOnlyTheActivePlayersUnits()
    {
        var first = JoinPlayerWithUnit("Player1", "#FF0000", 2);
        var second = JoinPlayerWithUnit("Player2", "#00FF00");
        SetPhase(PhaseNames.End);

        SetActivePlayer(first.Id);
        _sut.LocalUnits.ShouldAllBe(unit => unit.Owner!.Id == first.Id);
        _sut.LocalUnits.Count().ShouldBe(2);

        SetActivePlayer(second.Id);
        _sut.LocalUnits.ShouldHaveSingleItem().Owner!.Id.ShouldBe(second.Id);
    }

    [Fact]
    public void LocalUnits_IsANewList_EachTimeItIsRead()
    {
        // The view rebuilds its tiles only when the bound value is a different object.
        SetUpSquadNavigation(PhaseNames.End, 2);

        _sut.LocalUnits.ShouldNotBeSameAs(_sut.LocalUnits);
    }

    [Fact]
    public async Task SelectNextAvailableUnit_WhenMovementHandlerLosesPermission_DoesNotFocusRejectedUnit()
    {
        var unit = SetUpSquadNavigation(PhaseNames.Movement).Single();
        var game = Substitute.For<IClientGame>();
        var alivePlayers = _game.AlivePlayers;
        game.Players.Returns(_game.Players);
        game.AlivePlayers.Returns(alivePlayers);
        game.LocalPlayers.Returns(_game.LocalPlayers);
        game.PhaseStepState.Returns(_game.PhaseStepState);
        game.TurnPhase.Returns(PhaseNames.Movement);
        game.BattleMap.Returns(_game.BattleMap);
        game.Commands.Returns(_game.Commands);
        game.TurnChanges.Returns(_game.TurnChanges);
        game.PhaseChanges.Returns(_game.PhaseChanges);
        game.PhaseStepChanges.Returns(_game.PhaseStepChanges);
        game.CanActivePlayerAct.Returns(true);
        _sut.Game = game;
        var state = new MovementState(MovementSession.Create(_sut, null, new MovementAttackCoordinator(_sut)));
        SetCurrentState(_sut, state);
        state.CanSelectUnit(unit).ShouldBeTrue();
        var focused = new List<IUnit>();
        _sut.FocusUnit = focused.Add;

        // Availability allows the candidate, but the real movement handler must
        // reject it if permission disappears before the selection is applied.
        game.CanActivePlayerAct.Returns(true, false);
        await _sut.SelectNextAvailableUnit();

        _sut.SelectedUnit.ShouldBeNull();
        state.CurrentMovementStep.ShouldBe(MovementStep.SelectingUnit);
        _sut.SelectedUnitHeatProjection.Unit.ShouldBeNull();
        _sut.IsRecordSheetExpanded.ShouldBeFalse();
        focused.ShouldBeEmpty();
    }

    [Fact]
    public async Task SelectNextAvailableUnit_SkipsShutdownAndOutOfCommissionUnits()
    {
        var squad = SetUpSquadNavigation(PhaseNames.End, 3);
        squad[0].Shutdown(new ShutdownData { Reason = ShutdownReason.Heat, Turn = 1 });
        squad[1].Parts[PartLocation.Head].BlowOff().ShouldBeTrue();
        squad[1].UpdateDestroyedStatus();
        squad[0].IsShutdown.ShouldBeTrue();
        squad[1].IsOutOfCommission.ShouldBeTrue();
        _sut.IsNextAvailableUnitVisible.ShouldBeTrue();
        var focused = new List<IUnit>();
        _sut.FocusUnit = focused.Add;

        await _sut.SelectNextAvailableUnit();

        _sut.SelectedUnit.ShouldBe(squad[2]);
        focused.ShouldHaveSingleItem().ShouldBe(squad[2]);
        _sut.IsRecordSheetExpanded.ShouldBeFalse();

        squad[2].Shutdown(new ShutdownData { Reason = ShutdownReason.Heat, Turn = 1 });
        _sut.IsNextAvailableUnitVisible.ShouldBeFalse();
        await _sut.SelectNextAvailableUnit();

        _sut.SelectedUnit.ShouldBe(squad[2]);
        focused.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("NoGame")]
    [InlineData("Idle")]
    [InlineData("EmptySquad")]
    public async Task SelectNextAvailableUnit_WithoutNavigableGameState_DoesNothing(string scenario)
    {
        if (scenario != "EmptySquad") SetUpSquadNavigation(PhaseNames.End);
        if (scenario == "NoGame") _sut.Game = null;
        else SetCurrentState(_sut, new IdleState());
        var focused = new List<IUnit>();
        _sut.FocusUnit = focused.Add;

        await _sut.SelectNextAvailableUnit();

        _sut.IsNextAvailableUnitVisible.ShouldBeFalse();
        _sut.SelectedUnit.ShouldBeNull();
        _sut.IsRecordSheetExpanded.ShouldBeFalse();
        focused.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(PhaseNames.Deployment)]
    [InlineData(PhaseNames.Movement)]
    [InlineData(PhaseNames.WeaponsAttack)]
    public async Task SelectNextAvailableUnit_WhenActivePlayerIsRemote_DoesNotNavigate(PhaseNames phase)
    {
        SetUpSquadNavigation(phase);
        var remote = new Player(Guid.NewGuid(), "Opponent", PlayerControlType.Human, "#00FF00");
        _game.HandleCommand(new JoinGameCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = remote.Id,
            PlayerName = remote.Name,
            Units = [MechFactoryTests.CreateDummyMechData()],
            Tint = remote.Tint,
            PilotAssignments = [],
            IdempotencyKey = Guid.NewGuid()
        });
        SetActivePlayerWithUnits(remote.Id, 1);
        _sut.CurrentState.CanHumanPlayerAct().ShouldBeFalse();
        _sut.CurrentState.IsActiveHumanPlayer().ShouldBeFalse();
        var focused = new List<IUnit>();
        _sut.FocusUnit = focused.Add;

        await _sut.SelectNextAvailableUnit();

        _sut.IsNextAvailableUnitVisible.ShouldBeFalse();
        _sut.SelectedUnit.ShouldBeNull();
        focused.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(PhaseNames.Deployment)]
    [InlineData(PhaseNames.Movement)]
    [InlineData(PhaseNames.WeaponsAttack)]
    public async Task SelectNextAvailableUnit_WhenCommandIsPending_DoesNotNavigate(PhaseNames phase)
    {
        var unit = SetUpSquadNavigation(phase).Single();
        var state = _sut.CurrentState;
        var command = new UpdatePlayerStatusCommand
        {
            GameOriginId = _game.Id,
            PlayerId = unit.Owner!.Id,
            PlayerStatus = PlayerStatus.Ready
        };
        var pendingCommand = _game.SetPlayerReady(command);
        pendingCommand.IsCompleted.ShouldBeFalse();
        state.CanHumanPlayerAct().ShouldBeFalse();
        state.IsActiveHumanPlayer().ShouldBeTrue();
        var focused = new List<IUnit>();
        _sut.FocusUnit = focused.Add;

        await _sut.SelectNextAvailableUnit();

        _sut.IsNextAvailableUnitVisible.ShouldBeFalse();
        _sut.SelectedUnit.ShouldBeNull();
        focused.ShouldBeEmpty();

        // Acknowledge the command so the test does not leave a timeout running.
        _game.HandleCommand(command with { GameOriginId = Guid.NewGuid(), IdempotencyKey = _idempotencyKey });
        (await pendingCommand).ShouldBeTrue();
    }

    [Fact]
    public async Task SelectNextAvailableUnit_SkipsANonFiringUnitThatSkippedItsWeaponsAttack()
    {
        // Arrange - a unit with destroyed sensors skips its weapons step and the server echoes it
        var squad = SetUpSquadNavigation(PhaseNames.WeaponsAttack, 2);
        squad[0].Deploy(new HexPosition(1, 1, HexDirection.Bottom), null);
        squad[1].Deploy(new HexPosition(2, 1, HexDirection.Bottom), null);
        var sensors = squad[0].GetAllComponents<Sensors>().First();
        sensors.Hit();
        sensors.Hit();
        squad[0].CanFireWeapons.ShouldBeFalse();
        _game.HandleCommand(new WeaponAttackDeclarationCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = squad[0].Owner!.Id,
            UnitId = squad[0].Id,
            WeaponTargets = []
        });

        // Act
        await _sut.SelectNextAvailableUnit();

        // Assert - the squad bar moves past the finished unit
        _sut.SelectedUnit.ShouldBe(squad[1]);
    }

    [Theory]
    [InlineData(PhaseNames.Deployment)]
    [InlineData(PhaseNames.Movement)]
    [InlineData(PhaseNames.WeaponsAttack)]
    public async Task SelectNextAvailableUnit_SkipsUnitsThatCompletedThePhase(PhaseNames phase)
    {
        var squad = SetUpSquadNavigation(phase, 2);
        var position = new HexPosition(1, 1, HexDirection.Bottom);
        squad[0].Deploy(position, null);
        if (phase != PhaseNames.Deployment)
            squad[1].Deploy(new HexPosition(2, 1, HexDirection.Bottom), null);
        if (phase == PhaseNames.Movement)
            squad[0].Move(MovementPath.CreateSingleSegmentPath(position), null, true);
        if (phase == PhaseNames.WeaponsAttack)
            squad[0].DeclareWeaponAttack([]);
        var focused = new List<IUnit>();
        _sut.FocusUnit = focused.Add;
        _sut.IsNextAvailableUnitVisible.ShouldBeTrue();

        await _sut.SelectNextAvailableUnit();

        _sut.SelectedUnit.ShouldBe(squad[1]);
        focused.ShouldHaveSingleItem().ShouldBe(squad[1]);
        _sut.IsRecordSheetExpanded.ShouldBeFalse();

        if (phase == PhaseNames.Deployment)
            squad[1].Deploy(new HexPosition(2, 1, HexDirection.Bottom), null);
        if (phase == PhaseNames.Movement)
            squad[1].Move(MovementPath.CreateSingleSegmentPath(squad[1].Position!), null, true);
        if (phase == PhaseNames.WeaponsAttack)
            squad[1].DeclareWeaponAttack([]);

        _sut.IsNextAvailableUnitVisible.ShouldBeFalse();
        await _sut.SelectNextAvailableUnit();
        focused.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData(PhaseNames.Deployment)]
    [InlineData(PhaseNames.Movement)]
    [InlineData(PhaseNames.WeaponsAttack)]
    public async Task SelectNextAvailableUnit_WithMultipleLocalPlayers_SelectsOnlyTheActiveOwnersUnit(PhaseNames phase)
    {
        var first = JoinPlayerWithUnit("First", "#FF0000");
        var active = JoinPlayerWithUnit("Active", "#00FF00");
        SetPhase(phase);
        SetActivePlayerWithUnits(active.Id, 1);
        var unit = _sut.LocalUnits.ShouldHaveSingleItem();
        unit.Owner!.Id.ShouldBe(active.Id);
        _game.LocalPlayers.ShouldContain(first.Id);
        _game.LocalPlayers.ShouldContain(active.Id);
        var focused = new List<IUnit>();
        _sut.FocusUnit = focused.Add;

        await _sut.SelectNextAvailableUnit();

        _sut.SelectedUnit.ShouldBe(unit);
        focused.ShouldHaveSingleItem().ShouldBe(unit);
        _sut.IsRecordSheetExpanded.ShouldBeFalse();
        _sut.IsRecordSheetPanelVisible.ShouldBeFalse();
    }

    [Fact]
    public async Task SelectNextAvailableUnit_DuringDeployment_DoesNotReplaceUnfinishedSelection()
    {
        var squad = SetUpSquadNavigation(PhaseNames.Deployment, 2);
        _sut.SelectedUnit = squad[0];
        var focused = new List<IUnit>();
        _sut.FocusUnit = focused.Add;

        await _sut.SelectNextAvailableUnit();

        _sut.SelectedUnit.ShouldBe(squad[0]);
        squad.ShouldAllBe(unit => !unit.IsDeployed);
        _sut.IsNextAvailableUnitVisible.ShouldBeFalse();
        focused.ShouldBeEmpty();
    }

    [Fact]
    public async Task SelectNextAvailableUnit_WhenMovementSelectionIsLocked_DoesNotSelectAnotherUnit()
    {
        var squad = SetUpSquadNavigation(PhaseNames.Movement, 2);
        var mech = squad[0].ShouldBeOfType<Mech>();
        mech.Deploy(new HexPosition(1, 1, HexDirection.Bottom), null);
        _sut.SelectedUnit = mech;
        var state = _sut.CurrentState.ShouldBeOfType<MovementState>();
        state.HandleMovementTypeSelection(MovementType.Walk);
        mech.Move(MovementPath.CreateSingleSegmentPath(mech.Position!, MovementType.Walk), null, false);
        mech.SetProne();
        state.ResumeMovementAfterFall(mech.Id);
        state.CanSelectUnit(squad[1]).ShouldBeFalse();
        mech.Shutdown(new ShutdownData { Reason = ShutdownReason.Heat, Turn = 1 });
        var focused = new List<IUnit>();
        _sut.FocusUnit = focused.Add;

        await _sut.SelectNextAvailableUnit();

        _sut.IsNextAvailableUnitVisible.ShouldBeFalse();
        _sut.SelectedUnit.ShouldBe(mech);
        state.CurrentMovementStep.ShouldBe(MovementStep.SelectingMovementType);
        squad[1].HasMoved.ShouldBeFalse();
        squad[1].IsShutdown.ShouldBeFalse();
        focused.ShouldBeEmpty();
    }

    [Fact]
    public async Task SelectNextAvailableUnit_WhenOnlySelectedMovementUnitIsAvailable_PreservesUnfinishedMovement()
    {
        var unit = SetUpSquadNavigation(PhaseNames.Movement).Single();
        unit.Deploy(new HexPosition(1, 1, HexDirection.Bottom), null);
        _sut.SelectedUnit = unit;
        var state = _sut.CurrentState.ShouldBeOfType<MovementState>();
        state.HandleMovementTypeSelection(MovementType.Walk);
        state.HandleHexSelection(_game.BattleMap!.GetHex(new HexCoordinates(1, 2))!);
        state.HandleFacingSelection(HexDirection.Bottom);
        state.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);
        var path = _sut.MovementPath;
        path.ShouldNotBeNull();
        var focused = new List<IUnit>();
        _sut.FocusUnit = focused.Add;

        await _sut.SelectNextAvailableUnit();

        _sut.SelectedUnit.ShouldBe(unit);
        state.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);
        _sut.MovementPath.ShouldBeSameAs(path);
        _sut.IsDirectionSelectorVisible.ShouldBeTrue();
        unit.HasMoved.ShouldBeFalse();
        focused.ShouldHaveSingleItem().ShouldBe(unit);
        _sut.IsRecordSheetExpanded.ShouldBeFalse();
        _commandPublisher.DidNotReceive().PublishCommand(Arg.Any<MoveUnitCommand>());
    }

    [Fact]
    public async Task SelectNextAvailableUnit_WhenOnlySelectedAttackerIsAvailable_PreservesUnfinishedAttack()
    {
        var unit = SetUpSquadNavigation(PhaseNames.WeaponsAttack).Single();
        unit.Deploy(new HexPosition(1, 1, HexDirection.Bottom), null);
        unit.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(), [1]).ShouldBeTrue();
        _sut.SelectedUnit = unit;
        var state = _sut.CurrentState.ShouldBeOfType<WeaponsAttackState>();
        state.CurrentStep.ShouldBe(WeaponsAttackStep.ActionSelection);
        var weapon = _sut.WeaponSelectionItems.ShouldHaveSingleItem();
        var focused = new List<IUnit>();
        _sut.FocusUnit = focused.Add;

        await _sut.SelectNextAvailableUnit();

        _sut.Attacker.ShouldBe(unit);
        _sut.SelectedUnit.ShouldBe(unit);
        state.CurrentStep.ShouldBe(WeaponsAttackStep.ActionSelection);
        _sut.WeaponSelectionItems.ShouldHaveSingleItem().ShouldBeSameAs(weapon);
        unit.HasDeclaredWeaponAttack.ShouldBeFalse();
        focused.ShouldHaveSingleItem().ShouldBe(unit);
        _sut.IsRecordSheetExpanded.ShouldBeFalse();
        _commandPublisher.DidNotReceive().PublishCommand(Arg.Any<WeaponAttackDeclarationCommand>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SelectNextAvailableUnit_DuringWeaponsConfigurationOrTargetSelection_DoesNotNavigate(bool selectingTarget)
    {
        var player = JoinPlayerWithUnit("Player1", "#FF0000");
        var enemyPlayer = JoinPlayerWithUnit("Player2", "#00FF00");
        _game.SetBattleMap(BattleMapFactory.GenerateMap(4, 5,
            new SingleTerrainGenerator(4, 5, new ClearTerrain())));
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayerWithUnits(player.Id, 1);
        var unit = _game.Players.Single(p => p.Id == player.Id).Units.Single();
        var enemy = _game.Players.Single(p => p.Id == enemyPlayer.Id).Units.Single();
        AssignConsciousPilot(unit);
        AssignConsciousPilot(enemy);
        unit.Deploy(new HexPosition(1, 1, HexDirection.Bottom), null);
        unit.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(), [1]).ShouldBeTrue();
        enemy.Deploy(new HexPosition(2, 1, HexDirection.Bottom), null);
        _localizationService.GetString("Action_TurnTorso").Returns("Rotate torso");
        _sut.SelectedUnit = unit;
        var state = _sut.CurrentState.ShouldBeOfType<WeaponsAttackState>();
        if (selectingTarget)
        {
            _sut.SelectedUnit = enemy;
        }
        else
        {
            _sut.AvailableActions.Single(action => action.Label == "Rotate torso").OnExecute();
        }
        var step = selectingTarget ? WeaponsAttackStep.TargetSelection : WeaponsAttackStep.WeaponsConfiguration;
        state.CurrentStep.ShouldBe(step);
        var selectedUnit = _sut.SelectedUnit;
        var focused = new List<IUnit>();
        _sut.FocusUnit = focused.Add;

        await _sut.SelectNextAvailableUnit();

        _sut.IsNextAvailableUnitVisible.ShouldBeFalse();
        _sut.SelectedUnit.ShouldBe(selectedUnit);
        _sut.Attacker.ShouldBe(unit);
        state.CurrentStep.ShouldBe(step);
        _sut.IsRecordSheetExpanded.ShouldBeFalse();
        focused.ShouldBeEmpty();
    }

    [Fact]
    public void OpeningCommandLog_ShouldCloseMapSettingsAndRecordSheet()
    {
        _sut.IsMapSettingsPanelVisible = true;
        _sut.IsRecordSheetExpanded = true;

        _sut.ToggleCommandLog();

        _sut.IsCommandLogExpanded.ShouldBeTrue();
        _sut.IsMapSettingsPanelVisible.ShouldBeFalse();
        _sut.IsRecordSheetExpanded.ShouldBeFalse();
        _sut.IsRecordSheetPanelVisible.ShouldBeFalse();
    }

    [Fact]
    public void OpeningMapSettings_ShouldCloseCommandLogAndRecordSheet()
    {
        _sut.IsCommandLogExpanded = true;
        _sut.IsRecordSheetExpanded = true;

        _sut.ToggleMapSettings();

        _sut.IsMapSettingsPanelVisible.ShouldBeTrue();
        _sut.IsCommandLogExpanded.ShouldBeFalse();
        _sut.IsRecordSheetExpanded.ShouldBeFalse();
        _sut.IsRecordSheetPanelVisible.ShouldBeFalse();
    }

    [Fact]
    public void OpeningRecordSheet_ShouldCloseUtilityPanels()
    {
        _sut.IsCommandLogExpanded = true;
        _sut.IsMapSettingsPanelVisible = true;

        _sut.IsRecordSheetExpanded = true;

        _sut.IsRecordSheetExpanded.ShouldBeTrue();
        _sut.IsCommandLogExpanded.ShouldBeFalse();
        _sut.IsMapSettingsPanelVisible.ShouldBeFalse();
    }

    private void OpenUtilityPanel(string panel)
    {
        switch (panel)
        {
            case "RecordSheet":
                _sut.IsRecordSheetExpanded = true;
                break;
            case "CommandLog":
                _sut.ToggleCommandLog();
                break;
            case "MapSettings":
                _sut.ToggleMapSettings();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(panel));
        }
    }

    [Theory]
    [InlineData("RecordSheet")]
    [InlineData("CommandLog")]
    [InlineData("MapSettings")]
    public void OpeningUtilityPanel_DuringMovementDirectionSelection_AllowsMovementToContinue(string panel)
    {
        var unit = SetUpSquadNavigation(PhaseNames.Movement).Single();
        unit.Deploy(new HexPosition(1, 1, HexDirection.Bottom), null);
        _sut.SelectedUnit = unit;
        var state = _sut.CurrentState.ShouldBeOfType<MovementState>();
        state.HandleMovementTypeSelection(MovementType.Walk);
        var targetHex = _game.BattleMap!.GetHex(new HexCoordinates(1, 2))!;
        _sut.HandleHexSelection(targetHex);
        state.CurrentMovementStep.ShouldBe(MovementStep.SelectingDirection);
        _sut.IsDirectionSelectorVisible.ShouldBeTrue();

        OpenUtilityPanel(panel);

        state.CurrentMovementStep.ShouldBe(MovementStep.SelectingDirection);
        _sut.IsDirectionSelectorVisible.ShouldBeTrue();
        _sut.SelectedUnit.ShouldBe(unit);
        unit.HasMoved.ShouldBeFalse();
        _commandPublisher.DidNotReceive().PublishCommand(Arg.Any<MoveUnitCommand>());

        state.HandleFacingSelection(HexDirection.Bottom);
        MoveUnitCommand? sentCommand = null;
        _commandPublisher.When(publisher => publisher.PublishCommand(Arg.Any<IGameCommand>()))
            .Do(callInfo =>
            {
                if (callInfo.Arg<IGameCommand>() is MoveUnitCommand command)
                    sentCommand = command;
            });
        _sut.HandlePlayerAction();

        state.CurrentMovementStep.ShouldBe(MovementStep.Completed);
        _commandPublisher.Received(1).PublishCommand(Arg.Is<MoveUnitCommand>(command =>
            command.UnitId == unit.Id && command.MovementType == MovementType.Walk &&
            command.MovementPath.Last().To.Coordinates.Q == 1 &&
            command.MovementPath.Last().To.Coordinates.R == 2));
        sentCommand.ShouldNotBeNull();
        _game.HandleCommand(sentCommand.Value with { GameOriginId = Guid.NewGuid() });
        unit.HasMoved.ShouldBeTrue();
    }

    private static WeaponAttackResolutionCommand CreateWeaponAttackResolution(
        IUnit attacker,
        IUnit target,
        Guid playerId,
        AttackResolutionData resolutionData) => new()
    {
        ResolutionId = Guid.NewGuid(),
        PlayerId = playerId,
        AttackerId = attacker.Id,
        TargetId = target.Id,
        WeaponData = new ComponentData
        {
            Type = MakaMekComponent.MediumLaser,
            Assignments = [new LocationSlotAssignment(PartLocation.LeftTorso, 1, 1)]
        },
        ResolutionData = resolutionData,
        GameOriginId = Guid.NewGuid()
    };

    private ClientGame CreateClientGame()
    {
        return new ClientGame(new TotalWarfareRulesProvider(),
            _mechFactory,
            _commandPublisher,
            Substitute.For<IToHitCalculator>(),
            Substitute.For<IPilotingSkillCalculator>(),
            Substitute.For<IConsciousnessCalculator>(),
            Substitute.For<IHeatEffectsCalculator>(),
            Substitute.For<IBattleValueCalculator>(),
            new PhysicalAttackEligibility(),
            Substitute.For<IPhysicalAttackCalculator>(),
            Substitute.For<IMovementAttackValidator>(),
            _mapFactory,
            _hashService,
            Substitute.For<ILogger<ClientGame>>());
    }

    private BattleMapViewModel CreateViewModel(ITerrainBitmaskService? terrainBitmaskService = null)
    {
        var dispatcherService = Substitute.For<IDispatcherService>();
        dispatcherService.RunOnUIThread(Arg.InvokeDelegate<Action>());
        dispatcherService.Scheduler.Returns(Scheduler.Immediate);

        return TestHelpers.BattleMapViewModelTestFactory.Create(
            Substitute.For<IImageService>(),
            Substitute.For<ITerrainAssetService>(),
            _localizationService,
            dispatcherService,
            Substitute.For<IRulesProvider>(),
            Substitute.For<IPlatformService>(),
            TestCombatUiStateFactory.Create(_localizationService),
            Substitute.For<ICommandPublisher>(),
            Substitute.For<ILogger<BattleMapViewModel>>(),
            terrainBitmaskService: terrainBitmaskService);
    }

    private BattleMapViewModel CreateViewModelWithConnectionStatus(BehaviorSubject<ConnectionStatus> subject)
    {
        var dispatcherService = Substitute.For<IDispatcherService>();
        dispatcherService.RunOnUIThread(Arg.InvokeDelegate<Action>());
        dispatcherService.Scheduler.Returns(Scheduler.Immediate);
        var commandPublisher = Substitute.For<ICommandPublisher>();
        commandPublisher.Adapter.ConnectionStatusChanges.Returns(subject);

        return TestHelpers.BattleMapViewModelTestFactory.Create(
            Substitute.For<IImageService>(),
            Substitute.For<ITerrainAssetService>(),
            _localizationService,
            dispatcherService,
            Substitute.For<IRulesProvider>(),
            Substitute.For<IPlatformService>(),
            TestCombatUiStateFactory.Create(_localizationService),
            commandPublisher,
            Substitute.For<ILogger<BattleMapViewModel>>());
    }

    [Fact]
    public async Task ConnectionStatus_WhenDegraded_ShowsBanner_AndWhenClosed_EndsGameAndNavigatesHome()
    {
        // Arrange
        var subject = new BehaviorSubject<ConnectionStatus>(ConnectionStatus.Connected);
        var sut = CreateViewModelWithConnectionStatus(subject);
        sut.Game = CreateClientGame();
        var navigationService = Substitute.For<INavigationService>();
        navigationService.AskForActionAsync(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<UiAction>())
            .Returns(ci => ((UiAction[])ci.Args()[2])[0]);
        sut.SetNavigationService(navigationService);
        sut.AttachHandlers();

        // Act - connection degrades, then closes
        subject.OnNext(ConnectionStatus.Reconnecting);
        sut.ConnectionStatus.IsConnectionDegraded.ShouldBeTrue();
        sut.IsConnectionBannerVisible.ShouldBeTrue();
        subject.OnNext(ConnectionStatus.Closed);

        // Assert - the transport-closed flow ends the game synchronously
        sut.IsGameOver.ShouldBeTrue();
        sut.GameEndReason.ShouldBe(GameEndReason.HostDisconnected);
        sut.IsConnectionBannerVisible.ShouldBeTrue();

        // Wait for the async dialog flow to dispose the game and navigate home
        await WaitForAsync(() => sut.Game == null);
        await navigationService.Received(1).NavigateToRootAsync();
    }

    [Fact]
    public void ConnectionStatus_WhenClosed_IgnoresGameEndedCommand()
    {
        // Arrange - no navigation service so the (fire-and-forget) interruption dialog
        // faults without disposing the game, keeping the transport-closed state intact
        var subject = new BehaviorSubject<ConnectionStatus>(ConnectionStatus.Connected);
        var sut = CreateViewModelWithConnectionStatus(subject);
        sut.Game = CreateClientGame();
        sut.AttachHandlers();

        // Act - transport closes first
        subject.OnNext(ConnectionStatus.Closed);
        sut.IsGameOver.ShouldBeTrue();

        // A game-ended command arrives after the transport already closed
        sut.Game.HandleCommand(new GameEndedCommand
        {
            GameOriginId = Guid.NewGuid(),
            Reason = GameEndReason.Victory
        });

        // Assert - the transport-closed outcome wins; no second end is processed
        sut.GameEndReason.ShouldBe(GameEndReason.HostDisconnected);
        sut.Game.ShouldNotBeNull();
    }


    [Fact]
    public void DetachHandlers_ShouldStopProcessingCommands()
    {
        // Arrange - verify commands are processed initially
        _sut.CommandLog.ShouldBeEmpty();
        var command = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Test",
            Units = [],
            Tint = "#FF0000",
            GameOriginId = Guid.NewGuid(),
            PilotAssignments = []
        };
        _game.HandleCommand(command);
        _sut.CommandLog.ShouldNotBeEmpty();

        // Act
        _sut.DetachHandlers();
        var logCount = _sut.CommandLog.Count;

        // Send another command
        var command2 = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Test2",
            Units = [],
            Tint = "#00FF00",
            GameOriginId = Guid.NewGuid(),
            PilotAssignments = []
        };
        _game.HandleCommand(command2);

        // Assert - command log should not have grown
        _sut.CommandLog.Count.ShouldBe(logCount);
    }

    [Fact]
    public void AttachHandlers_RestoresGameAndCommandSubscriptions_AfterDetach()
    {
        // Arrange
        _localizationService.GetString("Phase_Movement").Returns("Movement");
        var player = new Player(Guid.NewGuid(), "Player1", PlayerControlType.Human);
        var game = CreateClientGame();
        game.SetBattleMap(BattleMapFactory.GenerateMap(2, 2,
            new SingleTerrainGenerator(2, 2, new ClearTerrain())));
        _sut.Game = game;
        game.JoinGameWithUnits(player, [MechFactoryTests.CreateDummyMechData()], []);
        game.HandleCommand(new JoinGameCommand
        {
            PlayerId = player.Id,
            Units = [MechFactoryTests.CreateDummyMechData()],
            PlayerName = player.Name,
            GameOriginId = Guid.NewGuid(),
            Tint = "#FF0000",
            PilotAssignments = [],
            IdempotencyKey = _idempotencyKey
        });

        // Act - detach (e.g. view recreated by navigation), then handle a phase change
        _sut.DetachHandlers();
        game.HandleCommand(new ChangePhaseCommand
        {
            Phase = PhaseNames.Movement,
            GameOriginId = Guid.NewGuid()
        });
        var logCountWhileDetached = _sut.CommandLog.Count;

        // Re-attach (AttachHandlers must restore the subscriptions)
        _sut.AttachHandlers();

        // Assert - current game state is picked up again...
        _sut.TurnPhaseName.ShouldBe("Movement");

        // ...and new commands are processed and logged again
        game.HandleCommand(new ChangeActivePlayerCommand
        {
            PlayerId = player.Id,
            GameOriginId = Guid.NewGuid(),
            UnitsToPlay = 1
        });
        _sut.ActivePlayerName.ShouldBe("Player1");
        _sut.ActionInfoLabel.ShouldBe("Select unit to move");
        _sut.CommandLog.Count.ShouldBeGreaterThan(logCountWhileDetached);
    }

    [Fact]
    public void Dispose_ShouldDisposeGame()
    {
        // Arrange
        _game.IsDisposed.ShouldBeFalse();

        // Act
        _sut.Dispose();

        // Assert
        _game.IsDisposed.ShouldBeTrue();
    }

    [Fact]
    public async Task Dispose_ShouldStopHosting()
    {
        _sut.Dispose();

        await _gameManager.Received(1).StopHosting();
    }

    [Fact]
    public async Task NavigateToEndGame_WithVictoryReason_ShouldInitializeEndGameViewModel()
    {
        // Arrange
        var game = CreateClientGame();
        game.SetBattleMap(BattleMapFactory.GenerateMap(2, 2, new SingleTerrainGenerator(2, 2, new ClearTerrain())));
        _sut.Game = game;
        var navigationService = Substitute.For<INavigationService>();
        var endGameViewModel = new EndGameViewModel(_localizationService, _mechFactory,
            Substitute.For<IBattleValueCalculator>(), Substitute.For<IImageService>());
        navigationService.GetNewViewModelAsync<EndGameViewModel>().Returns(endGameViewModel);
        _sut.SetNavigationService(navigationService);

        var gameEndedCommand = new GameEndedCommand
        {
            GameOriginId = Guid.NewGuid(),
            Reason = GameEndReason.Victory
        };

        // Act
        game.HandleCommand(gameEndedCommand);
        await _sut.NavigateToEndGame();

        // Assert
        // Verify that the EndGameViewModel was initialized with the game
        endGameViewModel.Players.ShouldNotBeNull();
    }

    [Fact]
    public async Task Victory_WhenTheLocalPlayerHasNoAliveUnits_ShowsEndGameActionAndOpensResults()
    {
        // Arrange - a defeated local player and a remote opponent that still holds the field.
        var navigationService = Substitute.For<INavigationService>();
        var endGameViewModel = ArrangeDefeatedLocalVictory(navigationService);

        // Act - the real command order: phase change, victory, then the end-phase start.
        RunVictoryEndPhase();

        // Assert - the defeated client gets the End Game action without a phase step.
        _sut.CurrentState.ShouldBeOfType<EndState>();
        _sut.IsLocalPlayerTurn.ShouldBeFalse();
        _sut.IsPlayerActionButtonVisible.ShouldBeTrue();
        _sut.PlayerActionLabel.ShouldBe("End Game");

        _sut.HandlePlayerAction();
        await WaitForAsync(() => NavigatedToResults(navigationService));

        endGameViewModel.Players.Count.ShouldBe(2);
        endGameViewModel.Players.Single(player => player.IsVictor).Name.ShouldBe("Winner");
        _commandPublisher.DidNotReceive().PublishCommand(Arg.Any<TurnEndedCommand>());
    }

    [Fact]
    public async Task Victory_WhenNoPlayerHasAliveUnits_OpensDrawResults()
    {
        // Arrange - both sides wiped out, so the client has no local alive player and no step.
        var navigationService = Substitute.For<INavigationService>();
        var endGameViewModel = ArrangeDefeatedLocalVictory(navigationService);
        _game.Players.Single(player => player.Name == "Winner").Units.Single().MarkDestroyed();

        // Act
        RunVictoryEndPhase();

        // Assert
        _sut.CurrentState.ShouldBeOfType<EndState>();
        _sut.IsPlayerActionButtonVisible.ShouldBeTrue();

        _sut.HandlePlayerAction();
        await WaitForAsync(() => NavigatedToResults(navigationService));

        endGameViewModel.Players.Count.ShouldBe(2);
        endGameViewModel.Players.ShouldNotContain(player => player.IsVictor);
        _commandPublisher.DidNotReceive().PublishCommand(Arg.Any<TurnEndedCommand>());
    }

    [Fact]
    public async Task Victory_WhenTheLocalPlayerSurvives_ShowsEndGameActionAndOpensResults()
    {
        // Arrange - the local player is the winner, so the client also has an active End step.
        _localizationService.GetString("EndPhase_EndGameLabel").Returns("End Game");
        var winner = JoinPlayerWithUnit("Winner", "#FF0000");
        JoinRemotePlayerWithUnit("Loser", "#00FF00");
        _commandPublisher.ClearReceivedCalls();
        _game.Players.Single(player => player.Name == "Loser").Units.Single().MarkDestroyed();

        var navigationService = Substitute.For<INavigationService>();
        var endGameViewModel = new EndGameViewModel(_localizationService, _mechFactory,
            Substitute.For<IBattleValueCalculator>(), Substitute.For<IImageService>());
        navigationService.GetNewViewModelAsync<EndGameViewModel>().Returns(endGameViewModel);
        _sut.SetNavigationService(navigationService);

        // Act
        RunVictoryEndPhase();

        // Assert
        _sut.CurrentState.ShouldBeOfType<EndState>();
        _sut.IsLocalPlayerTurn.ShouldBeTrue();
        _sut.IsPlayerActionButtonVisible.ShouldBeTrue();
        _sut.PlayerActionLabel.ShouldBe("End Game");

        _sut.HandlePlayerAction();
        await WaitForAsync(() => NavigatedToResults(navigationService));

        endGameViewModel.Players.Single(player => player.IsVictor).Name.ShouldBe(winner.Name);
        _commandPublisher.DidNotReceive().PublishCommand(Arg.Any<TurnEndedCommand>());
    }

    [Fact]
    public void Victory_WhileThePresentationCatchesUp_ShowsEndGameActionAfterTheCatchUp()
    {
        // Arrange - a phase animation holds the end-of-game commands back.
        var navigationService = Substitute.For<INavigationService>();
        ArrangeDefeatedLocalVictory(navigationService);

        _sut.NotifyPhaseAnimationStarted(TimeSpan.FromSeconds(5));

        // Act
        RunVictoryEndPhase();

        // Assert - the action is not offered for a phase the player cannot see yet.
        _sut.IsPresentationCatchingUp.ShouldBeTrue();
        _sut.CurrentState.ShouldNotBeOfType<EndState>();
        _sut.IsPlayerActionButtonVisible.ShouldBeFalse();

        _sut.ExpirePhaseAnimationDeadline();

        _sut.IsPresentationCatchingUp.ShouldBeFalse();
        _sut.CurrentState.ShouldBeOfType<EndState>();
        _sut.IsPlayerActionButtonVisible.ShouldBeTrue();
    }

    [Fact]
    public async Task EndPhase_WithTheLocalPlayerAsActivePlayer_SendsTurnEndedOnPlayerAction()
    {
        // Arrange - a running game, so the ordinary end-turn action still owns the button.
        var player = JoinPlayerWithUnit("Player", "#FF0000");
        SetPhase(PhaseNames.End);
        _game.HandleCommand(new StartPhaseCommand
        {
            GameOriginId = Guid.NewGuid(),
            Phase = PhaseNames.End
        });

        _sut.CurrentState.ShouldBeOfType<EndState>();
        _sut.IsPlayerActionButtonVisible.ShouldBeTrue();

        // Act
        _sut.HandlePlayerAction();

        // Assert
        await WaitForAsync(() => _commandPublisher.ReceivedCalls().Any(call =>
            call.GetMethodInfo().Name == nameof(ICommandPublisher.PublishCommand)
            && call.GetArguments().OfType<IGameCommand>().Any(command => command is TurnEndedCommand)));
        _commandPublisher.Received(1).PublishCommand(Arg.Is<TurnEndedCommand>(command =>
            command.PlayerId == player.Id));
    }

    [Fact]
    public async Task Victory_WhenTheWinnerNavigatedFirst_StillLetsTheDefeatedClientOpenResults()
    {
        // Arrange - the winner's client reaches its results screen first.
        var winnerGame = CreateClientGame();
        var winnerViewModel = CreateViewModel();
        winnerViewModel.Game = winnerGame;
        var winnerNavigation = Substitute.For<INavigationService>();
        var winnerResults = new EndGameViewModel(_localizationService, _mechFactory,
            Substitute.For<IBattleValueCalculator>(), Substitute.For<IImageService>());
        winnerNavigation.GetNewViewModelAsync<EndGameViewModel>().Returns(winnerResults);
        winnerViewModel.SetNavigationService(winnerNavigation);

        var winner = new Player(Guid.NewGuid(), "Winner", PlayerControlType.Human, "#00FF00");
        _ = winnerGame.JoinGameWithUnits(winner, [], []);
        winnerGame.HandleCommand(new JoinGameCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = winner.Id,
            PlayerName = winner.Name,
            Tint = winner.Tint,
            Units = [MechFactoryTests.CreateDummyMechData() with { Id = Guid.NewGuid() }],
            PilotAssignments = []
        });
        JoinRemotePlayerWithUnit(winnerGame, "Loser", "#FF0000");
        winnerGame.Players.Single(player => player.Name == "Loser").Units.Single().MarkDestroyed();
        winnerGame.HandleCommand(new ChangePhaseCommand { GameOriginId = Guid.NewGuid(), Phase = PhaseNames.End });
        winnerGame.HandleCommand(new GameEndedCommand { GameOriginId = Guid.NewGuid(), Reason = GameEndReason.Victory });
        winnerGame.HandleCommand(new StartPhaseCommand { GameOriginId = Guid.NewGuid(), Phase = PhaseNames.End });

        await winnerViewModel.NavigateToEndGame();
        NavigatedToResults(winnerNavigation).ShouldBeTrue();

        // Act - the defeated client opens its own results afterwards.
        var navigationService = Substitute.For<INavigationService>();
        var endGameViewModel = ArrangeDefeatedLocalVictory(navigationService);
        RunVictoryEndPhase();

        _sut.HandlePlayerAction();
        await WaitForAsync(() => NavigatedToResults(navigationService));

        // Assert
        endGameViewModel.Players.Single(player => player.IsVictor).Name.ShouldBe(winner.Name);
        _commandPublisher.DidNotReceive().PublishCommand(Arg.Any<TurnEndedCommand>());
    }

    private EndGameViewModel ArrangeDefeatedLocalVictory(INavigationService navigationService)
    {
        _localizationService.GetString("EndPhase_EndGameLabel").Returns("End Game");
        var loser = JoinPlayerWithUnit("Loser", "#FF0000");
        JoinRemotePlayerWithUnit("Winner", "#00FF00");
        _commandPublisher.ClearReceivedCalls();
        _game.Players.Single(player => player.Id == loser.Id).Units.Single().MarkDestroyed();

        var endGameViewModel = new EndGameViewModel(_localizationService, _mechFactory,
            Substitute.For<IBattleValueCalculator>(), Substitute.For<IImageService>());
        navigationService.GetNewViewModelAsync<EndGameViewModel>().Returns(endGameViewModel);
        _sut.SetNavigationService(navigationService);
        return endGameViewModel;
    }

    private void RunVictoryEndPhase()
    {
        SetPhase(PhaseNames.End);
        _game.HandleCommand(new GameEndedCommand
        {
            GameOriginId = Guid.NewGuid(),
            Reason = GameEndReason.Victory
        });
        _game.HandleCommand(new StartPhaseCommand
        {
            GameOriginId = Guid.NewGuid(),
            Phase = PhaseNames.End
        });
    }

    private static bool NavigatedToResults(INavigationService navigationService) =>
        navigationService.ReceivedCalls().Any(call =>
            call.GetMethodInfo().Name == nameof(INavigationService.NavigateToViewModelAsync));

    [Fact]
    public void CanExport_DependsOnBuildConfiguration()
    {
#if DEBUG
        _sut.CanExportPdf.ShouldBeTrue();
#else
        _sut.CanExportPdf.ShouldBeFalse();
#endif
    }

    [Fact]
    public void FocusUnit_ForwardsToSquadNavigation()
    {
        Action<IUnit> callback = _ => { };

        _sut.FocusUnit = callback;

        _sut.FocusUnit.ShouldBeSameAs(callback);
    }

    [Fact]
    public void CaptureMap_ForwardsToMapExport()
    {
        Func<Task<(byte[] PngBytes, int WidthPixels, int HeightPixels)>> callback =
            () => Task.FromResult((Array.Empty<byte>(), 1, 1));

        _sut.CaptureMap = callback;

        _sut.CaptureMap.ShouldBeSameAs(callback);
    }

    [Fact]
    public void CenterMap_ForwardsToMapExport()
    {
        Action callback = () => { };

        _sut.CenterMap = callback;

        _sut.CenterMap.ShouldBeSameAs(callback);
    }

    [Fact]
    public async Task ExportMapToPdfCommand_DoesNothing_WhenCaptureMapIsNull()
    {
        var pdfService = Substitute.For<IPdfExportService>();
        var fileService = Substitute.For<IFileService>();
        var sut = TestHelpers.BattleMapViewModelTestFactory.Create(
            Substitute.For<IImageService>(),
            Substitute.For<ITerrainAssetService>(),
            _localizationService,
            Substitute.For<IDispatcherService>(),
            Substitute.For<IRulesProvider>(),
            Substitute.For<IPlatformService>(),
            TestCombatUiStateFactory.Create(_localizationService),
            Substitute.For<ICommandPublisher>(),
            Substitute.For<ILogger<BattleMapViewModel>>(),
            pdfService,
            fileService);

        await sut.ExportMapToPdfCommand.ExecuteAsync();

        await pdfService.DidNotReceive().GeneratePdfFromPngAsync(Arg.Any<byte[]>(), Arg.Any<int>(), Arg.Any<int>());
        await fileService.DidNotReceive().SaveBinaryFile(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<byte[]>(), Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public async Task ExportMapToPdfCommand_DoesNothing_WhenPdfExportServiceIsNull()
    {
        var fileService = Substitute.For<IFileService>();
        var sut = TestHelpers.BattleMapViewModelTestFactory.Create(
            Substitute.For<IImageService>(),
            Substitute.For<ITerrainAssetService>(),
            _localizationService,
            Substitute.For<IDispatcherService>(),
            Substitute.For<IRulesProvider>(),
            Substitute.For<IPlatformService>(),
            TestCombatUiStateFactory.Create(_localizationService),
            Substitute.For<ICommandPublisher>(),
            Substitute.For<ILogger<BattleMapViewModel>>(),
            null,
            fileService);
        sut.CaptureMap = () => Task.FromResult((new byte[] { 1 }, 100, 100));

        await sut.ExportMapToPdfCommand.ExecuteAsync();

        await fileService.DidNotReceive().SaveBinaryFile(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<byte[]>(), Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public async Task ExportMapToPdfCommand_DoesNothing_WhenFileServiceIsNull()
    {
        var pdfService = Substitute.For<IPdfExportService>();
        var sut = TestHelpers.BattleMapViewModelTestFactory.Create(
            Substitute.For<IImageService>(),
            Substitute.For<ITerrainAssetService>(),
            _localizationService,
            Substitute.For<IDispatcherService>(),
            Substitute.For<IRulesProvider>(),
            Substitute.For<IPlatformService>(),
            TestCombatUiStateFactory.Create(_localizationService),
            Substitute.For<ICommandPublisher>(),
            Substitute.For<ILogger<BattleMapViewModel>>(),
            pdfService);
        sut.CaptureMap = () => Task.FromResult((new byte[] { 1 }, 100, 100));

        await sut.ExportMapToPdfCommand.ExecuteAsync();

        await pdfService.DidNotReceive().GeneratePdfFromPngAsync(Arg.Any<byte[]>(), Arg.Any<int>(), Arg.Any<int>());
    }

    [Fact]
    public async Task ExportMapToPdfCommand_DoesNothing_WhenPngBytesAreEmpty()
    {
        var pdfService = Substitute.For<IPdfExportService>();
        var fileService = Substitute.For<IFileService>();
        var sut = TestHelpers.BattleMapViewModelTestFactory.Create(
            Substitute.For<IImageService>(),
            Substitute.For<ITerrainAssetService>(),
            _localizationService,
            Substitute.For<IDispatcherService>(),
            Substitute.For<IRulesProvider>(),
            Substitute.For<IPlatformService>(),
            TestCombatUiStateFactory.Create(_localizationService),
            Substitute.For<ICommandPublisher>(),
            Substitute.For<ILogger<BattleMapViewModel>>(),
            pdfService,
            fileService);
        sut.CaptureMap = () => Task.FromResult((Array.Empty<byte>(), 100, 100));

        await sut.ExportMapToPdfCommand.ExecuteAsync();

        await pdfService.DidNotReceive().GeneratePdfFromPngAsync(Arg.Any<byte[]>(), Arg.Any<int>(), Arg.Any<int>());
    }

    [Fact]
    public async Task ExportMapToPdfCommand_ExportsPdf_WhenCaptureSucceeds()
    {
        var pngBytes = new byte[] { 1, 2, 3 };
        var pdfBytes = new byte[] { 4, 5, 6 };
        var pdfService = Substitute.For<IPdfExportService>();
        pdfService.GeneratePdfFromPngAsync(pngBytes, 150, 225).Returns(pdfBytes);
        var fileService = Substitute.For<IFileService>();
        var sut = TestHelpers.BattleMapViewModelTestFactory.Create(
            Substitute.For<IImageService>(),
            Substitute.For<ITerrainAssetService>(),
            _localizationService,
            Substitute.For<IDispatcherService>(),
            Substitute.For<IRulesProvider>(),
            Substitute.For<IPlatformService>(),
            TestCombatUiStateFactory.Create(_localizationService),
            Substitute.For<ICommandPublisher>(),
            Substitute.For<ILogger<BattleMapViewModel>>(),
            pdfService,
            fileService);
        sut.CaptureMap = () => Task.FromResult((pngBytes, 200, 300));

        await sut.ExportMapToPdfCommand.ExecuteAsync();

        await pdfService.Received(1).GeneratePdfFromPngAsync(pngBytes, 150, 225);
        await fileService.Received(1).SaveBinaryFile(
            Arg.Any<string>(),
            "map.pdf",
            pdfBytes,
            "pdf",
            "PDF files");
    }

    [Fact]
    public async Task ExportMapToPdfCommand_LogsError_WhenCaptureThrows()
    {
        var pdfService = Substitute.For<IPdfExportService>();
        var fileService = Substitute.For<IFileService>();
        var sut = TestHelpers.BattleMapViewModelTestFactory.Create(
            Substitute.For<IImageService>(),
            Substitute.For<ITerrainAssetService>(),
            _localizationService,
            Substitute.For<IDispatcherService>(),
            Substitute.For<IRulesProvider>(),
            Substitute.For<IPlatformService>(),
            TestCombatUiStateFactory.Create(_localizationService),
            Substitute.For<ICommandPublisher>(),
            Substitute.For<ILogger<BattleMapViewModel>>(),
            pdfService,
            fileService);
        sut.Game = _game;
        sut.CaptureMap = () => throw new InvalidOperationException("capture failed");

        await sut.ExportMapToPdfCommand.ExecuteAsync();

        _game.Logger.Received(1).Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Any<Arg.AnyType>(),
            Arg.Any<Exception>(),
            Arg.Any<Func<Arg.AnyType, Exception?, string>>());
    }

    [Fact]
    public void SelectHexAt_WithValidHex_RoutesSelectionToCurrentState()
    {
        // Arrange
        var game = CreateClientGame();
        game.SetBattleMap(BattleMapFactory.GenerateMap(3, 3, new SingleTerrainGenerator(3, 3, new ClearTerrain())));
        _sut.Game = game;
        var mockState = Substitute.For<IUiState>();
        SetCurrentState(_sut, mockState);
        var coords = new HexCoordinates(2, 2);
        var x = coords.H + HexCoordinatesPixelExtensions.HexWidth / 2;
        var y = coords.V + HexCoordinatesPixelExtensions.HexHeight / 2;

        // Act
        _sut.SelectHexAt(x, y);

        // Assert
        mockState.Received(1).HandleHexSelection(game.BattleMap!.GetHex(coords)!);
    }

    [Fact]
    public void SelectHexAt_WithPixelOutsideMap_DoesNotRouteSelection()
    {
        // Arrange
        var game = CreateClientGame();
        game.SetBattleMap(BattleMapFactory.GenerateMap(3, 3, new SingleTerrainGenerator(3, 3, new ClearTerrain())));
        _sut.Game = game;
        var mockState = Substitute.For<IUiState>();
        SetCurrentState(_sut, mockState);

        // Act
        _sut.SelectHexAt(1_000_000, 1_000_000);

        // Assert
        mockState.DidNotReceive().HandleHexSelection(Arg.Any<Hex>());
    }

    [Fact]
    public void SelectHexAt_WithNullGame_DoesNotThrowAndDoesNotRouteSelection()
    {
        // Arrange
        _sut.Game = null;
        var mockState = Substitute.For<IUiState>();
        SetCurrentState(_sut, mockState);

        // Act & Assert
        Should.NotThrow(() => _sut.SelectHexAt(10, 10));
        mockState.DidNotReceive().HandleHexSelection(Arg.Any<Hex>());
    }

    [Fact]
    public void CenterMapCommand_InvokesAssignedCallback()
    {
        // Arrange
        var called = false;
        _sut.CenterMap = () => called = true;

        // Act
        _sut.CenterMapCommand.Execute(null);

        // Assert
        called.ShouldBeTrue();
    }

    [Fact]
    public void CenterMapCommand_WithoutCallback_DoesNotThrow()
    {
        // Act & Assert
        Should.NotThrow(() => _sut.CenterMapCommand.Execute(null));
    }

    [Fact]
    public void PhysicalAttackDeclarationProperties_WithoutAPhysicalAttackState_ReportNoDeclaration()
    {
        _sut.CurrentState.ShouldNotBeOfType<PhysicalAttackState>();

        _sut.PhysicalAttackOptions.ShouldBeEmpty();
        _sut.PhysicalAttackTarget.ShouldBeNull();
        _sut.IsPhysicalAttackDeclarationVisible.ShouldBeFalse();

        Should.NotThrow(() => _sut.ClosePhysicalAttackDeclarationCommand());
    }

    [Fact]
    public void PhysicalAttackDeclaration_TracksTheCurrentStateAndCanBeClosed()
    {
        _localizationService.GetString("PhysicalAttackType_Punch").Returns("Punch");
        _localizationService.GetString("PhysicalAttackType_Kick").Returns("Kick");
        _sut.PhysicalAttackOptions.ShouldBeEmpty();
        var enemyPlayer = JoinPlayerWithUnit("Enemy", "#00FF00");
        var squad = SetUpSquadNavigation(PhaseNames.PhysicalAttack);
        var enemy = _sut.Units.First(unit => unit.Owner!.Id == enemyPlayer.Id);
        squad[0].Deploy(new HexPosition(2, 3, HexDirection.Top), null);
        enemy.Deploy(new HexPosition(2, 2, HexDirection.Bottom), null);
        var state = _sut.CurrentState.ShouldBeOfType<PhysicalAttackState>();

        state.HandleHexSelection(new Hex(squad[0].Position!.Coordinates));
        state.HandleHexSelection(new Hex(enemy.Position!.Coordinates));

        _sut.PhysicalAttackOptions.ShouldNotBeEmpty();
        _sut.PhysicalAttackTarget.ShouldBe(enemy);
        _sut.IsPhysicalAttackDeclarationVisible.ShouldBeTrue();

        _sut.ClosePhysicalAttackDeclarationCommand();

        _sut.IsPhysicalAttackDeclarationVisible.ShouldBeFalse();
        _sut.PhysicalAttackOptions.ShouldBeEmpty();
        _sut.PhysicalAttackTarget.ShouldBeNull();
        state.SelectedTarget.ShouldBeNull();
        state.CurrentStep.ShouldBe(PhysicalAttackStep.TargetSelection);
        state.Attacker.ShouldBe(squad[0]);
    }

    [Fact]
    public async Task SelectNextAvailableUnit_InPhysicalAttackPhase_SkipsUnitsThatAlreadyDeclared()
    {
        var enemyPlayer = JoinPlayerWithUnit("Enemy", "#00FF00");
        var squad = SetUpSquadNavigation(PhaseNames.PhysicalAttack);
        var enemy = _sut.Units.First(unit => unit.Owner!.Id == enemyPlayer.Id);
        squad[0].Deploy(new HexPosition(2, 3, HexDirection.Top), null);
        enemy.Deploy(new HexPosition(2, 2, HexDirection.Bottom), null);
        var focused = new List<IUnit>();
        _sut.FocusUnit = focused.Add;
        _sut.IsNextAvailableUnitVisible.ShouldBeTrue();

        await _sut.SelectNextAvailableUnit();

        _sut.SelectedUnit.ShouldBe(squad[0]);
        focused.ShouldHaveSingleItem().ShouldBe(squad[0]);

        squad[0].DeclarePhysicalAttack(new PhysicalAttackDeclarationData
        {
            AttackType = PhysicalAttackType.Punch,
            AttackerLimbs = [PartLocation.LeftArm],
            TargetId = enemy.Id
        });
        _sut.IsNextAvailableUnitVisible.ShouldBeFalse();

        await _sut.SelectNextAvailableUnit();

        focused.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task SelectNextAvailableUnit_InPhysicalAttackTargetSelection_FocusesTheAttacker()
    {
        var enemyPlayer = JoinPlayerWithUnit("Enemy", "#00FF00");
        var squad = SetUpSquadNavigation(PhaseNames.PhysicalAttack);
        var enemy = _sut.Units.First(unit => unit.Owner!.Id == enemyPlayer.Id);
        squad[0].Deploy(new HexPosition(2, 3, HexDirection.Top), null);
        enemy.Deploy(new HexPosition(2, 2, HexDirection.Bottom), null);
        var state = _sut.CurrentState.ShouldBeOfType<PhysicalAttackState>();
        state.HandleHexSelection(new Hex(squad[0].Position!.Coordinates));
        state.CurrentStep.ShouldBe(PhysicalAttackStep.TargetSelection);
        var focused = new List<IUnit>();
        _sut.FocusUnit = focused.Add;

        await _sut.SelectNextAvailableUnit();

        _sut.IsNextAvailableUnitVisible.ShouldBeTrue();
        _sut.SelectedUnit.ShouldBe(squad[0]);
        focused.ShouldHaveSingleItem().ShouldBe(squad[0]);
    }

    [Fact]
    public void IsNextAvailableUnitVisible_IsFalse_DuringPhysicalAttackDeclaration()
    {
        _localizationService.GetString("PhysicalAttackType_Punch").Returns("Punch");
        _localizationService.GetString("PhysicalAttackType_Kick").Returns("Kick");
        var enemyPlayer = JoinPlayerWithUnit("Enemy", "#00FF00");
        var squad = SetUpSquadNavigation(PhaseNames.PhysicalAttack);
        var enemy = _sut.Units.First(unit => unit.Owner!.Id == enemyPlayer.Id);
        squad[0].Deploy(new HexPosition(2, 3, HexDirection.Top), null);
        enemy.Deploy(new HexPosition(2, 2, HexDirection.Bottom), null);
        var state = _sut.CurrentState.ShouldBeOfType<PhysicalAttackState>();
        state.HandleHexSelection(new Hex(squad[0].Position!.Coordinates));
        state.HandleHexSelection(new Hex(enemy.Position!.Coordinates));
        state.CurrentStep.ShouldBe(PhysicalAttackStep.Declaration);

        _sut.IsNextAvailableUnitVisible.ShouldBeFalse();
    }

    [Fact]
    public async Task SelectNextAvailableUnit_DuringInitiative_DoesNotNavigate()
    {
        var squad = SetUpSquadNavigation(PhaseNames.Initiative);
        squad.ShouldHaveSingleItem();
        _sut.CurrentState.ShouldBeOfType<InitiativeState>();
        var focused = new List<IUnit>();
        _sut.FocusUnit = focused.Add;
        _sut.IsNextAvailableUnitVisible.ShouldBeFalse();

        await _sut.SelectNextAvailableUnit();

        _sut.SelectedUnit.ShouldBeNull();
        focused.ShouldBeEmpty();
    }

    private static async Task WaitForAsync(Func<bool> condition, int timeoutMs = 2000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition())
        {
            if (DateTime.UtcNow >= deadline)
            {
                throw new TimeoutException("Condition was not met in time");
            }

            await Task.Delay(10);
        }
    }
}
