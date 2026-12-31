using NSubstitute;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Data.Game.Mechanics.PhysicalAttacks;
using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons.Energy;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Map.Models;
using Shouldly;

namespace Sanet.MakaMek.Core.Tests.Models.Game.Phases;

public class WeaponsAttackPhaseTests : GamePhaseTestsBase
{
    private WeaponsAttackPhase _sut = null!;
    private readonly Guid _player1Id = Guid.NewGuid();
    private readonly Guid _player2Id = Guid.NewGuid();
    private Guid _unit1Id;
    private IGamePhase _mockNextPhase = null!;

    protected  override void SetupSut()
    {
        // Create a mock next phase and configure the phase manager
        _mockNextPhase = Substitute.For<IGamePhase>();
        MockPhaseManager.GetNextPhase(PhaseNames.WeaponsAttack, Game).Returns(_mockNextPhase);
        
        _sut = new WeaponsAttackPhase(Game);

        // Add two players with units
        Game.HandleCommand(CreateJoinCommand(_player1Id, "Player 1", 2));
        Game.HandleCommand(CreateJoinCommand(_player2Id, "Player 2"));
        Game.HandleCommand(CreateStatusCommand(_player1Id, PlayerStatus.Ready));
        Game.HandleCommand(CreateStatusCommand(_player2Id, PlayerStatus.Ready));

        // Get unit IDs
        var player1 = Game.Players[0];
        _unit1Id = player1.Units[0].Id;

        var player2 = Game.Players[1];

        // Set initiative order (player2 won, player1 lost)
        Game.SetInitiativeOrder(new List<IPlayer> { player2, player1 });

        // Deploy units
        foreach (var unit in player1.Units.Concat(player2.Units))
        {
            unit.Deploy(new HexPosition(1, 1, HexDirection.Top), null);
        }
    }

    [Fact]
    public void Enter_ShouldSetFirstPlayerActive()
    {
        // Act
        _sut.Enter();
    
        // Assert
        Game.PhaseStepState?.ActivePlayer.ShouldBe(Game.Players[0]); // Player who lost initiative attacks first
    }

    [Fact]
    public void HandleCommand_WhenWeaponConfiguration_ShouldPublishCommand()
    {
        // Arrange
        _sut.Enter();
        var player = Game.PhaseStepState!.Value.ActivePlayer;
        var unit = player.Units.First(u => u.Id == _unit1Id) as Mech;
        
        // Act
        _sut.HandleCommand(new WeaponConfigurationCommand
        {
            GameOriginId = Game.Id,
            PlayerId = player.Id,
            UnitId = _unit1Id,
            Configuration = new WeaponConfiguration
            {

                Type = WeaponConfigurationType.TorsoRotation,
                Value = 1
            }
        });
    
        // Assert
        CommandPublisher.Received(1).PublishCommand(Arg.Is<WeaponConfigurationCommand>(cmd => 
            cmd.UnitId == _unit1Id && 
            cmd.Configuration.Value == 1));
        
        unit!.TorsoDirection.ShouldBe(HexDirection.TopRight);
    }

    [Fact]
    public void HandleCommand_WhenWeaponsAttack_ShouldPublishAndUpdateTurn()
    {
        // Arrange
        _sut.Enter();
        
        // Act
        _sut.HandleCommand(new WeaponAttackDeclarationCommand
        {
            GameOriginId = Game.Id,
            PlayerId = Game.PhaseStepState!.Value.ActivePlayer.Id,
            UnitId = _unit1Id,
            WeaponTargets = [],
        });
    
        // Assert
        CommandPublisher.Received(1).PublishCommand(Arg.Is<WeaponAttackDeclarationCommand>(cmd => 
            cmd.UnitId == _unit1Id));
    }

