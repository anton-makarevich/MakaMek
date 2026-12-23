using Microsoft.Extensions.Logging;
using NSubstitute;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Dice;
using Sanet.MakaMek.Core.Models.Game.Factories;
using Sanet.MakaMek.Core.Models.Game.Mechanics;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Mechs.Falling;
using Sanet.MakaMek.Core.Models.Game.Mechanics.PhysicalAttack;
using Sanet.MakaMek.Core.Models.Game.Mechanics.WeaponAttack;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Services.Cryptography;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.Map.Factories;
using Shouldly;

namespace Sanet.MakaMek.Core.Tests.Models.Game.Factory;

public class GameFactoryTests
{
    private readonly IRulesProvider _rulesProvider= Substitute.For<IRulesProvider>();
    private readonly ICommandPublisher _commandPublisher= Substitute.For<ICommandPublisher>();
    private readonly IDiceRoller _diceRoller= Substitute.For<IDiceRoller>();
    private readonly IToHitCalculator _toHitCalculator= Substitute.For<IToHitCalculator>();
    private readonly IDamageTransferCalculator _damageTransferCalculator= Substitute.For<IDamageTransferCalculator>();
    private readonly ICriticalHitsCalculator _criticalHitsCalculator= Substitute.For<ICriticalHitsCalculator>();
    private readonly IHullBreachCalculator _hullBreachCalculator = Substitute.For<IHullBreachCalculator>();
    private readonly IPilotingSkillCalculator _pilotingSkillCalculator= Substitute.For<IPilotingSkillCalculator>();
    private readonly IConsciousnessCalculator _consciousnessCalculator= Substitute.For<IConsciousnessCalculator>();
    private readonly IHeatEffectsCalculator _heatEffectsCalculator= Substitute.For<IHeatEffectsCalculator>();
    private readonly IBattleValueCalculator _battleValueCalculator = Substitute.For<IBattleValueCalculator>();
    private readonly IPhysicalAttackEligibility _physicalAttackEligibility = Substitute.For<IPhysicalAttackEligibility>();
    private readonly IPhysicalAttackCalculator _physicalAttackCalculator = Substitute.For<IPhysicalAttackCalculator>();
    private readonly IMovementAttackValidator _movementAttackValidator =
        Substitute.For<IMovementAttackValidator>();
    private readonly IBattleMapFactory _mapFactory= Substitute.For<IBattleMapFactory>();
    private readonly IMechFactory _mechFactory= Substitute.For<IMechFactory>();
    private readonly IHashService _hashService= Substitute.For<IHashService>();
    private readonly ILoggerFactory _loggerFactory = Substitute.For<ILoggerFactory>();
    private readonly GameFactory _sut;
    private readonly IFallProcessor _fallProcessor = Substitute.For<IFallProcessor>();
    private readonly IWeaponAttackResolver _weaponAttackResolver = Substitute.For<IWeaponAttackResolver>();
    private readonly IPhysicalAttackResolver _physicalAttackResolver = Substitute.For<IPhysicalAttackResolver>();
    private readonly ILogger _logger = Substitute.For<ILogger>();

    public GameFactoryTests()
    {
        _loggerFactory.CreateLogger(Arg.Any<string>()).Returns(_logger);
        _sut = new GameFactory(
            _loggerFactory,
            _weaponAttackResolver,
            _physicalAttackResolver,
            _rulesProvider,
            _mechFactory,
            _diceRoller,
            _toHitCalculator,
            _damageTransferCalculator,
            _criticalHitsCalculator,
            _hullBreachCalculator,
            _pilotingSkillCalculator,
            _consciousnessCalculator,
            _heatEffectsCalculator,
            _battleValueCalculator,
            _physicalAttackEligibility,
            _physicalAttackCalculator,
            _movementAttackValidator,
            _fallProcessor,
            _mapFactory,
            _hashService,
            new BattleTechPhaseManager());
    }

    [Fact]
    public void CreateServerGame_ReturnsServerGameInstance()
    {
        // Act
        var serverGame = _sut.CreateServerGame(_commandPublisher);

        // Assert
        serverGame.ShouldNotBeNull();
        serverGame.ShouldBeOfType<ServerGame>();
        serverGame.BattleValueCalculator.ShouldBe(_battleValueCalculator);
        serverGame.PhysicalAttackResolver.ShouldBe(_physicalAttackResolver);
        serverGame.PhysicalAttackEligibility.ShouldBe(_physicalAttackEligibility);
        // Implicitly checks if dependencies were passed, as constructor would fail otherwise
    }

    [Fact]
    public void CreateServerGame_WithConfig_InstallsItOnTheCreatedGame()
    {
        var config = new GameServerConfig { MaxBattleValuePerPlayer = 3500 };

        var serverGame = _sut.CreateServerGame(_commandPublisher, config);

        serverGame.ServerConfig.ShouldBe(config);
    }

    [Fact]
    public void CreateClientGame_ReturnsClientGameInstance()
    {
        // Act
        var clientGame = _sut.CreateClientGame(_commandPublisher);

        // Assert
        clientGame.ShouldNotBeNull();
        clientGame.ShouldBeOfType<ClientGame>();
        clientGame.BattleValueCalculator.ShouldBe(_battleValueCalculator);
        clientGame.PhysicalAttackEligibility.ShouldBe(_physicalAttackEligibility);
        clientGame.PhysicalAttackCalculator.ShouldBe(_physicalAttackCalculator);
    }

    [Fact]
    public void CreatedGames_ExposeTheInjectedPhysicalAttackCalculator()
    {
        // Act
        var serverGame = _sut.CreateServerGame(_commandPublisher);
        var clientGame = _sut.CreateClientGame(_commandPublisher);

        // Assert
        serverGame.PhysicalAttackCalculator.ShouldBe(_physicalAttackCalculator);
        clientGame.PhysicalAttackCalculator.ShouldBe(_physicalAttackCalculator);
    }

    [Fact]
    public void CreatedGames_ExposeTheInjectedMovementAttackDeclarationValidator()
    {
        // Act
        var serverGame = _sut.CreateServerGame(_commandPublisher);
        var clientGame = _sut.CreateClientGame(_commandPublisher);

        // Assert
        serverGame.MovementAttackValidator.ShouldBe(_movementAttackValidator);
        clientGame.MovementAttackValidator.ShouldBe(_movementAttackValidator);
    }
}
