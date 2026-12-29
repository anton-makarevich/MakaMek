using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Mechanics.PhysicalAttacks;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Core.Events;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Dice;
using Sanet.MakaMek.Core.Models.Game.Mechanics;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Modifiers;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Modifiers.Attack;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Modifiers.Penalties.HeatPenalties;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Modifiers.Penalties.MovementPenalties;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units.Components;
using Sanet.MakaMek.Core.Models.Units.Components.Engines;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Core.Models.Units;

public abstract class Unit : IUnit
{
    internal readonly Dictionary<PartLocation, UnitPart> _parts;
    private readonly Queue<UiEvent> _notifications = new();
    private readonly List<UiEvent> _events = [];

    public Hex? Hex { get; private set; }

    protected Unit(string chassis, string model, int tonnage,
        IEnumerable<UnitPart> parts,
        Guid? id = null,
        string? name = null)
    {
        Chassis = chassis;
        Model = model;
        Name = name ?? "";
        Tonnage = tonnage;
        _parts = parts.ToDictionary(p => p.Location, p => p);
        // Set the Unit reference for each part
        foreach (var part in _parts.Values)
        {
            part.Unit = this;
        }

        if (id.HasValue)
        {
            Id = id.Value;
        }

        WeaponAttackState = new UnitWeaponAttackState();
    }

    public string Chassis { get; }
    public string Model { get; }

    public string Name
    {
        get => !string.IsNullOrWhiteSpace(field) ? field : $"{Chassis} {Model}";
        set;
    }

    public int Tonnage { get; }

    public IPlayer? Owner { get; internal set; }

    /// <summary>
    /// Gets the weapon attack state for this unit, tracking weapon selections and targeting
    /// </summary>
    public UnitWeaponAttackState WeaponAttackState { get; }

    private bool _isDestroyedOutright;
    private bool _wasDestroyed;

    /// <summary>
    /// Gets the unit's status as a projection of its underlying facts.
    /// Destroyed takes precedence over NotDeployed, which takes precedence over OutOfCommission;
    /// otherwise the combat flags are combined.
    /// </summary>
    public UnitStatus Status
    {
        get
        {
            if (IsDestroyed) return UnitStatus.Destroyed;
            if (!IsDeployed) return UnitStatus.NotDeployed;
            if (IsOutOfCommission) return UnitStatus.OutOfCommission;

            var status = IsShutdown ? UnitStatus.Shutdown : UnitStatus.Active;
            if (IsProne) status |= UnitStatus.Prone;
            if (IsImmobile) status |= UnitStatus.Immobile;
            return status;
        }
    }

    /// <summary>
    /// Gets whether the unit was destroyed outright without a damage path.
    /// </summary>
    public bool IsDestroyedOutright => _isDestroyedOutright;

    /// <summary>
    /// Gets whether the unit's type-specific structural facts destroy it.
    /// </summary>
    protected virtual bool IsDestroyedByCriticalDamage => false;

    /// <summary>
    /// Gets whether the unit is destroyed, derived from its underlying facts.
    /// </summary>
    public bool IsDestroyed => _isDestroyedOutright || IsDestroyedByCriticalDamage;

    /// <summary>
    /// Gets whether the unit is prone. Keep the default
    /// <c>false</c> and override it in their own type.
    /// </summary>
    public virtual bool IsProne => false;

    /// <summary>
    /// Gets whether the unit is standing: on the board, not destroyed, not shut down and not prone.
    /// </summary>
    public bool IsStanding => !IsDestroyed && !IsShutdown && !IsProne && Position is not null;

    /// <summary>
    /// Data about the current shutdown state, if any
    /// </summary>
    public ShutdownData? CurrentShutdownData { get; private set; }

    /// <summary>
    /// Gets whether the unit is shutdown. Returns true if shutdown data is present.
    /// </summary>
    public bool IsShutdown => CurrentShutdownData.HasValue;

    /// <summary>
    /// Gets whether the unit is immobile.
    /// </summary>
    public virtual bool IsImmobile => false;

    public bool IsOutOfCommission => IsDestroyed || Pilot?.IsDead == true;

    public WeightClass Class => Tonnage.ToWeightClass();

    /// <summary>
    /// Gets the unit's height in levels. Used for line of sight calculations.
    /// </summary>
    public abstract int Height { get; }

    /// <summary>
    /// Whether the unit is completely submerged in water.
    /// A unit is submerged when water depth equals or exceeds its height.
    /// Height already accounts for prone/standing state.
    /// </summary>
    public bool IsSubmerged
    {
        get
        {
            var waterDepth = Hex?.GetWaterDepth();
            if (waterDepth is null) return false;
            return waterDepth >= Height;
        }
    }

    /// <summary>
    /// Maximum per-hex elevation change allowed for forward movement.
    /// </summary>
    public virtual int MaxLevelChangeForward => 0;

    /// <summary>
    /// Maximum per-hex elevation change allowed for backward movement.
    /// </summary>
    public virtual int MaxLevelChangeBackward => 0;

