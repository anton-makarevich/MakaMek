using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Models.Game.Dice;
using Sanet.MakaMek.Core.Models.Game.Mechanics;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Mechs.Falling;
using Sanet.MakaMek.Core.Models.Game.Mechanics.WeaponAttack;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Core.Utils;
using Microsoft.Extensions.Logging;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Core.Models.Game.Mechanics.PhysicalAttack;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;


namespace Sanet.MakaMek.Core.Models.Game;

public sealed class ServerGame : BaseGame
{
    private IReadOnlyList<IPlayer> _initiativeOrder = BaseGame.NoPlayers;
    private readonly ServerCommandProcessor _commandProcessor;
    private readonly ServerPhaseCoordinator _phaseCoordinator;

    public bool IsAutoRoll { get; set; } = true;
    public IDiceRoller DiceRoller { get; }

    public ServerGame(IRulesProvider rulesProvider,
        IMechFactory mechFactory,
        ICommandPublisher commandPublisher,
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
        IWeaponAttackResolver weaponAttackResolver,
        IPhysicalAttackResolver physicalAttackResolver,
        ILogger<ServerGame> logger,
        IPhaseManager phaseManager,
        GameServerConfig? serverConfig = null)
        : base(rulesProvider, mechFactory, commandPublisher, toHitCalculator, pilotingSkillCalculator, consciousnessCalculator, heatEffectsCalculator, battleValueCalculator, physicalAttackEligibility, physicalAttackCalculator, movementAttackValidator, logger)
    {
        DiceRoller = diceRoller;
        DamageTransferCalculator = damageTransferCalculator;
        CriticalHitsCalculator = criticalHitsCalculator;
        HullBreachCalculator = hullBreachCalculator;
        FallProcessor = fallProcessor;
        WeaponAttackResolver = weaponAttackResolver;
        PhysicalAttackResolver = physicalAttackResolver;
        ServerConfig = serverConfig ?? GameServerConfig.Unlimited;
        _commandProcessor = new ServerCommandProcessor(this, mechFactory);
        _phaseCoordinator = new ServerPhaseCoordinator(this, phaseManager);
        SubscribeToCommands();
    }
    
    public bool IsDisposed { get; private set; }

    public GameServerConfig ServerConfig { get; private set; }

    /// <summary>
    /// Serializes lobby admission with configuration updates, so a join is always validated
    /// against the configuration that is in force when the player is added.
    /// </summary>
    internal Lock LobbyLock { get; } = new();

    public IDamageTransferCalculator DamageTransferCalculator { get; }

    public ICriticalHitsCalculator CriticalHitsCalculator { get; }

    public IHullBreachCalculator HullBreachCalculator { get; }

    public IFallProcessor FallProcessor { get; }

    public IWeaponAttackResolver WeaponAttackResolver { get; }

    public IPhysicalAttackResolver PhysicalAttackResolver { get; }

    public IReadOnlyList<IPlayer> InitiativeOrder => _initiativeOrder;
    
    public bool IsGameOver { get; private set; }

    public override void SetBattleMap(IBattleMap map)
    {
        if (TurnPhase!= PhaseNames.Start) return; // Prevent changing map mid-game
        BattleMap = map;
        
        // Create and publish a command to send the map to all clients
        CommandPublisher.PublishCommand(this.CreateSetBattleMapCommand(map));
    }

    /// <summary>
    /// Attempts to transition the server game out of the Start phase. Call this
    /// explicitly when the host starts the game; <see cref="SetBattleMap"/> only
    /// broadcasts the map and never advances the phase on its own.
    /// </summary>
    public void TryStartGame()
    {
        _phaseCoordinator.TryStartGame();
    }
    
    public void SetInitiativeOrder(IReadOnlyList<IPlayer> order)
    {
        // Snapshot the caller's list: the order is game state, not a view over it. Copied by hand
        // so the type does not add the LINQ/List references its CA1506 budget has no room for.
        var snapshot = new IPlayer[order.Count];
        for (var index = 0; index < snapshot.Length; index++)
        {
            snapshot[index] = order[index];
        }
        _initiativeOrder = snapshot;
    }

    public void TransitionToNextPhase(PhaseNames currentPhase)
    {
        _phaseCoordinator.TransitionToNextPhase(currentPhase);
    }

    public override void HandleCommand(IGameCommand command)
    {
        _commandProcessor.Process(command);
    }

    // Bridge used by the extracted collaborators, which are not derived from BaseGame.
    internal void DispatchToPhase(IGameCommand command) => _phaseCoordinator.Dispatch(command);
    internal void HandlePlayerLeft(PlayerLeftCommand command) => OnPlayerLeft(command);

    /// <summary>
    /// Replaces the server configuration while no player has joined.
    /// </summary>
    /// <returns><see langword="false"/> when a player has already joined.</returns>
    public bool TryUpdateServerConfig(GameServerConfig config)
    {
        lock (LobbyLock)
        {
            if (Players.Count > 0) return false;
            ServerConfig = config;
            return true;
        }
    }

    protected override PlayerControlType? GetLocalPlayerControlType(Guid playerId)
    {
        return null;
    }

    protected override void OnPlayerLeft(PlayerLeftCommand command)
    {
        base.OnPlayerLeft(command);
        CommandPublisher.PublishCommand(command with { GameOriginId = Id });
        // At the moment it's not possible to continue even if one player is leaving
        StopGame(GameEndReason.PlayersLeft, command.PlayerId);
    }

    /// <summary>
    /// Stops the game and notifies all clients
    /// </summary>
    public void StopGame(GameEndReason reason, Guid? playerId = null)
    {
        if (IsDisposed || IsGameOver) return;

        // Publish GameEndedCommand to all clients
        CommandPublisher.PublishCommand(this.CreateGameEndedCommand(reason, playerId));

        // Mark the game as over (will exit Start() loop)
        IsGameOver = true;
    }

    public void SetActivePlayer(IPlayer? player, int unitsToMove)
    {
        _phaseCoordinator.SetActivePlayer(player, unitsToMove);
    }

    public void SetPhase(PhaseNames phase)
    {
        TurnPhase = phase;

        // Clear processed command keys when phase changes
        _commandProcessor.ResetDuplicateTracking();

        CommandPublisher.PublishCommand(this.CreateChangePhaseCommand(phase));
    }

    public void IncrementTurn()
    {
        Turn++;
        _initiativeOrder = BaseGame.NoPlayers; // Clear initiative order at the start of new turn

        // Send a turn increment command to all clients
        CommandPublisher.PublishCommand(this.CreateTurnIncrementedCommand(Turn));
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (IsDisposed) return;
        IsDisposed = true;
        IsGameOver = true; // Ensure the loop in Start() exits
        base.Dispose(disposing);
    }
}
