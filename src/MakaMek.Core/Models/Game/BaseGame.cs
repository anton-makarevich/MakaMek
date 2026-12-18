using System.Collections.Concurrent;
using Sanet.MakaMek.Core.Models.Logger;
using System.Reactive.Linq;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Map;
using System.Reactive.Subjects;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Data.Game.Mechanics;
using Sanet.MakaMek.Core.Data.Game.Mechanics.PhysicalAttacks;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Core.Models.Game.Mechanics;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Mechs.Falling;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Movement;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Microsoft.Extensions.Logging;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Core.Models.Game.Mechanics.PhysicalAttack;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;


namespace Sanet.MakaMek.Core.Models.Game;

public abstract class BaseGame : IGame, IDisposable
{
    public ILogger Logger { get; }
    
    internal readonly ICommandPublisher CommandPublisher;
    private readonly List<IPlayer> _players = [];
    private readonly IMechFactory _mechFactory;

    /// <summary>
    /// Serializes roster mutations with server configuration updates so a join cannot be
    /// validated against a limit that changes before the player is inserted.
    /// </summary>
    internal Lock PlayerRosterLock { get; } = new();

    private readonly Subject<int> _turnSubject = new();
    private readonly Subject<PhaseNames> _phaseSubject = new();
    private readonly Subject<PhaseStepState?> _phaseStepStateSubject = new();
    private readonly List<IGameCommand> _commandLog = [];
    private readonly Subject<IGameCommand> _commandSubject = new();

    // Attack resolutions (weapon and physical) already applied, so a resolution delivered twice
    // deals its damage once. Resolution ids are globally unique GUIDs, so one set covers both kinds.
    private readonly ConcurrentDictionary<Guid, byte> _appliedAttackResolutions = new();

    // Guards the transport subscription so the lifecycle stays balanced: a duplicate subscription
    // would leave a live handler behind after the single unsubscribe performed by Dispose.
    private bool _subscribedToCommands;

    // Guards the owned Rx subjects so a disposal path that runs twice (for example a derived
    // game disposing explicitly and the DI container disposing it again) stays a no-op.
    private bool _commandResourcesDisposed;

    // Guards the full disposal sequence; DisposeCommandResources has its own flag because the
    // derived games (and tests) may release the command subject before the full disposal.
    private bool _disposed;

    public Guid Id { get; }

    public IObservable<int> TurnChanges => _turnSubject.AsObservable();
    public IObservable<PhaseNames> PhaseChanges => _phaseSubject.AsObservable();
    public IObservable<PhaseStepState?> PhaseStepChanges => _phaseStepStateSubject.AsObservable();
    public IReadOnlyList<IGameCommand> CommandLog => _commandLog;
    public IObservable<IGameCommand> Commands => _commandSubject.AsObservable();
    public IBattleMap? BattleMap { get; protected set; }
    public GameServerConfig ServerConfig { get; private set; } = GameServerConfig.Unlimited;
    public int? MaxBattleValuePerPlayer => ServerConfig.MaxBattleValuePerPlayer;
    public IToHitCalculator ToHitCalculator { get; }
    public IBattleValueCalculator BattleValueCalculator { get; }
    public IPilotingSkillCalculator PilotingSkillCalculator { get; }
    public IRulesProvider RulesProvider { get; }
    public IConsciousnessCalculator ConsciousnessCalculator { get; }
    public IHeatEffectsCalculator HeatEffectsCalculator { get; }
    public IPhysicalAttackEligibility PhysicalAttackEligibility { get; }
    public IPhysicalAttackCalculator PhysicalAttackCalculator { get; }
    public IMovementAttackValidator MovementAttackValidator { get; }

    public int Turn
    {
        get;
        protected set
        {
            if (field == value) return;
            field = value;
            _turnSubject.OnNext(value);
        }
    } = 1;

    public virtual PhaseNames TurnPhase
    {
        get;
        protected set
        {
            if (field == value) return;
            field = value;
            _phaseSubject.OnNext(value);
            PhaseStepState = null;

            // Reset phase damage tracking for all units when the phase changes
            foreach (var player in _players)
            {
                foreach (var unit in player.Units)
                {
                    unit.ResetPhaseState();
                }
            }
        }
    } = PhaseNames.Start;