    private IReadOnlyList<Weapon>? _availableWeaponsCache;

    /// <summary>
    /// Invalidates the cached available weapons list. Call this whenever weapon availability
    /// may change (e.g., after damage, critical hits, or ammo depletion).
    /// </summary>
    private void InvalidateAvailableWeaponsCache()
    {
        _availableWeaponsCache = null;
    }

    /// <summary>
    /// Returns a lazily‑cached list of this unit's available weapons (IsAvailable == true).
    /// Cache is cleared when ResetPhaseState is called or when weapon availability changes.
    /// </summary>
    public IReadOnlyList<Weapon> GetAvailableWeapons()
    {
        // Use cached list if present
        if (_availableWeaponsCache != null)
            return _availableWeaponsCache;

        // Compute and cache
        var weapons = GetAllComponents<Weapon>()
            .Where(w => w.IsAvailable)
            .ToList();
        _availableWeaponsCache = weapons;
        return weapons;
    }

    /// <summary>
    /// Returns the distinct mount locations of all weapons that have fired this turn.
    /// </summary>
    public IReadOnlyCollection<PartLocation> GetFiredWeaponLocations()
    {
        return GetAllComponents<Weapon>()
            .Where(w => w.HasFiredThisTurn)
            .SelectMany(w => w.GetLocations())
            .Distinct()
            .ToList();
    }

    /// <summary>
    /// Determines if this unit can have partial cover from elevation.
    /// Only standing mechs can have partial cover.
    /// </summary>
    public virtual bool CanHavePartialCover => false;

    // Base movement (walking)
    protected int BaseMovement
    {
        get
        {
            if (Tonnage <= 0) return 0;
            var engine = GetComponentsAtLocation<Engine>(PartLocation.CenterTorso).FirstOrDefault();
            if (engine == null) return 0;
            return engine.Rating / Tonnage;
        }
    }
    
    // Modified movement after applying effects (defaults to base movement)
    protected int ModifiedMovement => Math.Max(0, DamageReducedMovement 
        - (MovementHeatPenalty?.Value ?? 0));
    public virtual int DamageReducedMovement => BaseMovement;

    // Movement heat penalty
    public virtual HeatMovementPenalty? MovementHeatPenalty => null;
    
    // Attack heat penalty
    public virtual HeatRollModifier? AttackHeatPenalty => null;
    
    // Engine heat penalty due to engine damage
    public virtual EngineHeatPenalty? EngineHeatPenalty => null;
    
    public virtual IReadOnlyList<RollModifier> MovementModifiers => [];

    public virtual IReadOnlyList<RollModifier> GetAttackModifiers(PartLocation location)
    {
        return [];
    }

    // Movement capabilities
    public virtual int GetMovementPoints(MovementType _)
    {
        return Math.Max(0, ModifiedMovement - MovementPointsSpent);
    }
    
    public virtual IReadOnlyList<MovementType> GetAvailableMovementTypes()
    {
        return [MovementType.Walk];
    }
    
    // Could be moved to ViewModel as those are presentation only
    public int AvailableWalkingPoints => GetMovementPoints(MovementType.Walk);
    public int AvailableRunningPoints => GetMovementPoints(MovementType.Run);
    public int AvailableJumpingPoints => GetMovementPoints(MovementType.Jump);

    /// <summary>
    /// Determines if the unit can move backward with the given movement type
    /// </summary>
    public abstract bool CanMoveBackward(MovementType type);

    /// <summary>
    /// Determines if the unit is in a minimum movement situation (1 MP available at the beginning  of the turn)
    /// </summary>
    public virtual bool IsMinimumMovement =>
        ModifiedMovement == 1
        && (MovementTaken == null || MovementTaken.TotalCost == 0);
    
    // Location and facing
    public virtual HexPosition? Position { get; protected set; }
    public virtual HexDirection? Facing => Position?.Facing;

    public bool IsDeployed => Position != null;

    public void Deploy(HexPosition position, Hex? hex)
    {
        if (Position != null)
        {
            throw new InvalidOperationException($"{Name} is already deployed.");
        }
        Position = position;
        Hex = hex;
    }
    
    /// <summary>
    /// Removes the unit from the board
    /// </summary>
    public void RemoveFromBoard()
    {
        Position = null;
        Hex = null;
    }

    internal void Displace(HexPosition newPosition, Hex? newHex)
    {
        Position = newPosition;
        Hex = newHex;
    }

    // Heat management
    public int CurrentHeat { get; private set; }
    public int HeatDissipation => GetAvailableComponents<HeatSink>().Sum(hs => hs.HeatDissipation)
                                  + EngineHeatSinks; // Engine heat sinks
    public int DesignHeatDissipation => GetAllComponents<HeatSink>().Sum(hs => hs.HeatDissipation)
                                        + EngineHeatSinks;

    public virtual int EngineHeatSinks => 0;