    [Fact]
    public void HandleCommand_ShouldRejectFiring_WhenTheUnitHasAPendingMovementAttack()
    {
        // Arrange - a charging unit cannot fire its weapons this turn
        _sut.Enter();
        var player = Game.PhaseStepState!.Value.ActivePlayer;
        var unit = player.Units.First(u => u.Id == _unit1Id);
        unit.DeclarePhysicalAttack(new PhysicalAttackDeclarationData
        {
            AttackType = PhysicalAttackType.Charge,
            AttackerLimbs = [],
            TargetId = Guid.NewGuid()
        });
        var idempotencyKey = Guid.NewGuid();

        // Act
        _sut.HandleCommand(new WeaponAttackDeclarationCommand
        {
            GameOriginId = Game.Id,
            PlayerId = player.Id,
            UnitId = _unit1Id,
            IdempotencyKey = idempotencyKey,
            WeaponTargets =
            [
                new WeaponTargetData
                {
                    Weapon = new MediumLaser().ToData(),
                    TargetId = Guid.NewGuid(),
                    IsPrimaryTarget = true
                }
            ]
        });

        // Assert - the firing is rejected and the step is not consumed
        CommandPublisher.Received(1).PublishCommand(Arg.Is<ErrorCommand>(cmd =>
            cmd.IdempotencyKey == idempotencyKey && cmd.ErrorCode == ErrorCode.InvalidGameState));
        CommandPublisher.DidNotReceive().PublishCommand(Arg.Any<WeaponAttackDeclarationCommand>());
        unit.HasDeclaredWeaponAttack.ShouldBeFalse();
        Game.PhaseStepState!.Value.ActivePlayer.Id.ShouldBe(player.Id);
    }

    [Fact]
    public void HandleCommand_ShouldAcceptTheSkip_WhenTheUnitHasAPendingMovementAttack()
    {
        // Arrange - an empty declaration lets the charging unit complete its weapons step
        _sut.Enter();
        var player = Game.PhaseStepState!.Value.ActivePlayer;
        var unit = player.Units.First(u => u.Id == _unit1Id);
        unit.DeclarePhysicalAttack(new PhysicalAttackDeclarationData
        {
            AttackType = PhysicalAttackType.DFA,
            AttackerLimbs = [],
            TargetId = Guid.NewGuid()
        });

        // Act
        _sut.HandleCommand(new WeaponAttackDeclarationCommand
        {
            GameOriginId = Game.Id,
            PlayerId = player.Id,
            UnitId = _unit1Id,
            WeaponTargets = []
        });

        // Assert - the skip is broadcast and the step consumed
        CommandPublisher.Received(1).PublishCommand(Arg.Is<WeaponAttackDeclarationCommand>(cmd =>
            cmd.UnitId == _unit1Id));
        CommandPublisher.DidNotReceive().PublishCommand(Arg.Any<ErrorCommand>());
        Game.PhaseStepState!.Value.UnitsToPlay.ShouldBe(1, "the skip completes the unit's weapons step");
    }

    [Fact]
    public void HandleCommand_WhenNullTargetsFailProcessing_ShouldAllowCorrectedDeclaration()
    {
        // Arrange
        _sut.Enter();
        var player = Game.PhaseStepState!.Value.ActivePlayer;
        var malformedDeclaration = new WeaponAttackDeclarationCommand
        {
            GameOriginId = Game.Id,
            PlayerId = player.Id,
            UnitId = _unit1Id,
            IdempotencyKey = Guid.NewGuid(),
            WeaponTargets = null!
        };

        // Act
        Should.Throw<NullReferenceException>(() => _sut.HandleCommand(malformedDeclaration));
        var correctedDeclaration = new WeaponAttackDeclarationCommand
        {
            GameOriginId = Game.Id,
            PlayerId = player.Id,
            UnitId = _unit1Id,
            IdempotencyKey = Guid.NewGuid(),
            WeaponTargets = []
        };
        _sut.HandleCommand(correctedDeclaration);

        // Assert
        player.Units.Single(unit => unit.Id == _unit1Id).DeclaredWeaponTargets.ShouldNotBeNull();
        CommandPublisher.Received(1).PublishCommand(Arg.Is<WeaponAttackDeclarationCommand>(command =>
            command.UnitId == _unit1Id && command.IdempotencyKey == correctedDeclaration.IdempotencyKey));
        CommandPublisher.DidNotReceive().PublishCommand(Arg.Any<ErrorCommand>());
    }