    public virtual PhaseStepState? PhaseStepState
    {
        get;
        protected set
        {
            if (field == value) return;
            field = value;
            if (TurnPhase != PhaseNames.Initiative)
                _phaseStepStateSubject.OnNext(value);
        }
    }

    /// <summary>
    /// Allows the server-state broadcaster (a non-derived collaborator) to publish the
    /// active-player step state while keeping the property setter protected.
    /// </summary>
    internal void SetPhaseStepState(PhaseStepState? state) => PhaseStepState = state;

    internal void SetTurn(int turn) => Turn = turn;

    internal void SetTurnPhase(PhaseNames phase) => TurnPhase = phase;

    /// <summary>
    /// Shared empty player collection so collaborators do not need their own backing field type.
    /// </summary>
    internal static readonly IReadOnlyList<IPlayer> NoPlayers = [];

    /// <summary>
    /// Returns only players with at least one alive unit (i.e., those that can act)
    /// </summary>
    public IReadOnlyList<IPlayer> AlivePlayers => _players
        .Where(p => p.CanAct)
        .ToList();

    protected BaseGame(IRulesProvider rulesProvider,
        IMechFactory mechFactory,
        ICommandPublisher commandPublisher,
        IToHitCalculator toHitCalculator,
        IPilotingSkillCalculator pilotingSkillCalculator,
        IConsciousnessCalculator consciousnessCalculator,
        IHeatEffectsCalculator heatEffectsCalculator,
        IBattleValueCalculator battleValueCalculator,
        IPhysicalAttackEligibility physicalAttackEligibility,
        IPhysicalAttackCalculator physicalAttackCalculator,
        IMovementAttackValidator movementAttackValidator,
        ILogger logger)
    {
        Logger = logger;
        Id = Guid.NewGuid();
        RulesProvider = rulesProvider;
        CommandPublisher = commandPublisher;
        _mechFactory = mechFactory;
        ToHitCalculator = toHitCalculator;
        PilotingSkillCalculator = pilotingSkillCalculator;
        ConsciousnessCalculator = consciousnessCalculator;
        HeatEffectsCalculator = heatEffectsCalculator;
        BattleValueCalculator = battleValueCalculator;
        PhysicalAttackEligibility = physicalAttackEligibility;
        PhysicalAttackCalculator = physicalAttackCalculator;
        MovementAttackValidator = movementAttackValidator;
    }

    /// <summary>
    /// Subscribes the game to the transport. Derived games call this as the last step of their own
    /// constructor, once all the state their command handler needs has been initialised: the base
    /// constructor runs before the derived fields are assigned, so subscribing there would allow a
    /// command to be delivered to a half-constructed handler.
    /// </summary>
    /// <remarks>
    /// The call is idempotent: repeated invocations still register exactly one handler, which
    /// <see cref="UnsubscribeFromCommands"/> releases on disposal.
    /// </remarks>
    protected void SubscribeToCommands()
    {
        if (_subscribedToCommands) return;
        CommandPublisher.Subscribe(HandleCommand);
        _subscribedToCommands = true;
    }

    /// <summary>
    /// Releases the transport subscription taken by <see cref="SubscribeToCommands"/>. Idempotent,
    /// and a no-op when the game never subscribed.
    /// </summary>
    protected void UnsubscribeFromCommands()
    {
        if (!_subscribedToCommands) return;
        _subscribedToCommands = false;
        CommandPublisher.Unsubscribe(HandleCommand);
    }

    public IReadOnlyList<IPlayer> Players => _players;

    protected internal void SetServerConfig(GameServerConfig config) => ServerConfig = config;
    
    public virtual void SetBattleMap(IBattleMap map)
    {
        if (TurnPhase != PhaseNames.Start) return; // Prevent changing map mid-game
        BattleMap = map;
    }

    /// <summary>
    /// Admits a player on the authoritative side: validates the join, including the server
    /// configuration limits, and adds the player atomically with respect to configuration updates.
    /// </summary>
    /// <param name="joinGameCommand">The player join request to admit.</param>
    /// <returns>The validation result; the player was added only when it is valid.</returns>
    internal CommandValidationResult AdmitPlayer(JoinGameCommand joinGameCommand)
    {
        lock (PlayerRosterLock)
        {
            var validationResult = ValidateJoinCommand(joinGameCommand);
            if (validationResult.IsValid) AddPlayer(joinGameCommand);
            return validationResult;
        }
    }