    protected virtual int GetWaterHeatDissipationBonus(IRulesProvider rulesProvider)
    {
        return 0;
    }

    /// <summary>
    /// Calculates and returns heat data for this unit
    /// </summary>
    /// <returns>A HeatData object containing all heat sources and dissipation information</returns>
    public HeatData GetHeatData(IRulesProvider rulesProvider)
    {
        var movementHeatSources = new List<MovementHeatData>();
        var weaponHeatSources = new List<WeaponHeatData>();

        // Calculate movement heat
        if (MovementTaken!=null)
        {
            var movementHeatPoints = rulesProvider.GetMovementHeatPoints(MovementTaken.MovementType, MovementPointsSpent);

            if (movementHeatPoints > 0)
            {
                movementHeatSources.Add(new MovementHeatData
                {
                    MovementType = MovementTaken.MovementType,
                    MovementPointsSpent = MovementPointsSpent,
                    HeatPoints = movementHeatPoints
                });
            }
        }

        // Calculate weapon heat for weapons with targets
        var weaponTargets = DeclaredWeaponTargets??[];

        foreach (var weaponTarget in weaponTargets)
        {
            var primaryAssignment = weaponTarget.Weapon.Assignments is { Count: > 0 } assignments
                ? assignments[0]
                : null;
            var weapon = primaryAssignment != null ?
                GetMountedComponentAtLocation<Weapon>(primaryAssignment.Location, primaryAssignment.FirstSlot) :
                null;
            if (weapon == null) continue; // should it be available also?

            if (weapon.Heat <= 0) continue;
            weaponHeatSources.Add(new WeaponHeatData
            {
                WeaponName = weapon.Name,
                HeatPoints = weapon.Heat
            });
        }

        // Get heat dissipation
        var heatSinks = GetAvailableComponents<HeatSink>().Count();
        var engineHeatSinks = EngineHeatSinks;
        var heatDissipation = HeatDissipation;
        var waterDissipationBonus = GetWaterHeatDissipationBonus(rulesProvider);
        var dissipationData = new HeatDissipationData
        {
            HeatSinks = heatSinks,
            EngineHeatSinks = engineHeatSinks,
            DissipationPoints = heatDissipation + waterDissipationBonus,
            WaterDissipationBonus = waterDissipationBonus
        };

        // Get external heat sources (from weapons like Flamers)
        var externalHeatSources = new List<ExternalHeatData>(_turnExternalHeat);

        return new HeatData
        {
            ExternalHeatCap = rulesProvider.GetExternalHeatCap(),
            MovementHeatSources = movementHeatSources,
            WeaponHeatSources = weaponHeatSources,
            ExternalHeatSources = externalHeatSources,
            DissipationData = dissipationData,
            EngineHeatSource = EngineHeatPenalty
        };
    }
    
    public int GetProjectedHeatValue(IRulesProvider rulesProvider)
    {
        if (HasAppliedHeat)
        {
            return CurrentHeat;
        }

        var heatData = GetHeatData(rulesProvider);

        var movementHeat = heatData.MovementHeatSources.Sum(source => source.HeatPoints);

        var weaponHeat = HasDeclaredWeaponAttack
            ? heatData.WeaponHeatSources.Sum(source => source.HeatPoints)
            : WeaponAttackState.SelectedWeapons.Sum(weapon => weapon.Heat);

        var engineHeat = heatData.EngineHeatSource?.Value ?? 0;

        return CurrentHeat + movementHeat + weaponHeat + engineHeat;
    }
    
    public void ApplyHeat(HeatData heatData)
    {
        CurrentHeat = Math.Max(0,
            CurrentHeat 
            + heatData.TotalHeatPoints 
            - heatData.TotalHeatDissipationPoints);
        ApplyHeatEffects();
        HasAppliedHeat = true;
        _turnExternalHeat.Clear();
    }

    protected abstract void ApplyHeatEffects();
    
    // Parts management
    public IReadOnlyDictionary<PartLocation, UnitPart> Parts => _parts;
    public Guid Id { get; private set; } = Guid.Empty;
    public IPilot? Pilot { get; private set; }

    /// <summary>
    /// Assigns a pilot to this unit
    /// </summary>
    /// <param name="pilot">The pilot to assign</param>
    public void AssignPilot(IPilot pilot)
    {
        // If this unit already has a pilot, unassign it first
        if (Pilot is not null)
        {
            Pilot.AssignedTo = null;
        }

        // If the new pilot is already assigned to another unit, unassign it first
        pilot.AssignedTo?.UnassignPilot();

        // Assign the pilot to this unit
        Pilot = pilot;

        // Set the bidirectional relationship
        Pilot.AssignedTo = this;
        OnPilotStateChanged();
    }

    /// <summary>
    /// Unassigns the current pilot from this unit
    /// </summary>
    public void UnassignPilot()
    {
        if (Pilot?.AssignedTo != null) Pilot.AssignedTo = null;
        Pilot = null;
        OnPilotStateChanged();
    }