    [Fact]
    public void HandleCommand_WhenUnitDeclaresWeaponsTwice_ShouldRejectTheSecondDeclarationWithoutOverwritingTheFirst()
    {
        _sut.Enter();
        var player = Game.PhaseStepState!.Value.ActivePlayer;
        var attacker = player.Units.Single(unit => unit.Id == _unit1Id) as Mech;
        var target = Game.Players.Single(otherPlayer => otherPlayer.Id != player.Id).Units[0];
        var weapon = new MediumLaser();
        attacker!.Parts[PartLocation.RightArm].TryAddComponent(weapon).ShouldBeTrue();
        var firstTargetId = target.Id;
        var firstDeclaration = new WeaponAttackDeclarationCommand
        {
            GameOriginId = Game.Id,
            PlayerId = player.Id,
            UnitId = attacker.Id,
            WeaponTargets =
            [
                new WeaponTargetData
                {
                    Weapon = weapon.ToData(),
                    TargetId = firstTargetId,
                    IsPrimaryTarget = true
                }
            ]
        };

        _sut.HandleCommand(firstDeclaration);
        CommandPublisher.ClearReceivedCalls();

        // Act - a second, empty declaration must not erase the accepted target or consume another step.
        _sut.HandleCommand(new WeaponAttackDeclarationCommand
        {
            GameOriginId = Game.Id,
            PlayerId = player.Id,
            UnitId = attacker.Id,
            WeaponTargets = []
        });

        attacker.DeclaredWeaponTargets.ShouldNotBeNull();
        attacker.DeclaredWeaponTargets.Count.ShouldBe(1);
        attacker.DeclaredWeaponTargets[0].TargetId.ShouldBe(firstTargetId);
        Game.PhaseStepState!.Value.ActivePlayer.ShouldBe(player);
        Game.PhaseStepState.Value.UnitsToPlay.ShouldBe(1);
        CommandPublisher.DidNotReceive().PublishCommand(Arg.Any<WeaponAttackDeclarationCommand>());
        CommandPublisher.Received(1).PublishCommand(Arg.Is<ErrorCommand>(command =>
            command.ErrorCode == ErrorCode.InvalidGameState));
    }

    [Fact]
    public void HandleCommand_WhenWrongPlayer_ShouldRejectCommand()
    {
        // Arrange
        _sut.Enter();
        var wrongPlayerId = Guid.NewGuid();
        var idempotencyKey = Guid.NewGuid();

        // Act
        _sut.HandleCommand(new WeaponAttackDeclarationCommand
        {
            GameOriginId = Game.Id,
            PlayerId = wrongPlayerId,
            UnitId = _unit1Id,
            IdempotencyKey = idempotencyKey,
            WeaponTargets = []
        });

        // Assert - the sender is told, so it does not wait for the acknowledgement timeout
        CommandPublisher.DidNotReceive().PublishCommand(Arg.Any<WeaponAttackDeclarationCommand>());
        CommandPublisher.Received(1).PublishCommand(Arg.Is<ErrorCommand>(cmd =>
            cmd.IdempotencyKey == idempotencyKey && cmd.ErrorCode == ErrorCode.InvalidGameState));
    }