    /// <summary>
    /// Applies a join the server has already accepted. Only duplicates are rejected: the server
    /// enforced its configuration limits, so a stale local configuration must not drop the player.
    /// </summary>
    /// <param name="joinGameCommand">The accepted player join to apply.</param>
    /// <returns><see langword="true"/> when a new player was added; otherwise, <see langword="false"/>.</returns>
    internal bool OnPlayerJoined(JoinGameCommand joinGameCommand)
    {
        lock (PlayerRosterLock)
        {
            if (!ValidateNewPlayer(joinGameCommand).IsValid) return false;
            AddPlayer(joinGameCommand);
            return true;
        }
    }

    private void AddPlayer(JoinGameCommand joinGameCommand)
    {
        var controlType = GetLocalPlayerControlType(joinGameCommand.PlayerId) ?? PlayerControlType.Remote;
        var player = new Player(joinGameCommand.PlayerId,
            joinGameCommand.PlayerName,
            controlType,
            joinGameCommand.Tint);

        // Create units from unit data
        foreach (var unitData in joinGameCommand.Units)
        {
            var unit = _mechFactory.Create(unitData);

            // Find and assign a pilot for this unit
            var pilotAssignment = joinGameCommand.PilotAssignments.FirstOrDefault(pa => pa.UnitId == unitData.Id);
            if (pilotAssignment.UnitId != Guid.Empty)
            {
                var pilot = new MechWarrior(pilotAssignment.PilotData);
                unit.AssignPilot(pilot);
            }

            player.AddUnit(unit);
        }

        player.Status = PlayerStatus.Joined;
        _players.Add(player);
    }
    
    protected virtual void OnPlayerLeft(PlayerLeftCommand command)
    {
        // Find the player
        var player = Players.FirstOrDefault(p => p.Id == command.PlayerId);
        if (player == null) return; // Player already removed - idempotent

        // Mark the player as left by setting status
        player.Status = PlayerStatus.NotJoined;
        _players.Remove(player);
    }
    
    internal void OnPlayerStatusUpdated(UpdatePlayerStatusCommand updatePlayerStatusCommand)
    {
        var player = _players.FirstOrDefault(p => p.Id == updatePlayerStatusCommand.PlayerId);
        if (player == null) return;
        player.Status = updatePlayerStatusCommand.PlayerStatus;
    }

    internal void OnDeployUnit(DeployUnitCommand command)
    {
        var player = _players.FirstOrDefault(p => p.Id == command.PlayerId);
        if (player == null) return;
        var unit = player.Units.FirstOrDefault(u => u.Id == command.UnitId && !u.IsDeployed);
        var position = new HexPosition(new HexCoordinates(command.Position), (HexDirection)command.Direction);
        var hex = BattleMap?.GetHex(position.Coordinates);
        unit?.Deploy(position, hex);
    }
    
    internal void OnMoveUnit(MoveUnitCommand moveCommand)
    {
        var player = _players.FirstOrDefault(p => p.Id == moveCommand.PlayerId);
        var unit = player?.Units.FirstOrDefault(u => u.Id == moveCommand.UnitId);
        if (unit == null) return;
        var wasCompleted = unit.HasMoved;
        var path = new MovementPath(moveCommand.MovementPath, moveCommand.MovementType);
        var stopAt = path.GetStopPosition(moveCommand.Declaration);
        if (stopAt != null)
        {
            // The airborne base is derived from the map, not trusted from the submitted waypoint:
            // a legacy payload has no level and a client can forge one. Both server and client run
            // this handler, so they compute the same value without a new wire field. Only a pending
            // DFA is airborne; a Charge stop position stays grounded.
            var airborneLevel = moveCommand.Declaration.IsDfa()
                ? BattleMap?.GetDfaAirborneBaseLevel(stopAt, path.Destination,
                    RulesProvider.GetDfaAirborneBaseOffset())
                : null;
            stopAt = stopAt with { AirborneLevel = airborneLevel };
        }
        var hex = BattleMap?.GetHex((stopAt ?? path.Destination).Coordinates);
        unit.Move(path, hex, moveCommand.IsCompleted, stopAt);

        // The server applies the declaration it validated when it broadcasts the completed move;
        // clients mirror it from the same command, without revalidating.
        if (!wasCompleted && moveCommand is { IsCompleted: true, Declaration: { } declaration })
        {
            unit.DeclarePhysicalAttack(declaration);
        }
    }