    // Armor and Structure totals
    public int TotalMaxArmor => _parts.Values.Sum(p => p.MaxArmor + GetRearArmor(p, rearArmor => rearArmor.MaxRearArmor));
    public int TotalCurrentArmor => _parts.Values.Sum(p => p.CurrentArmor + GetRearArmor(p, rearArmor => rearArmor.CurrentRearArmor));
    public int TotalMaxStructure => _parts.Values.Sum(p => p.MaxStructure);
    public int TotalCurrentStructure => _parts.Values.Sum(p => p.CurrentStructure);

    private static int GetRearArmor(UnitPart part, Func<Torso, int> selector) =>
        part is Torso torso ? selector(torso) : 0;

    // Movement tracking
    public int MovementPointsSpent => MovementTaken?.TotalCost ?? 0;
    public bool IsSkidding => MovementTaken?
        .Segments.Any(s => s.Events.Any(e => e.Type == SegmentEventType.Skid))
                              ?? false;
    public MovementPath? MovementTaken { get; protected set; }

    public bool HasMoved { get; private set; }

    // Damage tracking
    public int TotalPhaseDamage { get; private set; }

    /// <summary>
    /// Tracks external heat applied to this unit during the current phase (e.g., from Flamers)
    /// </summary>
    private readonly List<ExternalHeatData> _turnExternalHeat = [];

    /// <summary>
    /// Indicates whether this unit has declared weapon attacks for the current turn
    /// </summary>
    public bool HasDeclaredWeaponAttack => DeclaredWeaponTargets != null;

    /// <summary>
    /// Indicates whether this unit has declared an actual physical attack for the current turn.
    /// </summary>
    public bool HasDeclaredPhysicalAttack =>
        DeclaredPhysicalAttack is { AttackType: not PhysicalAttackType.NoAttack };

    /// <inheritdoc />
    public bool HasSkippedPhysicalAttack =>
        DeclaredPhysicalAttack is { AttackType: PhysicalAttackType.NoAttack };

    /// <inheritdoc />
    public void SkipPhysicalAttack()
    {
        if (DeclaredPhysicalAttack is not null) return;

        DeclaredPhysicalAttack = new PhysicalAttackDeclarationData
        {
            AttackType = PhysicalAttackType.NoAttack,
            AttackerLimbs = [],
            TargetId = Guid.Empty
        };
    }

    /// <summary>
    /// Whether the unit has a pending movement-origin physical attack (Charge or DFA) for the
    /// current turn. Such a declaration is made while moving and blocks weapon firing and other
    /// physical attacks until it resolves or the attacker is destroyed.
    /// </summary>
    public bool HasPendingMovementAttack => DeclaredPhysicalAttack.IsMovementAttack();

    /// <summary>
    /// Indicates whether this unit has applied heat for the current turn
    /// </summary>
    public bool HasAppliedHeat { get; private set; }

    /// <summary>
    /// Collection of weapon targeting data for the current attack declaration
    /// </summary>
    public IReadOnlyList<WeaponTargetData>? DeclaredWeaponTargets { get; private set; }

    /// <summary>
    /// The physical attack declaration for this unit's current turn, including an explicit NoAttack
    /// declaration when it skips. Null means no declaration was made. It survives phase resets and
    /// is cleared only by <see cref="ResetTurnState"/>.
    /// </summary>
    public PhysicalAttackDeclarationData? DeclaredPhysicalAttack { get; private set; }

    private void ResetMovement()
    {
        MovementTaken = null;
        HasMoved = false;
    }
    
    /// <summary>
    /// Resets the turn state for the unit
    /// </summary>
    public virtual void ResetTurnState()
    {
        ResetMovement();
        HasAppliedHeat = false;
        ResetWeaponsTargets();
        foreach (var weapon in GetAllComponents<Weapon>())
            weapon.ClearFiredState();
        ResetPhysicalAttackDeclaration();
        ClearEvents();
    }

    /// <summary>
    /// Resets the phase state for the unit
    /// </summary>
    public void ResetPhaseState()
    {
        TotalPhaseDamage = 0;
        // Invalidate cached available weapons – they may have changed due to damage or ammo use
        InvalidateAvailableWeaponsCache();
    }

    /// <summary>
    /// Adds external heat to this unit from a weapon attack
    /// </summary>
    /// <param name="weaponName">Name of the weapon applying external heat</param>
    /// <param name="heatPoints">Amount of external heat to apply</param>
    public void AddExternalHeat(string weaponName, int heatPoints)
    {
        if (heatPoints <= 0) return;

        _turnExternalHeat.Add(new ExternalHeatData
        {
            WeaponName = weaponName,
            HeatPoints = heatPoints
        });
    }
    
    private void ResetWeaponsTargets()
    {
        DeclaredWeaponTargets = null;
    }

    private void ResetPhysicalAttackDeclaration()
    {
        DeclaredPhysicalAttack = null;
        ClearAirborneLevel();
    }

