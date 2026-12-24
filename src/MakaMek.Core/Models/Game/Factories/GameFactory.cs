using Microsoft.Extensions.Logging;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Models.Game.Dice;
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

namespace Sanet.MakaMek.Core.Models.Game.Factories;

/// <summary>
/// Concrete implementation for creating game instances.
/// </summary>
public class GameFactory : IGameFactory
{
    private readonly ILoggerFactory _loggerFactory;
    private readonly IWeaponAttackResolver _weaponAttackResolver;
    private readonly IPhysicalAttackResolver _physicalAttackResolver;
    private readonly IRulesProvider _rulesProvider;
    private readonly IMechFactory _mechFactory;
    private readonly IDiceRoller _diceRoller;
    private readonly IToHitCalculator _toHitCalculator;
    private readonly IDamageTransferCalculator _damageTransferCalculator;
    private readonly ICriticalHitsCalculator _criticalHitsCalculator;
    private readonly IHullBreachCalculator _hullBreachCalculator;
    private readonly IPilotingSkillCalculator _pilotingSkillCalculator;
    private readonly IConsciousnessCalculator _consciousnessCalculator;
    private readonly IHeatEffectsCalculator _heatEffectsCalculator;
    private readonly IBattleValueCalculator _battleValueCalculator;
    private readonly IPhysicalAttackEligibility _physicalAttackEligibility;
    private readonly IPhysicalAttackCalculator _physicalAttackCalculator;
    private readonly IMovementAttackValidator _movementAttackValidator;
    private readonly IFallProcessor _fallProcessor;
    private readonly IBattleMapFactory _battleMapFactory;
    private readonly IHashService _hashService;
    private readonly IPhaseManager _phaseManager;

    public GameFactory(
        ILoggerFactory loggerFactory,
        IWeaponAttackResolver weaponAttackResolver,
        IPhysicalAttackResolver physicalAttackResolver,
        IRulesProvider rulesProvider,
        IMechFactory mechFactory,
        IDiceRoller diceRoller,
        IToHitCalculator toHitCalculator,
        IDamageTransferCalculator damageTransferCalculator,
        ICriticalHitsCalculator criticalHitsCalculator,
        IHullBreachCalculator hullBreachCalculator,
        IPilotingSkillCalculator pilotingSkillCalculator,
        IConsciousnessCalculator consciousnessCalculator,
        IHeatEffectsCalculator heatEffectsCalculator,
        IBattleValueCalculator battleValueCalculator,
        IPhysicalAttackEligibility physicalAttackEligibility,
        IPhysicalAttackCalculator physicalAttackCalculator,
        IMovementAttackValidator movementAttackValidator,
        IFallProcessor fallProcessor,
        IBattleMapFactory battleMapFactory,
        IHashService hashService,
        IPhaseManager phaseManager)
    {
        _loggerFactory = loggerFactory;
        _weaponAttackResolver = weaponAttackResolver;
        _physicalAttackResolver = physicalAttackResolver;
        _rulesProvider = rulesProvider;
        _mechFactory = mechFactory;
        _diceRoller = diceRoller;
        _toHitCalculator = toHitCalculator;
        _damageTransferCalculator = damageTransferCalculator;
        _criticalHitsCalculator = criticalHitsCalculator;
        _hullBreachCalculator = hullBreachCalculator;
        _pilotingSkillCalculator = pilotingSkillCalculator;
        _consciousnessCalculator = consciousnessCalculator;
        _heatEffectsCalculator = heatEffectsCalculator;
        _battleValueCalculator = battleValueCalculator;
        _physicalAttackEligibility = physicalAttackEligibility;
        _physicalAttackCalculator = physicalAttackCalculator;
        _movementAttackValidator = movementAttackValidator;
        _fallProcessor = fallProcessor;
        _battleMapFactory = battleMapFactory;
        _hashService = hashService;
        _phaseManager = phaseManager;
    }

    public ServerGame CreateServerGame(ICommandPublisher commandPublisher, GameServerConfig? serverConfig = null)
    {
        var logger = _loggerFactory.CreateLogger<ServerGame>();

        return new ServerGame(_rulesProvider,
            _mechFactory,
            commandPublisher,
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
            _weaponAttackResolver,
            _physicalAttackResolver,
            logger,
            _phaseManager,
            serverConfig,
            _battleMapFactory);
    }

    public ClientGame CreateClientGame(ICommandPublisher commandPublisher, Guid? serverGameId = null)
    {
        var logger = _loggerFactory.CreateLogger<ClientGame>();

        return new ClientGame(_rulesProvider,
            _mechFactory,
            commandPublisher,
            _toHitCalculator,
            _pilotingSkillCalculator,
            _consciousnessCalculator,
            _heatEffectsCalculator,
            _battleValueCalculator,
            _physicalAttackEligibility,
            _physicalAttackCalculator,
            _movementAttackValidator,
            _battleMapFactory,
            _hashService,
            logger,
            serverGameId);
    }
}