    internal void OnWeaponConfiguration(WeaponConfigurationCommand configCommand)
    {
        var player = _players.FirstOrDefault(p => p.Id == configCommand.PlayerId);

        var unit = player?.Units.FirstOrDefault(u => u.Id == configCommand.UnitId);

        unit?.ApplyWeaponConfiguration(configCommand.Configuration);
    }
    
    internal void OnWeaponsAttack(WeaponAttackDeclarationCommand attackCommand)
    {
        // Find the attacking player
        var player = _players.FirstOrDefault(p => p.Id == attackCommand.PlayerId);
        if (player == null) return;

        // Find the attacking unit
        var attackerUnit = player.Units.FirstOrDefault(u => u.Id == attackCommand.UnitId);
        if (attackerUnit == null) return;

        // Validate that the unit can fire weapons
        if (!attackerUnit.CanFireWeapons) return;
        
        // Declare the weapon attack
        attackerUnit.DeclareWeaponAttack(attackCommand.WeaponTargets);
    }

    internal void OnWeaponsAttackResolution(WeaponAttackResolutionCommand attackResolutionCommand)
    {
        if (!_appliedAttackResolutions.TryAdd(attackResolutionCommand.ResolutionId, 0)) return;

        // Find the attacking unit
        var attackerUnit = _players
            .SelectMany(p => p.Units)
            .FirstOrDefault(u => u.Id == attackResolutionCommand.AttackerId);

        if (attackerUnit == null) return;
        // Fire the weapon from the attacker unit
        attackerUnit.FireWeapon(attackResolutionCommand.WeaponData);
        // Find the target unit with the target ID
        var targetUnit = _players
            .SelectMany(p => p.Units)
            .FirstOrDefault(u => u.Id == attackResolutionCommand.TargetId);

        if (targetUnit == null) return;

        var res = attackResolutionCommand.ResolutionData;
        if (!res.IsHit) return;

        // Apply damage only if we have hit locations
        if (res.HitLocationsData is not null)
        {
            targetUnit.ApplyDamage(
                res.HitLocationsData.HitLocations,
                res.DamageDirection ?? res.AttackDirection);
        }

        // Apply external heat on hit
        if (res.ExternalHeat > 0)
        {
            targetUnit.AddExternalHeat(attackResolutionCommand.WeaponData.Name ?? "Unknown", res.ExternalHeat);
        }
    }

    internal void OnPhysicalAttackResolution(PhysicalAttackResolutionCommand resolutionCommand)
    {
        if (!_appliedAttackResolutions.TryAdd(resolutionCommand.ResolutionId, 0)) return;

        var data = resolutionCommand.ResolutionData;
        var res = data.AttackResolution;

        ApplyPhysicalAttackTargetConsequences(resolutionCommand, res);

        // A successful charge also damages the attacker. Apply it from the same resolution so the
        // server and every client compute the same state, and only once per resolution ID.
        if (data.Charge?.AttackerCollision is { } attackerCollision)
        {
            var attackerUnit = _players
                .SelectMany(p => p.Units)
                .FirstOrDefault(u => u.Id == resolutionCommand.AttackerId);

            attackerUnit?.ApplyDamage(attackerCollision.HitLocations, HitDirection.Front);
        }

        // A successful DFA damages the attacker's legs on the Front column. The target damage is
        // already carried by AttackResolution.HitLocationsData above.
        if (data.Dfa?.AttackerLegHitLocations is { } attackerLegs)
        {
            var attackerUnit = _players
                .SelectMany(p => p.Units)
                .FirstOrDefault(u => u.Id == resolutionCommand.AttackerId);

            attackerUnit?.ApplyDamage(attackerLegs.HitLocations, HitDirection.Front);
        }

        // A DFA attacker with no legal landing hex is destroyed outright (Total Warfare, p. 150).
        if (data.Dfa?.Outcome == DfaOutcome.AttackerDestroyedNoLanding)
        {
            _players
                .SelectMany(p => p.Units)
                .FirstOrDefault(u => u.Id == resolutionCommand.AttackerId)
                ?.MarkDestroyed();
        }
    }