    /// <summary>
    /// Returns the unit to a grounded position once its pending movement-origin attack ends.
    /// The airborne level exists only while the DFA approach position is authoritative.
    /// </summary>
    private void ClearAirborneLevel()
    {
        if (Position is { AirborneLevel: not null } position)
            Position = position with { AirborneLevel = null };
    }

    /// <summary>
    /// Declares weapon attacks against target units
    /// </summary>
    /// <param name="weaponTargets">The weapon target data containing weapon locations, slots, and target IDs</param>
    public void DeclareWeaponAttack(List<WeaponTargetData> weaponTargets)
    {
        if (!IsDeployed)
        {
            throw new InvalidOperationException("Unit is not deployed.");
        }

        var validatedWeaponTargets = new List<WeaponTargetData>();

        foreach (var weaponTarget in weaponTargets)
        {
            var primaryAssignment = weaponTarget.Weapon.Assignments is { Count: > 0 } assignments
                ? assignments[0]
                : null;
            if (primaryAssignment == null)
                continue;

            var mountedWeapon = GetMountedComponentAtLocation<Weapon>(
                primaryAssignment.Location,
                primaryAssignment.FirstSlot);

            if (mountedWeapon == null || mountedWeapon.Name != weaponTarget.Weapon.Name)
                continue;

            var declaredSlots = primaryAssignment.GetSlots();
            var mountedSlotsAtLocation = mountedWeapon.GetMountedAtLocationSlots(primaryAssignment.Location);
            if (!declaredSlots.SequenceEqual(mountedSlotsAtLocation))
                continue;

            validatedWeaponTargets.Add(weaponTarget);
        }

        // Store weapon targets
        DeclaredWeaponTargets = validatedWeaponTargets.AsReadOnly();
    }

    /// <summary>
    /// Declares a physical attack against a target unit for the current turn.
    /// A unit may declare only one physical attack per turn: once a declaration is stored,
    /// further attempts are ignored until the turn state is reset.
    /// </summary>
    /// <param name="declaration">The declared attack type, attacker limbs and target unit id</param>
    public void DeclarePhysicalAttack(PhysicalAttackDeclarationData declaration)
    {
        if (!IsDeployed)
        {
            throw new InvalidOperationException("Unit is not deployed.");
        }

        // Single declaration limit: the first declaration of the turn wins, including a skip.
        if (DeclaredPhysicalAttack is not null) return;

        DeclaredPhysicalAttack = declaration with
        {
            AttackerLimbs = new List<PartLocation>(declaration.AttackerLimbs).AsReadOnly()
        };
    }

    /// <summary>
    /// Marks the unit destroyed without a damage path. A rule that destroys a unit outright (for
    /// example a DFA attacker with no legal landing hex, Total Warfare p. 150) uses this instead
    /// of fabricating damage. Idempotent.
    /// </summary>
    public void MarkDestroyed()
    {
        if (_isDestroyedOutright) return;
        _isDestroyedOutright = true;
        UpdateDestructionTransition();
    }

    // Methods
    // Status management
    public virtual void Startup()
    {
        if (!IsShutdown) return;
        CurrentShutdownData = null;
    }

    /// <summary>
    /// Determines if this unit can fire weapons. Override in derived classes for specific rules.
    /// A unit with a pending Charge or DFA cannot fire: the movement declaration replaces its
    /// weapon attack for the turn.
    /// </summary>
    public virtual bool CanFireWeapons => !IsImmobile && !IsDestroyed && !HasPendingMovementAttack;
    
    /// <summary>
    /// Shuts down the unit with specific shutdown data
    /// </summary>
    /// <param name="shutdownData">Information about the shutdown event</param>
    public virtual void Shutdown(ShutdownData shutdownData)
    {
        if (IsDestroyed || IsShutdown) return;
        CurrentShutdownData = shutdownData;
    }

    /// <summary>
    /// Applies pre-calculated damage to hit locations. Critical hits should be applied separately via ApplyCriticalHits.
    /// </summary>
    /// <param name="hitLocations">Hit locations with pre-calculated armor and structure damage</param>
    /// <param name="hitDirection">Direction of the hit for armor calculations</param>
    public void ApplyDamage(List<LocationHitData> hitLocations, HitDirection hitDirection)
    {
        foreach (var hitLocation in hitLocations)
        {
            foreach (var locationDamage in hitLocation.Damage)
            {
                if (!_parts.TryGetValue(locationDamage.Location, out var targetPart)) continue;
    
                // Apply pre-calculated armor and structure damage
                var totalDamage = locationDamage.ArmorDamage + locationDamage.StructureDamage;
    
                // Track total damage for this phase
                TotalPhaseDamage += totalDamage;
    
                // Apply the damage 
                targetPart.ApplyDamage(totalDamage, hitDirection);
            }
        }
        
        OnDamageResolved();
    }