    [Fact]
    public void HandleCommand_WhenUnitBelongsToAnotherPlayer_ShouldRejectCommandWithoutConsumingTheStep()
    {
        // Arrange
        _sut.Enter();
        var activePlayer = Game.PhaseStepState!.Value.ActivePlayer;
        var unitsToPlay = Game.PhaseStepState!.Value.UnitsToPlay;
        var foreignUnit = Game.Players.Single(p => p.Id != activePlayer.Id).Units[0];
        var idempotencyKey = Guid.NewGuid();

        // Act
        _sut.HandleCommand(new WeaponAttackDeclarationCommand
        {
            GameOriginId = Game.Id,
            PlayerId = activePlayer.Id,
            UnitId = foreignUnit.Id,
            IdempotencyKey = idempotencyKey,
            WeaponTargets = []
        });

        // Assert
        CommandPublisher.Received(1).PublishCommand(Arg.Is<ErrorCommand>(cmd =>
            cmd.IdempotencyKey == idempotencyKey && cmd.ErrorCode == ErrorCode.InvalidGameState));
        CommandPublisher.DidNotReceive().PublishCommand(Arg.Any<WeaponAttackDeclarationCommand>());
        foreignUnit.HasDeclaredWeaponAttack.ShouldBeFalse();
        Game.PhaseStepState!.Value.ActivePlayer.Id.ShouldBe(activePlayer.Id);
        Game.PhaseStepState!.Value.UnitsToPlay.ShouldBe(unitsToPlay);
    }

    [Fact]
    public void HandleCommand_WhenUnitAlreadyDeclared_ShouldRejectCommandWithoutConsumingTheStep()
    {
        // Arrange - two senders (e.g. the UI and a bot) declare for the same unit
        _sut.Enter();
        var activePlayer = Game.PhaseStepState!.Value.ActivePlayer;
        _sut.HandleCommand(new WeaponAttackDeclarationCommand
        {
            GameOriginId = Game.Id,
            PlayerId = activePlayer.Id,
            UnitId = _unit1Id,
            WeaponTargets = []
        });
        var unitsToPlay = Game.PhaseStepState!.Value.UnitsToPlay;
        var idempotencyKey = Guid.NewGuid();

        // Act
        _sut.HandleCommand(new WeaponAttackDeclarationCommand
        {
            GameOriginId = Game.Id,
            PlayerId = activePlayer.Id,
            UnitId = _unit1Id,
            IdempotencyKey = idempotencyKey,
            WeaponTargets = []
        });

        // Assert - the second declaration must not complete the step of the player's other unit
        CommandPublisher.Received(1).PublishCommand(Arg.Is<ErrorCommand>(cmd =>
            cmd.IdempotencyKey == idempotencyKey && cmd.ErrorCode == ErrorCode.InvalidGameState));
        CommandPublisher.Received(1).PublishCommand(Arg.Any<WeaponAttackDeclarationCommand>());
        Game.PhaseStepState!.Value.ActivePlayer.Id.ShouldBe(activePlayer.Id);
        Game.PhaseStepState!.Value.UnitsToPlay.ShouldBe(unitsToPlay);
    }

    [Fact]
    public void HandleCommand_WhenAllUnitsAttacked_ShouldTransitionToNextPhase()
    {
        // Arrange
        _sut.Enter();
        var firstPlayer = Game.PhaseStepState!.Value.ActivePlayer;
        
        // Act - First player attacks with all units
        foreach (var unit in firstPlayer.Units)
        {
            _sut.HandleCommand(new WeaponAttackDeclarationCommand
            {
                GameOriginId = Game.Id,
                PlayerId = firstPlayer.Id,
                UnitId = unit.Id,
                WeaponTargets = []
            });
        }

        // The second player should be active now
        Game.PhaseStepState!.Value.ActivePlayer.ShouldNotBe(firstPlayer);
        var secondPlayer = Game.PhaseStepState.Value.ActivePlayer;
        
        // Second player attacks
        foreach (var unit in secondPlayer.Units)
        {
            _sut.HandleCommand(new WeaponAttackDeclarationCommand
            {
                GameOriginId = Game.Id,
                PlayerId = secondPlayer.Id,
                UnitId = unit.Id,
                WeaponTargets = []
            });
        }
    
        // Assert
        MockPhaseManager.Received(1).GetNextPhase(PhaseNames.WeaponsAttack, Game);
        _mockNextPhase.Received(1).Enter();
    }
}