    private void ApplyPhysicalAttackTargetConsequences(
        PhysicalAttackResolutionCommand command,
        AttackResolutionData res)
    {
        var targetUnit = _players
            .SelectMany(p => p.Units)
            .FirstOrDefault(u => u.Id == command.TargetId);

        if (res is { IsHit: true, HitLocationsData: not null })
            targetUnit?.ApplyDamage(
                res.HitLocationsData.HitLocations,
                res.DamageDirection ?? res.AttackDirection);

        // A DFA whose target cannot be displaced destroys that target outright (Total Warfare,
        // p. 150). The server marks it before publishing; clients follow the resolution metadata.
        if (res.UnitDestroyed)
            targetUnit?.MarkDestroyed();
    }

    internal void OnMechFalling(MechFallCommand fallCommand)
    {
        // Find the unit with the given ID across all players

        if (_players
                .SelectMany(p => p.Units)
                .FirstOrDefault(u => u.Id == fallCommand.UnitId) is not Mech mech) return;

        if (fallCommand.FallPilotingSkillRoll?.RollContext.RollType == PilotingSkillRollType.StandupAttempt)
        {
            mech.RegisterStandupAttempt();
        }

        mech.ApplyFall(fallCommand);
    }

    internal void OnMechSkidding(MechSkidCommand skidCommand)
    {
        if (_players
                .SelectMany(p => p.Units)
                .FirstOrDefault(u => u.Id == skidCommand.UnitId) is not Mech mech) return;

        mech.ApplySkid(skidCommand);
    }

    internal void OnMechStandUp(MechStandUpCommand standUpCommand)
    {
        // Find the unit with the given ID across all players
        var mech = _players
            .SelectMany(p => p.Units)
            .FirstOrDefault(u => u.Id == standUpCommand.UnitId) as Mech;

        mech?.StandUp(standUpCommand.NewFacing);
        mech?.RegisterStandupAttempt(standUpCommand.MovementTypeAfterStandup);
    }

    internal void OnUnitShutdown(UnitShutdownCommand shutdownCommand)
    {
        // Find the unit with the given ID across all players
        var unit = _players
            .SelectMany(p => p.Units)
            .FirstOrDefault(u => u.Id == shutdownCommand.UnitId);

        if (unit == null) return;

        // Apply shutdown when automatic, voluntary, or avoid-roll failed (i.e., not avoided)
        if (shutdownCommand.IsAutomaticShutdown 
            || shutdownCommand.ShutdownData.Reason == ShutdownReason.Voluntary
            || shutdownCommand.AvoidShutdownRoll?.IsSuccessful == false)
        {
            unit.Shutdown(shutdownCommand.ShutdownData);
        }
    }

    internal void OnMechRestart(UnitStartupCommand restartCommand)
    {
        // Find the unit with the given ID across all players
        var unit = _players
            .SelectMany(p => p.Units)
            .FirstOrDefault(u => u.Id == restartCommand.UnitId);

        if (unit == null
            || restartCommand.IsRestartPossible == false) return;

        // Apply restart to the unit if restart was successful
        if (restartCommand.AvoidShutdownRoll?.IsSuccessful == true
            || restartCommand.IsAutomaticRestart)
        {
            unit.Startup();
        }
    }

    internal void OnHeatUpdate(HeatUpdatedCommand heatUpdatedCommand)
    {
        // Find the unit with the given ID across all players
        var unit = _players
            .SelectMany(p => p.Units)
            .FirstOrDefault(u => u.Id == heatUpdatedCommand.UnitId);

        if (unit == null) return;

        if (unit.HasAppliedHeat) return;

        // Apply heat to the unit using the heat data from the command
        unit.ApplyHeat(heatUpdatedCommand.HeatData);
    }
    