    /// <summary>
    /// Applies the structural consequences of part destruction (for example blowing off an arm
    /// when a side torso is destroyed) and refreshes the destruction transition.
    /// Call after mutating parts/components outside normal damage flows.
    /// </summary>
    public void UpdateDestroyedStatus()
    {
        ApplyStructuralConsequences();
        UpdateDestructionTransition();
    }

    /// <summary>
    /// Applies type-specific structural consequences of destroyed parts.
    /// </summary>
    protected abstract void ApplyStructuralConsequences();

    /// <summary>
    /// Runs destruction side effects once when <see cref="IsDestroyed"/> flips from false to true.
    /// </summary>
    private void UpdateDestructionTransition()
    {
        var destroyed = IsDestroyed;
        if (destroyed == _wasDestroyed) return;
        _wasDestroyed = destroyed;
        if (!destroyed) return;

        // A movement-origin declaration is voided without resolution when its attacker is
        // destroyed. Other declarations stay for the resolution phase to skip.
        VoidPendingMovementAttack();

        AddEvent(new UiEvent(UiEventType.UnitDestroyed, Name));
    }

    private void VoidPendingMovementAttack()
    {
        if (!HasPendingMovementAttack) return;

        DeclaredPhysicalAttack = null;
        ClearAirborneLevel();
    }

    /// <summary>
    /// Notifies the unit that its pilot's state changed (for example, the pilot died outside a damage flow).
    /// A charge cannot resolve without a pilot and is cancelled; a pending DFA stays so the physical
    /// attack phase can still ground the attacker with its mandatory miss fall.
    /// </summary>
    internal void OnPilotStateChanged()
    {
        if (IsOutOfCommission && DeclaredPhysicalAttack is { AttackType: PhysicalAttackType.Charge })
            VoidPendingMovementAttack();

        UpdateDestructionTransition();
    }

    /// <summary>
    /// Restores the unit's serialized facts. Position and pilot are deliberately not restored.
    /// </summary>
    internal void RestoreFacts(UnitStateData? state)
    {
        CurrentHeat = state?.CurrentHeat ?? 0;
        CurrentShutdownData = state?.ShutdownData;
        _isDestroyedOutright = state?.IsDestroyedOutright ?? false;
    }

    /// <summary>
    /// Finishes restoring the unit without emitting transition events for the restored facts.
    /// </summary>
    internal void CompleteRestoreState()
    {
        ApplyStructuralConsequences();
        _wasDestroyed = IsDestroyed;
    }

    /// <summary>
    /// Applies a hull breach to a specific location, flooding its components and applying consequences.
    /// </summary>
    public void ApplyHullBreach(LocationHullBreachData breachData)
    {
        if (!_parts.TryGetValue(breachData.Location, out var targetPart)) return;

        targetPart.ApplyBreach();

        // If the breached location contains engine slots, apply that many hits to the engine
        if (breachData.EngineHitsApplied > 0)
        {
            var engine = GetComponentsAtLocation<Engine>(breachData.Location).FirstOrDefault();
            if (engine != null)
            {
                for (var i = 0; i < breachData.EngineHitsApplied; i++)
                {
                    engine.Hit();
                }
            }
        }

        OnDamageResolved();
    }

    /// <summary>
    /// Applies pre-calculated critical hits data to the unit
    /// </summary>
    /// <param name="criticalHitsData">Pre-calculated critical hits data from the server</param>
    public void ApplyCriticalHits(List<LocationCriticalHitsData> criticalHitsData)
    {
        foreach (var locationData in criticalHitsData)
        {
            if (!_parts.TryGetValue(locationData.Location, out var targetPart)) continue;

            // Handle blown-off parts
            if (locationData.IsBlownOff)
            {
                targetPart.BlowOff();
                continue;
            }

            // Apply critical hits to specific components
            if (locationData.HitComponents == null) continue;
            foreach (var componentHit in locationData.HitComponents)
            {
                ApplyComponentCriticalHit(targetPart, componentHit);
            }
        }

        OnDamageResolved();
    }

    private void ApplyComponentCriticalHit(UnitPart targetPart, ComponentHitData componentHit)
    {
        targetPart.CriticalHit(componentHit.Slot);
        if (componentHit.ExplosionDamage <= 0
            || componentHit.ExplosionDamageDistribution.Length == 0) return;

        // Trigger explosion event
        AddEvent(new UiEvent(UiEventType.Explosion, targetPart.Name));

        // Apply explosion damage if present and enabled
        foreach (var explosionDamage in componentHit.ExplosionDamageDistribution)
        {
            ApplyExplosionDamage(explosionDamage);
        }
    }

    private void ApplyExplosionDamage(LocationDamageData explosionDamage)
    {
        if (!_parts.TryGetValue(explosionDamage.Location, out var damagedPart)
            || explosionDamage.StructureDamage <= 0) return;

        // Explosion damage bypasses armor and only affects structure
        damagedPart.ApplyDamage(explosionDamage.StructureDamage, HitDirection.Front, true);

        // Track explosion damage in total phase damage
        TotalPhaseDamage += explosionDamage.StructureDamage;
    }