    /// <summary>
    /// Handles a turn ended command by resetting the turn state for all units of the player
    /// </summary>
    /// <param name="playerId">The id of a player who sent a turn has ended command</param>
    internal void OnTurnEnded(Guid playerId)
    {
        var player = _players.FirstOrDefault(p => p.Id == playerId);
        if (player == null) return;
        
        // Reset the turn state for all units of the player
        foreach (var unit in player.Units)
        {
            unit.ResetTurnState();
        }
    }
    
    internal void OnPhysicalAttack(PhysicalAttackCommand attackCommand)
    {
        // No declaration means the unit makes no physical attack, so there is nothing to store.
        if (attackCommand.Declaration is not { } declaration) return;

        var player = _players.FirstOrDefault(p => p.Id == attackCommand.PlayerId);
        var attackerUnit = player?.Units.FirstOrDefault(u => u.Id == attackCommand.UnitId);
        attackerUnit?.DeclarePhysicalAttack(declaration);
    }

    internal void OnAmmoExplosion(AmmoExplosionCommand explosionCommand)
    {
        // Find the unit with the given ID across all players
        var unit = _players
            .SelectMany(p => p.Units)
            .FirstOrDefault(u => u.Id == explosionCommand.UnitId);

        if (unit == null) return;

        // Apply critical hits data
        if (explosionCommand.CriticalHits is { Count: > 0 })
        {
            unit.ApplyCriticalHits(explosionCommand.CriticalHits);
        }
    }

    internal void OnHullBreach(HullBreachCommand hullBreachCommand)
    {
        var unit = _players
            .SelectMany(p => p.Units)
            .FirstOrDefault(u => u.Id == hullBreachCommand.UnitId);

        if (unit == null) return;

        foreach (var breachData in hullBreachCommand.BreachedLocations)
        {
            unit.ApplyHullBreach(breachData);
        }
    }

    internal void OnCriticalHitsResolution(CriticalHitsResolutionCommand criticalHitsCommand)
    {
        // Find the target unit with the given ID across all players
        var unit = _players
            .SelectMany(p => p.Units)
            .FirstOrDefault(u => u.Id == criticalHitsCommand.TargetId);

        if (unit == null) return;

        // Apply the pre-calculated critical hits data
        if (criticalHitsCommand.CriticalHits is { Count: > 0 })
        {
            unit.ApplyCriticalHits(criticalHitsCommand.CriticalHits);
        }
    }

    internal void OnBridgeCollapsed(BridgeCollapsedCommand command)
    {
        var hex = BattleMap?.GetHex(new HexCoordinates(command.Coordinates));
        hex?.RemoveTerrain(MakaMekTerrains.Bridge);
        hex?.AddTerrain(new RubbleTerrain());
    }

    internal void OnUnitDisplaced(DisplaceUnitCommand command)
    {
        if (_players
                .SelectMany(p => p.Units)
                .FirstOrDefault(u => u.Id == command.UnitId) is not Unit unit) return;
        var position = new HexPosition(new HexCoordinates(command.ToCoordinates),
            (HexDirection)command.NewFacing, (HexSurface)command.Surface);
        var hex = BattleMap?.GetHex(position.Coordinates);
        unit.Displace(position, hex);
    }

    /// <summary>
    /// Completes a pending Death From Above jump. The landing is derived from the movement path the
    /// unit recorded during the Movement Phase: its last translation's destination, the approach
    /// facing and the surface still present on the map. The attacker completes its jump; it is not
    /// displaced, so no position travels with the command.
    /// </summary>
    internal void OnDfaLanding(DfaLandingCommand command)
    {
        if (BattleMap is not { } map) return;
        if (_players
                .SelectMany(p => p.Units)
                .FirstOrDefault(u => u.Id == command.UnitId) is not Unit unit) return;
        if (unit.MovementTaken is not { } path) return;
        if (path.GetDfaLandingPosition(map) is not { } landing) return;

        unit.Displace(landing, map.GetHex(landing.Coordinates));
    }

    /// <summary>
    /// Handles a pilot consciousness roll command by updating the pilot's consciousness state
    /// </summary>
    /// <param name="command">The consciousness roll command</param>
    internal void OnPilotConsciousnessRoll(PilotConsciousnessRollCommand command)
    {
        var pilot = _players
            .SelectMany(p => p.Units)
            .Select(u => u.Pilot)
            .FirstOrDefault(p => p?.Id == command.PilotId);
        if (pilot == null) return;

        if (command.IsRecoveryAttempt)
        {
            if (command.IsSuccessful)
                pilot.RecoverConsciousness();
        }
        else
        {
            if (!command.IsSuccessful)
                pilot.KnockUnconscious(Turn);
        }
    }
    