    /// <summary>
    /// Refreshes the derived state after a damage flow: destroyed status, the weapon cache and
    /// the destroy event.
    /// </summary>
    private void OnDamageResolved()
    {
        ApplyStructuralConsequences();

        // Invalidate cache since damage may have destroyed or disabled weapons
        InvalidateAvailableWeaponsCache();

        UpdateDestructionTransition();
    }
    
    // Different unit types will have different damage transfer patterns
    public abstract PartLocation? GetTransferLocation(PartLocation location);

    public IEnumerable<T> GetAllComponents<T>() where T : Component
    {
        return Parts.Values
            .SelectMany(p => p.GetComponents<T>().Where(c => c.IsMounted))
            .Distinct();
    }
    
    public IEnumerable<T> GetAvailableComponents<T>() where T : Component
    {
        return GetAllComponents<T>().Where(c => c.IsAvailable).ToList();
    }

    public bool HasAvailableComponent<T>() where T : Component
    {
        return GetAllComponents<T>().Any(c => c is { IsActive: true, IsAvailable: true });
    }

    /// <summary>
    /// Determines if the unit has any ammunition-carrying weapons with remaining ammo
    /// </summary>
    public bool HasAmmo => HasAvailableComponent<Ammo>();
    
    /// <summary>
    /// Gets all ammo components compatible with the specified weapon
    /// </summary>
    /// <param name="weapon">The weapon to find ammo for</param>
    /// <returns>A collection of ammo components that can be used by the weapon</returns>
    public IEnumerable<Ammo> GetAmmoForWeapon(Weapon weapon)
    {
        if (!weapon.RequiresAmmo)
            return [];
            
        return GetAllComponents<Ammo>()
            .Where(a => a.ComponentType == weapon.AmmoType && a.IsAvailable);
    }
    
    /// <summary>
    /// Gets the total number of remaining shots for a specific weapon
    /// </summary>
    /// <param name="weapon">The weapon to check ammo for</param>
    /// <returns>The total number of remaining shots, or -1 if the weapon doesn't require ammo</returns>
    public int GetRemainingAmmoShots(Weapon weapon)
    {
        if (!weapon.RequiresAmmo)
            return -1;
            
        return GetAmmoForWeapon(weapon).Sum(a => a.RemainingShots);
    }
    
    /// <summary>
    /// Gets all components at a specific location
    /// </summary>
    /// <param name="location">The location to check</param>
    /// <returns>All components at the specified location</returns>
    public IEnumerable<Component> GetComponentsAtLocation(PartLocation location)
    {
        return _parts.TryGetValue(location, out var part) ? part.Components : [];
    }

    /// <summary>
    /// Gets components of a specific type at a specific location
    /// </summary>
    /// <typeparam name="T">The type of component to find</typeparam>
    /// <param name="location">The location to check</param>
    /// <returns>All components of the specified type at the specified location</returns>
    public IEnumerable<T> GetComponentsAtLocation<T>(PartLocation location) where T : Component
    {
        return _parts.TryGetValue(location, out var part) ? part.GetComponents<T>() : [];
    }
    
    /// <summary>
    /// Gets components of a specific type at a specific location and slot
    /// </summary>
    /// <typeparam name="T">The type of component to find</typeparam>
    /// <param name="location">The location to check</param>
    /// <param name="slot">Any slot where the component is mounted</param>
    /// <returns>Components of the specified type at the specified location containing the given slot</returns>
    public T? GetMountedComponentAtLocation<T>(PartLocation? location, int slot) where T : Component
    {
        if (location == null)
            return null;
        var components = GetComponentsAtLocation<T>(location.Value);

        return components.FirstOrDefault(c =>
           c.MountedAtFirstLocationSlots.Contains(slot));
    }

    /// <summary>
    /// Applies a movement to the unit: the path becomes its movement of record, the movement points
    /// it spent, and it occupies the path's destination.
    /// </summary>
    /// <param name="movementPath">The path the unit followed.</param>
    /// <param name="destination">The hex the unit occupies at the end of the path.</param>
    /// <param name="isCompleted">Whether the move is finished for this turn.</param>
    /// <param name="stopAt">
    /// Where the unit actually stands when that is not the path's destination. A Charge or DFA
    /// spends the MP to enter the target hex and keeps the full path, but waits in the approach hex
    /// until the attack resolves, so it must not share the target's hex in the meantime.
    /// </param>
    public void Move(MovementPath movementPath, Hex? destination, bool isCompleted = true,
        HexPosition? stopAt = null)
    {
        if (Position == null)
        {
            throw new InvalidOperationException("Unit is not deployed.");
        }

        if (HasMoved) return;

        if (MovementTaken != null 
            && MovementTaken.Destination.Coordinates == movementPath.Start.Coordinates)
        {
            if (MovementTaken.MovementType != movementPath.MovementType)
            {
                movementPath = new MovementPath(movementPath.Segments, MovementTaken.MovementType);
            }
            MovementTaken = MovementTaken.Append(movementPath);
        }
        else
        {
            MovementTaken = movementPath;
        }

        var position = stopAt
                       ?? (movementPath.MovementType == MovementType.StandingStill || movementPath.Segments.Count == 0
                           ? Position
                           : movementPath.Destination);
        HasMoved = isCompleted;
        Position = position;
        Hex = destination;
    }
    