    protected internal CommandValidationResult ValidateCommand(IGameCommand command)
    {
        return command switch
        {
            JoinGameCommand joinGameCommand => ValidateJoinCommand(joinGameCommand),
            UpdatePlayerStatusCommand playerStateCommand => ValidatePlayer(playerStateCommand),
            DeployUnitCommand deployUnitCommand => ValidateDeployCommand(deployUnitCommand),
            TurnIncrementedCommand turnIncrementedCommand => ValidateTurnIncrementedCommand(turnIncrementedCommand),
            SetBattleMapCommand => CommandValidationResult.Valid(),
            GameServerConfigUpdatedCommand => CommandValidationResult.Valid(),
            MoveUnitCommand => CommandValidationResult.Valid(),
            WeaponConfigurationCommand => CommandValidationResult.Valid(),
            WeaponAttackDeclarationCommand attackCommand => ValidateWeaponAttackDeclarationCommand(attackCommand),
            WeaponAttackResolutionCommand => CommandValidationResult.Valid(),
            PhysicalAttackCommand => CommandValidationResult.Valid(),
            PhysicalAttackResolutionCommand => CommandValidationResult.Valid(),
            HeatUpdatedCommand => CommandValidationResult.Valid(),
            TurnEndedCommand => CommandValidationResult.Valid(),
            RequestGameLobbyStatusCommand => CommandValidationResult.Valid(),
            MechFallCommand => CommandValidationResult.Valid(),
            MechSkidCommand => CommandValidationResult.Valid(),
            TryStandupCommand => CommandValidationResult.Valid(),
            MechStandUpCommand => CommandValidationResult.Valid(),
            UnitShutdownCommand => CommandValidationResult.Valid(),
            UnitStartupCommand => CommandValidationResult.Valid(),
            PilotConsciousnessRollCommand => CommandValidationResult.Valid(),
            ShutdownUnitCommand => CommandValidationResult.Valid(),
            StartupUnitCommand => CommandValidationResult.Valid(),
            AmmoExplosionCommand => CommandValidationResult.Valid(),
            CriticalHitsResolutionCommand => CommandValidationResult.Valid(),
            HullBreachCommand => CommandValidationResult.Valid(),
            PlayerLeftCommand => CommandValidationResult.Valid(),
            GameEndedCommand => CommandValidationResult.Valid(),
            BridgeCollapsedCommand => CommandValidationResult.Valid(),
            DisplaceUnitCommand => CommandValidationResult.Valid(),
            DfaLandingCommand => CommandValidationResult.Valid(),
            _ => CommandValidationResult.Invalid(ErrorCode.ValidationFailed)
        };
    }

    private CommandValidationResult ValidatePlayer(UpdatePlayerStatusCommand updatePlayerStateCommand)
    {
        var player = _players.FirstOrDefault(p => p.Id == updatePlayerStateCommand.PlayerId);
        return player != null
            ? CommandValidationResult.Valid()
            : CommandValidationResult.Invalid(ErrorCode.ValidationFailed);
    }

    protected internal virtual bool ShouldHandleCommand(IGameCommand command)
    {
        return command.GameOriginId != Id && command.GameOriginId != Guid.Empty;
    }

    private CommandValidationResult ValidateJoinCommand(JoinGameCommand joinCommand)
    {
        var newPlayerResult = ValidateNewPlayer(joinCommand);
        return newPlayerResult.IsValid
            ? ValidateForceBattleValue(joinCommand)
            : newPlayerResult;
    }

    private CommandValidationResult ValidateNewPlayer(JoinGameCommand joinCommand)
    {
        var existingPlayer = _players.FirstOrDefault(p => p.Id == joinCommand.PlayerId);
        if (existingPlayer == null) return CommandValidationResult.Valid();
        Logger.LogPlayerAlreadyJoinedGame(joinCommand.PlayerName);
        return CommandValidationResult.Invalid(ErrorCode.ValidationFailed);
    }