    /// <summary>
    /// Fires a weapon based on the provided weapon data and consumes ammo if required.
    /// </summary>
    /// <param name="weaponData">Data identifying the weapon to fire</param>
    /// <summary>
    /// Fires the specified weapon. Records the weapon's fired state and then consumes ammo if the weapon requires ammo.
    /// </summary>
    public void FireWeapon(ComponentData weaponData)
    {
        // Find the weapon using the location and slots from weaponData
        var primaryAssignment = weaponData.Assignments is { Count: > 0 } assignments
            ? assignments[0]
            : null;
        if (primaryAssignment == null) return;

        var weapon = GetMountedComponentAtLocation<Weapon>(
            primaryAssignment.Location,
            primaryAssignment.FirstSlot);

        if (weapon is not { IsAvailable: true })
            return;

        weapon.MarkAsFired();

        // If the weapon requires ammo, find and use ammo
        if (!weapon.RequiresAmmo) return;
        // Get all available ammo of the correct type
        var availableAmmo = GetAmmoForWeapon(weapon)
            .Where(a => a.RemainingShots > 0)
            .ToList();
                
        if (availableAmmo.Count == 0)
            return; // No ammo available
                
        // Find the ammo with the most remaining shots
        var ammo = availableAmmo
            .OrderByDescending(a => a.RemainingShots)
            .First();
                
        // Use a shot from the ammo
        ammo.UseShot();

        // Invalidate cache if ammo depleted
        if (ammo.RemainingShots==0)
            InvalidateAvailableWeaponsCache();
    }

    /// <summary>
    /// Calculates critical hit data for a specific location and damage
    /// </summary>
    /// <param name="location">The hit location</param>
    /// <param name="diceRoller">The dice roller to use for critical hit determination</param>
    /// <param name="damageTransferCalculator">Damage transfer calculator to calculate explosion damage distribution</param>
    /// <returns>Critical hit data or null if no critical hits</returns>
    public abstract LocationCriticalHitsData? CalculateCriticalHitsData(
        PartLocation location, 
        IDiceRoller diceRoller,
        IDamageTransferCalculator damageTransferCalculator);
    
    // UI events queue for unit events (damage, etc.)
    public IReadOnlyCollection<UiEvent> Notifications => _notifications.ToArray();
    public IReadOnlyList<UiEvent> Events => _events;

    public IReadOnlyList<WeaponConfigurationOptions> GetWeaponsConfigurationOptions(HexPosition? forwardPosition = null)
    {
        forwardPosition ??= Position;
        var merged = new Dictionary<WeaponConfigurationType, HashSet<HexDirection>>();

        foreach (var part in Parts.Values)
        {
            foreach (var option in part.GetWeaponsConfigurationOptions(forwardPosition))
            {
                if (!merged.TryGetValue(option.Type, out var set))
                {
                    set = [];
                    merged[option.Type] = set;
                }

                foreach (var direction in option.AvailableDirections)
                {
                    set.Add(direction);
                }
            }
        }

        return merged
            .OrderBy(kvp => kvp.Key)
            .Select(kvp => new WeaponConfigurationOptions(kvp.Key, kvp.Value.OrderBy(d => (int)d).ToList()))
            .ToList();
    }

    /// <summary>
    /// Determines if a weapon configuration is currently applied to the unit
    /// </summary>
    /// <param name="config">The weapon configuration to check</param>
    /// <returns>True if the configuration is applied, false otherwise</returns>
    public virtual bool IsWeaponConfigurationApplied(WeaponConfiguration config)
    {
        // Default implementation: no configs are supported
        return false;
    }

    public abstract void ApplyWeaponConfiguration(WeaponConfiguration config);

    /// <summary>
    /// Adds an event to the unit's events queue
    /// </summary>
    /// <param name="uiEvent">The event to add</param>
    public void AddEvent(UiEvent uiEvent)
    {
        _notifications.Enqueue(uiEvent);
        _events.Add(uiEvent);
    }
    
    /// <summary>
    /// Dequeues and returns the next event from the unit's events queue
    /// </summary>
    /// <returns>The next event, or null if the queue is empty</returns>
    public UiEvent? DequeueNotification()
    {
        return _notifications.Count > 0 ? _notifications.Dequeue() : null;
    }
    
    /// <summary>
    /// Clears all events from the unit's events queue
    /// </summary>
    public void ClearEvents()
    {
        _notifications.Clear();
        _events.Clear();
    }

}