    private CommandValidationResult ValidateForceBattleValue(JoinGameCommand joinCommand)
    {
        if (MaxBattleValuePerPlayer is not { } maxBattleValue)
            return CommandValidationResult.Valid();

        try
        {
            var totalBattleValue = 0;
            foreach (var unitData in joinCommand.Units)
            {
                var unit = _mechFactory.Create(unitData);
                totalBattleValue += BattleValueCalculator.CalculateBattleValue(unit).Total;
            }

            return totalBattleValue > maxBattleValue
                ? CommandValidationResult.Invalid(ErrorCode.BattleValueLimitExceeded)
                : CommandValidationResult.Valid();
        }
        catch (Exception ex) when (ex is ArgumentException
                                   or InvalidOperationException
                                   or NotSupportedException
                                   or KeyNotFoundException)
        {
            Logger.LogForceBattleValueValidationFailed(joinCommand.PlayerName, ex.Message);
            return CommandValidationResult.Invalid(ErrorCode.ValidationFailed);
        }
    }

    private CommandValidationResult ValidateDeployCommand(DeployUnitCommand deployUnitCommand)
    {
        var position = new HexCoordinates(deployUnitCommand.Position);
        if (!position.IsOccupied(this))
        {
            return deployUnitCommand.PlayerId != Guid.Empty
                ? CommandValidationResult.Valid()
                : CommandValidationResult.Invalid(ErrorCode.ValidationFailed);
        }
        Logger.LogHexAlreadyOccupied(position);
        return CommandValidationResult.Invalid(ErrorCode.ValidationFailed);
    }

    /// <summary>
    /// Validates the serialized weapon locations used to resolve an attack.
    /// </summary>
    private static CommandValidationResult ValidateWeaponAttackDeclarationCommand(
        WeaponAttackDeclarationCommand command)
    {
        // An empty target list is a valid way to declare that a unit will not attack.
        if (command.WeaponTargets is null || command.WeaponTargets.Count == 0)
            return CommandValidationResult.Valid();

        return command.WeaponTargets.Any(target =>
                target is null || target.Weapon is null || target.Weapon.Assignments is not { Count: > 0 })
            ? CommandValidationResult.Invalid(ErrorCode.ValidationFailed)
            : CommandValidationResult.Valid();
    }
    
    protected internal CommandValidationResult ValidateTurnIncrementedCommand(TurnIncrementedCommand command)
    {
        // Validate that the turn number is only incremented by 1
        return command.TurnNumber == Turn + 1
            ? CommandValidationResult.Valid()
            : CommandValidationResult.Invalid(ErrorCode.InvalidGameState);
    }

    protected internal void RecordCommand(IGameCommand command)
    {
        _commandLog.Add(command);
        _commandSubject.OnNext(command);
    }

    /// <summary>
    /// Disposes this game's command subject and releases the transport subscription. Called from
    /// <see cref="Dispose()"/>, so a disposal path can never leave a live subscriber behind.
    /// Idempotent: repeated calls (for example a derived <c>Dispose</c> followed by the base
    /// implementation) dispose the subject only once.
    /// </summary>
    protected void DisposeCommandResources()
    {
        if (_commandResourcesDisposed) return;
        _commandResourcesDisposed = true;
        UnsubscribeFromCommands();
        _commandSubject.OnCompleted();
        _commandSubject.Dispose();
    }

    /// <summary>
    /// Releases the resources this game owns. The owned Rx subjects are disposed here so a
    /// derived game only overrides this to release its own extras and then calls the base
    /// implementation. Injected collaborators (logger, calculators, command publisher) are not
    /// owned by the game and are left for the container or the caller that created them.
    /// </summary>
    protected virtual void Dispose(bool disposing)
    {
        if (!disposing || _disposed) return;
        _disposed = true;

        DisposeCommandResources();
        _phaseStepStateSubject.OnCompleted();
        _phaseStepStateSubject.Dispose();
        _phaseSubject.OnCompleted();
        _phaseSubject.Dispose();
        _turnSubject.OnCompleted();
        _turnSubject.Dispose();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    public abstract void HandleCommand(IGameCommand command);

    protected abstract PlayerControlType? GetLocalPlayerControlType(Guid playerId);
}
