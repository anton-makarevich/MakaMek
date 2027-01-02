using NSubstitute;
using Sanet.MakaMek.Bots.Data;
using Sanet.MakaMek.Bots.Exceptions;
using Sanet.MakaMek.Bots.Models;
using Sanet.MakaMek.Bots.Models.DecisionEngines;
using Sanet.MakaMek.Bots.Models.Evaluation;
using Sanet.MakaMek.Bots.Models.Movement;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Components;
using Sanet.MakaMek.Core.Models.Units.Components.Engines;
using Sanet.MakaMek.Core.Models.Units.Components.Internal;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons.Missile;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.MovementCosts;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Bots.Tests.Models.DecisionEngines;

public class MovementEngineTests
{
    private readonly IClientGame _clientGame = Substitute.For<IClientGame>();
    private readonly ITacticalEvaluator _tacticalEvaluator = Substitute.For<ITacticalEvaluator>();
    private readonly IPlayer _player = Substitute.For<IPlayer>();
    private readonly IBattleMap _battleMap = Substitute.For<IBattleMap>();
    private readonly ITurnState _turnState = Substitute.For<ITurnState>();
    private readonly MovementEngine _sut;

    public MovementEngineTests()
    {
        _clientGame.Id.Returns(Guid.NewGuid());
        _clientGame.BattleMap.Returns(_battleMap);
        _player.Id.Returns(Guid.NewGuid());
        _player.Name.Returns("Test Player");
        
        _sut = new MovementEngine(_clientGame, _tacticalEvaluator);
        
        _turnState.TryGetTargetEvaluation(Arg.Any<TargetEvaluationKey>(), out Arg.Any<TargetEvaluationData>()).Returns(false);
    }

    [Fact]
    public async Task MakeDecision_WhenAllUnitsHaveMoved_ShouldReturnEarly()
    {
        // Arrange
        var unit1 = CreateMockUnit(hasMoved: true);
        var unit2 = CreateMockUnit(hasMoved: true);
        _player.AliveUnits.Returns([unit1, unit2]);
        
        // Act
        await _sut.MakeDecision(_player, _turnState);
        
        // Assert
        await _clientGame.DidNotReceive().MoveUnit(Arg.Any<MoveUnitCommand>());
    }
    
    [Fact]
    public async Task MakeDecision_WhenImmobileUnit_ShouldSkipTurn()
    {
        // Arrange
        var immobileUnit = CreateMockUnit(hasMoved: false, isDeployed: true, isImmobile: true);
        _player.AliveUnits.Returns([immobileUnit]);
        _clientGame.Players.Returns([_player]);
        
        MoveUnitCommand capturedCommand = default;
        var commandCaptured = false;
        _clientGame.MoveUnit(Arg.Do<MoveUnitCommand>(cmd => { capturedCommand = cmd; commandCaptured = true; })).Returns(true);
        
        // Act
        await _sut.MakeDecision(_player, _turnState);
        
        // Assert
        commandCaptured.ShouldBeTrue();
        capturedCommand.PlayerId.ShouldBe(_player.Id);
        capturedCommand.UnitId.ShouldBe(immobileUnit.Id);
        capturedCommand.MovementType.ShouldBe(MovementType.StandingStill);
        capturedCommand.MovementPath.Count.ShouldBe(1);
    }

    [Fact]
    public async Task MakeDecision_WhenProneMechCanStandup_ShouldAttemptStandup()
    {
        // Arrange
        var proneMech = CreateProneMech(canStandup: true);
        _player.AliveUnits.Returns([proneMech]);
        _clientGame.Players.Returns([_player]);
        
        TryStandupCommand capturedCommand = default;
        var commandCaptured = false;
        _clientGame.TryStandupUnit(Arg.Do<TryStandupCommand>(cmd => { capturedCommand = cmd; commandCaptured = true; }))
            .Returns(true);
        
        // Act
        await _sut.MakeDecision(_player, _turnState);
        
        // Assert
        commandCaptured.ShouldBeTrue();
        capturedCommand.PlayerId.ShouldBe(_player.Id);
        capturedCommand.UnitId.ShouldBe(proneMech.Id);
        capturedCommand.GameOriginId.ShouldBe(_clientGame.Id);
        capturedCommand.MovementTypeAfterStandup.ShouldBe(MovementType.Walk);
        // NewFacing should be one of the valid directions (random)
        HexDirectionExtensions.AllDirections.ShouldContain(capturedCommand.NewFacing);
        await _clientGame.DidNotReceive().MoveUnit(Arg.Any<MoveUnitCommand>());
    }

    [Fact]
    public async Task MakeDecision_WhenProneMechCannotStandup_ShouldSkipTurn()
    {
        // Arrange
        var proneMech = CreateProneMech(canStandup: false);
        _player.AliveUnits.Returns([proneMech]);
        _clientGame.Players.Returns([_player]);
        SetupValidMovement();
        
        var commands = new List<MoveUnitCommand>();
        _clientGame.MoveUnit(Arg.Do<MoveUnitCommand>(cmd => commands.Add(cmd))).Returns(true);
        
        // Act
        await _sut.MakeDecision(_player, _turnState);
        
        // Assert - the map offers a translating walk path, but a prone mech cannot use it
        var capturedCommand = commands.ShouldHaveSingleItem();
        capturedCommand.MovementType.ShouldBe(MovementType.StandingStill);
        capturedCommand.MovementPath.Count.ShouldBe(1);
        capturedCommand.MovementPath[0].From.Coordinates.ShouldBe(proneMech.Position!.Coordinates.ToData());
        capturedCommand.MovementPath[0].To.Coordinates.ShouldBe(proneMech.Position!.Coordinates.ToData());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MakeDecision_WhenProneMechCannotStandUp_ShouldSkipTurnWithoutMoving(bool gyroDestroyed)
    {
        // Arrange - a prone mech that is otherwise mobile, but cannot stand up either by the
        // rules (destroyed gyro) or because the game rejects its stand-up command.
        var proneMech = CreateProneMech(canStandup: true);
        if (gyroDestroyed)
        {
            var gyro = proneMech.GetAvailableComponents<Gyro>().First();
            gyro.Hit();
            gyro.Hit();
        }
        proneMech.IsImmobile.ShouldBeFalse();
        _clientGame.TryStandupUnit(Arg.Any<TryStandupCommand>()).Returns(false);
        _player.AliveUnits.Returns([proneMech]);
        _clientGame.Players.Returns([_player]);

        // A translating path is available regardless; a prone mech that cannot stand must not take it.
        var targetPosition = new HexPosition(new HexCoordinates(2, 2), HexDirection.Top);
        var translatingPath = new MovementPath(
            [new PathSegment(proneMech.Position!, targetPosition, [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }])],
            MovementType.Walk);
        var pathPlanner = Substitute.For<IMovementPathPlanner>();
        pathPlanner.SelectBestPath(
                Arg.Any<IUnit>(),
                Arg.Any<IReadOnlyList<IUnit>>(),
                Arg.Any<IReadOnlySet<HexCoordinates>>(),
                Arg.Any<ITurnState?>(),
                Arg.Any<BotSettings>())
            .Returns(translatingPath);

        var sut = new MovementEngine(_clientGame, new MovementEvaluationComponents(
            Substitute.For<IMoveCandidateProvider>(),
            new UnitPriorityCalculator(),
            pathPlanner,
            new MovementCommandSender(_clientGame)));

        var commands = new List<MoveUnitCommand>();
        _clientGame.MoveUnit(Arg.Do<MoveUnitCommand>(cmd => commands.Add(cmd))).Returns(true);

        // Act
        await sut.MakeDecision(_player, _turnState);

        // Assert
        var capturedCommand = commands.ShouldHaveSingleItem();
        capturedCommand.PlayerId.ShouldBe(_player.Id);
        capturedCommand.UnitId.ShouldBe(proneMech.Id);
        capturedCommand.MovementType.ShouldBe(MovementType.StandingStill);
        capturedCommand.MovementPath.Count.ShouldBe(1);
        capturedCommand.MovementPath[0].From.Coordinates.ShouldBe(proneMech.Position!.Coordinates.ToData());
        capturedCommand.MovementPath[0].To.Coordinates.ShouldBe(proneMech.Position!.Coordinates.ToData());
        pathPlanner.DidNotReceive().SelectBestPath(
            Arg.Any<IUnit>(),
            Arg.Any<IReadOnlyList<IUnit>>(),
            Arg.Any<IReadOnlySet<HexCoordinates>>(),
            Arg.Any<ITurnState?>(),
            Arg.Any<BotSettings>());
    }
    
    [Fact]
    public async Task MakeDecision_WhenNoBattleMap_ShouldSkipTurn() // Should we throw instead? 
    {
        // Arrange
        var unit = CreateMockUnit(hasMoved: false, isDeployed: true);
        _player.AliveUnits.Returns([unit]);
        _clientGame.BattleMap.Returns((IBattleMap?)null);
        _clientGame.Players.Returns([_player]);
        
        MoveUnitCommand capturedCommand = default;
        var commandCaptured = false;
        _clientGame.MoveUnit(Arg.Do<MoveUnitCommand>(cmd => { capturedCommand = cmd; commandCaptured = true; })).Returns(true);
        
        // Act
        await _sut.MakeDecision(_player, _turnState);
        
        // Assert
        commandCaptured.ShouldBeTrue();
        capturedCommand.PlayerId.ShouldBe(_player.Id);
        capturedCommand.UnitId.ShouldBe(unit.Id);
        capturedCommand.MovementType.ShouldBe(MovementType.StandingStill);
        capturedCommand.MovementPath.Count.ShouldBe(1);
    }
    
    [Fact]
    public async Task MakeDecision_WhenNoReachableHexes_ShouldSkipTurn()
    {
        // Arrange
        var unit = CreateMockUnit(hasMoved: false, isDeployed: true);
        _player.AliveUnits.Returns([unit]);
        _clientGame.Players.Returns([_player]);
        
        // Mock empty reachable hexes for all movement types
        _battleMap.GetReachableHexes(Arg.Any<HexPosition>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<IReadOnlySet<HexCoordinates>>(), Arg.Any<int?>())
            .Returns(new List<HexReachabilityData>());
        _battleMap.GetJumpReachableHexes(Arg.Any<HexCoordinates>(), Arg.Any<int>(), Arg.Any<IReadOnlySet<HexCoordinates>>(), Arg.Any<HexSurface>())
            .Returns(new List<HexReachabilityData>());
        
        MoveUnitCommand capturedCommand = default;
        var commandCaptured = false;
        _clientGame.MoveUnit(Arg.Do<MoveUnitCommand>(cmd => { capturedCommand = cmd; commandCaptured = true; })).Returns(true);
        
        // Act
        await _sut.MakeDecision(_player, _turnState);
        
        // Assert
        commandCaptured.ShouldBeTrue();
        capturedCommand.PlayerId.ShouldBe(_player.Id);
        capturedCommand.UnitId.ShouldBe(unit.Id);
        capturedCommand.MovementType.ShouldBe(MovementType.StandingStill);
        capturedCommand.MovementPath.Count.ShouldBe(1);
    }
    
    [Fact]
    public async Task MakeDecision_WhenValidConditions_ShouldMoveUnit()
    {
        // Arrange
        var unit = CreateMockUnit(hasMoved: false, isDeployed: true);
        _player.AliveUnits.Returns([unit]);
        _clientGame.Players.Returns([_player]);
        unit.GetAvailableMovementTypes().Returns([MovementType.Walk]);

        // Mock reachable hexes
        var targetHex = new HexCoordinates(2, 2);
        var reachableHexes = new List<HexReachabilityData>
        {
            new(targetHex, HexSurface.Ground, 1)
        };
        _battleMap.GetReachableHexes(Arg.Any<HexPosition>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<IReadOnlySet<HexCoordinates>>(), Arg.Any<int?>())
            .Returns(reachableHexes);
        
        // Mock path finding
        var targetPosition = new HexPosition(targetHex, HexDirection.Top);
        var pathSegment = new PathSegment(unit.Position!, targetPosition, [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }]);
        var movementPath = new MovementPath([pathSegment], MovementType.Walk);
        _battleMap.FindPath(Arg.Any<HexPosition>(), Arg.Any<HexPosition>(), Arg.Any<MovementType>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<IReadOnlySet<HexCoordinates>>(), PathFindingMode.Longest, Arg.Any<int?>())
            .Returns(movementPath);
        
        // Mock position evaluator
        var positionScore = new PositionScore
        {
            Position = targetPosition,
            MovementType = MovementType.Walk,
            Path = movementPath,
            OffensiveIndex = 10,
            DefensiveIndex = 5,
            EnemiesInRearArc = 0
        };
        _tacticalEvaluator.EvaluatePath(unit, Arg.Any<MovementPath>(),
                Arg.Any<IReadOnlyList<IUnit>>(),
                Arg.Any<ITurnState>())
            .Returns(positionScore);
        
        MoveUnitCommand capturedCommand = default;
        var commandCaptured = false;
        _clientGame.MoveUnit(Arg.Do<MoveUnitCommand>(cmd => { capturedCommand = cmd; commandCaptured = true; })).Returns(true);
        
        // Act
        await _sut.MakeDecision(_player, _turnState);
        
        // Assert
        commandCaptured.ShouldBeTrue();
        capturedCommand.PlayerId.ShouldBe(_player.Id);
        capturedCommand.UnitId.ShouldBe(unit.Id);
        capturedCommand.MovementType.ShouldBe(MovementType.Walk);
        capturedCommand.GameOriginId.ShouldBe(_clientGame.Id);
    }
    
    [Fact]
    public async Task MakeDecision_ShouldSelectLrmBoatFirst()
    {
        // Arrange
        var lrmBoat = CreateMockUnit(hasMoved: false, id: Guid.NewGuid());
        ConfigureLrmBoat(lrmBoat);
        var scout = CreateMockUnit(hasMoved: false, id: Guid.NewGuid());
        ConfigureScout(scout);
        
        _player.AliveUnits.Returns([lrmBoat, scout]);
        _clientGame.Players.Returns([_player]);
        
        SetupValidMovement();
        
        MoveUnitCommand capturedCommand = default;
        var commandCaptured = false;
        _clientGame.MoveUnit(Arg.Do<MoveUnitCommand>(cmd => { capturedCommand = cmd; commandCaptured = true; })).Returns(true);
        
        // Act
        await _sut.MakeDecision(_player, _turnState);
        
        // Assert - Should move LRM Boat (Priority 90) over Scout (Priority 20)
        commandCaptured.ShouldBeTrue();
        capturedCommand.UnitId.ShouldBe(lrmBoat.Id);
    }

    [Fact]
    public async Task MakeDecision_WhenWeLostInitiative_ShouldDelayBrawlers()
    {
        // Arrange - We move first (Lost Initiative) -> EnemyUnitsRemaining > 0
        var enemy = CreateMockUnit(hasMoved: false, id: Guid.NewGuid());
        var enemyPlayer = Substitute.For<IPlayer>();
        enemyPlayer.Id.Returns(Guid.NewGuid());
        enemyPlayer.AliveUnits.Returns([enemy]);
        
        var brawler = CreateMockUnit(hasMoved: false, id: Guid.NewGuid());
        ConfigureBrawler(brawler);
        var trooper = CreateMockUnit(hasMoved: false, id: Guid.NewGuid());
        // Trooper default priority 50. Brawler 30.
        // Lost Initiative: Brawler penalty -30 if enemies remain.
        // Brawler Final: 0. Trooper Final: 50.
        
        _player.AliveUnits.Returns([brawler, trooper]);
        _clientGame.Players.Returns([_player, enemyPlayer]);
        
        SetupValidMovement();
        
        MoveUnitCommand capturedCommand = default;
        var commandCaptured = false;
        _clientGame.MoveUnit(Arg.Do<MoveUnitCommand>(cmd => { capturedCommand = cmd; commandCaptured = true; })).Returns(true);
        
        // Act
        await _sut.MakeDecision(_player, _turnState);
        
        // Assert - Should move Trooper (Higher Priority)
        commandCaptured.ShouldBeTrue();
        capturedCommand.UnitId.ShouldBe(trooper.Id);
    }

    [Fact]
    public async Task MakeDecision_WhenMultipleRoles_ShouldPrioritizeCorrectly()
    {
        // Arrange
        var lrmBoat = CreateMockUnit(hasMoved: false, id: Guid.Parse("00000000-0000-0000-0000-000000000001"));
        ConfigureLrmBoat(lrmBoat);
        
        var defaultUnit = CreateMockUnit(hasMoved: false, id: Guid.Parse("00000000-0000-0000-0000-000000000002"));
        
        var brawler = CreateMockUnit(hasMoved: false, id: Guid.Parse("00000000-0000-0000-0000-000000000003"));
        ConfigureBrawler(brawler);
        
        var scout = CreateMockUnit(hasMoved: false, id: Guid.Parse("00000000-0000-0000-0000-000000000004"));
        ConfigureScout(scout);
        
        _player.AliveUnits.Returns([scout, brawler, defaultUnit, lrmBoat]); // Intentionally out of order
        _clientGame.Players.Returns([_player]);
        
        SetupValidMovement();
        
        MoveUnitCommand capturedCommand = default;
        var commandCaptured = false;
        _clientGame.MoveUnit(Arg.Do<MoveUnitCommand>(cmd => { capturedCommand = cmd; commandCaptured = true; })).Returns(true);
        
        // Act
        await _sut.MakeDecision(_player, _turnState);
        
        // Assert - Should select LrmBoat (Priority 90)
        commandCaptured.ShouldBeTrue();
        capturedCommand.UnitId.ShouldBe(lrmBoat.Id);
    }

    [Fact]
    public async Task MakeDecision_WhenProneMech_ShouldMoveLast()// TODO:or first?
    {
        // Arrange
        // Create a real prone mech with destroyed gyro (can't stand up but not immobile)
        var proneMech = CreateProneMech(canStandup: true); // Create it able to stand initially
        // Destroy the gyro so it can't stand up
        var gyro = proneMech.GetAvailableComponents<Gyro>().FirstOrDefault();
        gyro.ShouldNotBeNull();
        gyro.Hit(); // First hit
        gyro.Hit(); // Second hit - destroys it
        
        var scout = CreateMockUnit(hasMoved: false, id: Guid.NewGuid());
        ConfigureScout(scout);
        
        _player.AliveUnits.Returns([proneMech, scout]);
        _clientGame.Players.Returns([_player]);
        
        SetupValidMovement();
        
        MoveUnitCommand capturedCommand = default;
        var commandCaptured = false;
        _clientGame.MoveUnit(Arg.Do<MoveUnitCommand>(cmd => { capturedCommand = cmd; commandCaptured = true; })).Returns(true);
        
        // Act
        await _sut.MakeDecision(_player, _turnState);
        
        // Assert - Should move scout first (prone has priority 0)
        commandCaptured.ShouldBeTrue();
        capturedCommand.UnitId.ShouldBe(scout.Id);
    }

    [Fact]
    public async Task MakeDecision_WhenNoEnemiesRemaining_AllShouldGetBonus()
    {
        // Arrange - No enemies left to move
        var enemyMoved = CreateMockUnit(hasMoved: true, id: Guid.NewGuid());
        var enemyPlayer = Substitute.For<IPlayer>();
        enemyPlayer.Id.Returns(Guid.NewGuid());
        enemyPlayer.AliveUnits.Returns([enemyMoved]);
        
        var brawler = CreateMockUnit(hasMoved: false, id: Guid.NewGuid());
        ConfigureBrawler(brawler); // Base priority 30 + 30 bonus = 60
        
        var scout = CreateMockUnit(hasMoved: false, id: Guid.NewGuid());
        ConfigureScout(scout); // Base priority 20 + 30 bonus = 50
        
        _player.AliveUnits.Returns([scout, brawler]);
        _clientGame.Players.Returns([_player, enemyPlayer]);
        
        SetupValidMovement();
        
        MoveUnitCommand capturedCommand = default;
        var commandCaptured = false;
        _clientGame.MoveUnit(Arg.Do<MoveUnitCommand>(cmd => { capturedCommand = cmd; commandCaptured = true; })).Returns(true);
        
        // Act
        await _sut.MakeDecision(_player, _turnState);
        
        // Assert - Brawler should move first (60 > 50 with initiative bonus)
        commandCaptured.ShouldBeTrue();
        capturedCommand.UnitId.ShouldBe(brawler.Id);
    }
    
    [Fact]
    public async Task MakeDecision_WhenEnemyHasOnlyDestroyedUnits_IgnoresDestroyedEnemies()
    {
        // Arrange - real player so AliveUnits filters destroyed units by IsDestroyed
        var enemyPlayer = new Player(Guid.NewGuid(), "Enemy", PlayerControlType.Human);
        var destroyedEnemy = CreateTestMech();
        destroyedEnemy.MarkDestroyed();
        enemyPlayer.AddUnit(destroyedEnemy);

        var brawler = CreateMockUnit(hasMoved: false, id: Guid.NewGuid());
        ConfigureBrawler(brawler); // Base priority 30 + 30 bonus = 60 when no enemies remain

        var scout = CreateMockUnit(hasMoved: false, id: Guid.NewGuid());
        ConfigureScout(scout); // Base priority 20 + 30 bonus = 50

        _player.AliveUnits.Returns([scout, brawler]);
        _clientGame.Players.Returns([_player, enemyPlayer]);

        SetupValidMovement();

        MoveUnitCommand capturedCommand = default;
        var commandCaptured = false;
        _clientGame.MoveUnit(Arg.Do<MoveUnitCommand>(cmd => { capturedCommand = cmd; commandCaptured = true; })).Returns(true);

        // Act
        await _sut.MakeDecision(_player, _turnState);

        // Assert - the destroyed enemy does not count as remaining, so brawler gets the bonus
        commandCaptured.ShouldBeTrue();
        capturedCommand.UnitId.ShouldBe(brawler.Id);
    }

    [Fact]
    public async Task ExecuteMoveForUnit_WhenMultipleMovementTypes_ShouldEvaluateAll()
    {
        // Arrange
        var mech = CreateTestMech();
        _player.AliveUnits.Returns([mech]);
        _clientGame.Players.Returns([_player]);
        
        var targetHex = new HexCoordinates(2, 2);
        var reachableHexes = new List<HexReachabilityData> { new(targetHex, HexSurface.Ground, 1) };
        var jumpReachableHexes = new List<HexReachabilityData> { new(targetHex, HexSurface.Ground, 1) };
        
        _battleMap.GetReachableHexes(Arg.Any<HexPosition>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<IReadOnlySet<HexCoordinates>>(), Arg.Any<int?>())
            .Returns(reachableHexes);
        _battleMap.GetJumpReachableHexes(Arg.Any<HexCoordinates>(), Arg.Any<int>(), Arg.Any<IReadOnlySet<HexCoordinates>>(), Arg.Any<HexSurface>())
            .Returns(jumpReachableHexes);
        
        var targetPosition = new HexPosition(targetHex, HexDirection.Top);
        var pathSegment = new PathSegment(mech.Position!, targetPosition, [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }]);
        _battleMap.FindPath(Arg.Any<HexPosition>(), Arg.Any<HexPosition>(), Arg.Any<MovementType>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<IReadOnlySet<HexCoordinates>>(), PathFindingMode.Longest, Arg.Any<int?>())
            .Returns(callInfo => new MovementPath([pathSegment], callInfo.ArgAt<MovementType>(2)));
        
        // Track which movement types were evaluated
        var evaluatedMovementTypes = new List<MovementType>();
        _tacticalEvaluator.EvaluatePath(mech, Arg.Any<MovementPath>(),
                Arg.Any<IReadOnlyList<IUnit>>(),
                Arg.Any<ITurnState>())
            .Returns(callInfo =>
            {
                var path = callInfo.ArgAt<MovementPath>(1);
                evaluatedMovementTypes.Add(path.MovementType);
                return new PositionScore
                {
                    Position = targetPosition,
                    MovementType = path.MovementType,
                    Path = path,
                    OffensiveIndex = 10,
                    DefensiveIndex = 5,
                    EnemiesInRearArc = 0
                };
            });
        
        // Act
        await _sut.MakeDecision(_player, _turnState);
        
        // Assert - Should evaluate Walk, Run, and Jump
        evaluatedMovementTypes.ShouldContain(MovementType.Walk);
        evaluatedMovementTypes.ShouldContain(MovementType.Run);
        evaluatedMovementTypes.ShouldContain(MovementType.Jump);
    }

    [Fact]
    public async Task ExecuteMoveForUnit_WhenJumpIsBest_ShouldUseJump()
    {
        // Arrange
        var mech = CreateTestMech();
        _player.AliveUnits.Returns([mech]);
        _clientGame.Players.Returns([_player]);
        
        var targetHex = new HexCoordinates(2, 2);
        var reachableHexes = new List<HexReachabilityData> { new(targetHex, HexSurface.Ground, 1) };
        var jumpReachableHexes = new List<HexReachabilityData> { new(targetHex, HexSurface.Ground, 1) };
        
        _battleMap.GetReachableHexes(Arg.Any<HexPosition>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<IReadOnlySet<HexCoordinates>>(), Arg.Any<int?>())
            .Returns(reachableHexes);
        _battleMap.GetJumpReachableHexes(Arg.Any<HexCoordinates>(), Arg.Any<int>(), Arg.Any<IReadOnlySet<HexCoordinates>>(), Arg.Any<HexSurface>())
            .Returns(jumpReachableHexes);
        
        var targetPosition = new HexPosition(targetHex, HexDirection.Top);
        var pathSegment = new PathSegment(mech.Position!, targetPosition, [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }]);
        _battleMap.FindPath(Arg.Any<HexPosition>(), Arg.Any<HexPosition>(), Arg.Any<MovementType>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<IReadOnlySet<HexCoordinates>>(), PathFindingMode.Longest, Arg.Any<int?>())
            .Returns(callInfo => new MovementPath([pathSegment], callInfo.ArgAt<MovementType>(2)));
        
        // Mock evaluator to score Jump highest
        _tacticalEvaluator.EvaluatePath(mech, Arg.Any<MovementPath>(),
                Arg.Any<IReadOnlyList<IUnit>>(),
                Arg.Any<ITurnState>())
            .Returns(callInfo =>
            {
                var path = callInfo.ArgAt<MovementPath>(1);
                var score = path.MovementType == MovementType.Jump ? 100 : 10;
                return new PositionScore
                {
                    Position = targetPosition,
                    MovementType = path.MovementType,
                    Path = path,
                    OffensiveIndex = score,
                    DefensiveIndex = 5,
                    EnemiesInRearArc = 0
                };
            });

        MoveUnitCommand capturedCommand = default;
        var commandCaptured = false;
        _clientGame.MoveUnit(Arg.Do<MoveUnitCommand>(cmd => { capturedCommand = cmd; commandCaptured = true; })).Returns(true);

        // Act - Use aggressive settings to prefer higher offensive index
        var aggressiveSettings = new BotSettings(1.0f);
        await _sut.MakeDecision(_player, _turnState, aggressiveSettings);
        
        // Assert
        commandCaptured.ShouldBeTrue();
        capturedCommand.MovementType.ShouldBe(MovementType.Jump);
    }
    
    [Theory]
    [InlineData(10, 5, 20, 10, 1)]
    [InlineData(10, 10, 20, 5, 2)]
    public async Task ExecuteMoveForUnit_ShouldSelectOptimalPath(
        int offensiveIndex1,
        int defensiveIndex1,
        int offensiveIndex2,
        int defensiveIndex2,
        int optimalOption)
    {
        // Arrange
        var mech = CreateTestMech();
        _player.AliveUnits.Returns([mech]);
        _clientGame.Players.Returns([_player]);
        
        var targetHex1 = new HexCoordinates(2, 2);
        var targetHex2 = new HexCoordinates(3, 3);
        var reachableHexes = new List<HexReachabilityData> { new(targetHex1, HexSurface.Ground, 1), new(targetHex2, HexSurface.Ground, 2) };
        _battleMap.GetReachableHexes(Arg.Any<HexPosition>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<IReadOnlySet<HexCoordinates>>(), Arg.Any<int?>())
            .Returns(reachableHexes);
        
        var targetPosition1 = new HexPosition(targetHex1, HexDirection.Top);
        var targetPosition2 = new HexPosition(targetHex2, HexDirection.Top);
        var pathSegment1 = new PathSegment(mech.Position!, targetPosition1, [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }]);
        var pathSegment2 = new PathSegment(mech.Position!, targetPosition2, [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 2 }]);
        _battleMap.FindPath(Arg.Any<HexPosition>(), targetPosition1, MovementType.Walk, Arg.Any<int>(), Arg.Any<int>(), Arg.Any<IReadOnlySet<HexCoordinates>>(), PathFindingMode.Longest, Arg.Any<int?>())
            .Returns(callInfo => new MovementPath([pathSegment1], callInfo.ArgAt<MovementType>(2)));
        _battleMap.FindPath(Arg.Any<HexPosition>(), targetPosition2, Arg.Any<MovementType>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<IReadOnlySet<HexCoordinates>>(), PathFindingMode.Longest, Arg.Any<int?>())
            .Returns(callInfo => new MovementPath([pathSegment2], callInfo.ArgAt<MovementType>(2)));
        
        // Mock evaluator to score options according to test data
        _tacticalEvaluator.EvaluatePath(mech, Arg.Any<MovementPath>(),
                Arg.Any<IReadOnlyList<IUnit>>(),
                Arg.Any<ITurnState>())
            .Returns(callInfo =>
            {
                var path = callInfo.ArgAt<MovementPath>(1);
                
                var offensiveIndex = path.Destination.Coordinates.ToData() == targetHex1.ToData() ? offensiveIndex1 : offensiveIndex2;
                var defensiveIndex = path.Destination.Coordinates.ToData() == targetHex1.ToData() ? defensiveIndex1 : defensiveIndex2;
                return new PositionScore
                {
                    Position = path.Destination,
                    MovementType = path.MovementType,
                    Path = path,
                    OffensiveIndex = offensiveIndex,
                    DefensiveIndex = defensiveIndex,
                    EnemiesInRearArc = 0
                };
            });

        MoveUnitCommand capturedCommand = default;
        var commandCaptured = false;
        _clientGame.MoveUnit(Arg.Do<MoveUnitCommand>(cmd => { capturedCommand = cmd; commandCaptured = true; })).Returns(true);

        // Act - Default aggressiveness (0.0) makes combined = -defensive, so lower defensive wins
        await _sut.MakeDecision(_player, _turnState);

        // Assert
        commandCaptured.ShouldBeTrue();
        capturedCommand.MovementPath.Count.ShouldBe(1);
        capturedCommand.MovementPath[^1].To.Coordinates
            .ShouldBe(optimalOption == 1 ? targetHex1.ToData() : targetHex2.ToData());
    }

    [Fact]
    public async Task ExecuteMoveForUnit_WhenAllScoresTied_ShouldPreferMoreHexesTraveled()
    {
        // Arrange
        var mech = CreateTestMech();
        _player.AliveUnits.Returns([mech]);
        _clientGame.Players.Returns([_player]);

        var targetHex1 = new HexCoordinates(2, 2);
        var targetHex2 = new HexCoordinates(3, 3);
        var reachableHexes = new List<HexReachabilityData> { new(targetHex1, HexSurface.Ground, 1), new(targetHex2, HexSurface.Ground, 1) };
        _battleMap.GetReachableHexes(Arg.Any<HexPosition>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<IReadOnlySet<HexCoordinates>>(), Arg.Any<int?>())
            .Returns(reachableHexes);

        var targetPosition1 = new HexPosition(targetHex1, HexDirection.Top);
        var targetPosition2 = new HexPosition(targetHex2, HexDirection.Top);

        // Path 1: shorter
        var pathSegment1 = new PathSegment(mech.Position!, targetPosition1, [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }]);
        var path1 = new MovementPath([pathSegment1], MovementType.Walk);

        // Path 2: longer (two segments, different hexes)
        var intermediate = new HexPosition(new HexCoordinates(2, 3), HexDirection.Top);
        var pathSegment2A = new PathSegment(mech.Position!, intermediate, [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }]);
        var pathSegment2B = new PathSegment(intermediate, targetPosition2, [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }]);
        var path2 = new MovementPath([pathSegment2A, pathSegment2B], MovementType.Walk);

        _battleMap.FindPath(Arg.Any<HexPosition>(), Arg.Any<HexPosition>(), MovementType.Walk,
                Arg.Any<int>(), Arg.Any<int>(), Arg.Any<IReadOnlySet<HexCoordinates>>(), PathFindingMode.Longest, Arg.Any<int?>())
            .Returns(callInfo =>
            {
                var destination = callInfo.ArgAt<HexPosition>(1);
                return destination.Coordinates.ToData() == targetHex1.ToData() ? path1 : path2;
            });

        _tacticalEvaluator.EvaluatePath(mech, Arg.Any<MovementPath>(),
                Arg.Any<IReadOnlyList<IUnit>>(),
                Arg.Any<ITurnState>())
            .Returns(callInfo =>
            {
                var path = callInfo.ArgAt<MovementPath>(1);

                // Tied primary scores
                return new PositionScore
                {
                    Position = path.Destination,
                    MovementType = path.MovementType,
                    Path = path,
                    OffensiveIndex = 0,
                    DefensiveIndex = 0,
                    EnemiesInRearArc = 0
                };
            });

        MoveUnitCommand capturedCommand = default;
        var commandCaptured = false;
        _clientGame.MoveUnit(Arg.Do<MoveUnitCommand>(cmd => { capturedCommand = cmd; commandCaptured = true; })).Returns(true);

        // Act
        await _sut.MakeDecision(_player, _turnState);

        // Assert - should pick path 2 as it includes more hexes
        commandCaptured.ShouldBeTrue();
        capturedCommand.MovementPath[^1].To.Coordinates.ShouldBe(targetHex2.ToData());
    }

    [Fact]
    public async Task ExecuteMoveForUnit_ShouldPreferFrontFacingPositions_WhenRearArcExposureDiffers()
    {
        // Arrange
        var mech = CreateTestMech();
        _player.AliveUnits.Returns([mech]);
        _clientGame.Players.Returns([_player]);

        var targetHex1 = new HexCoordinates(2, 2);
        var targetHex2 = new HexCoordinates(3, 3);
        var reachableHexes = new List<HexReachabilityData> { new(targetHex1, HexSurface.Ground, 1), new(targetHex2, HexSurface.Ground, 1) };
        _battleMap.GetReachableHexes(Arg.Any<HexPosition>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<IReadOnlySet<HexCoordinates>>(), Arg.Any<int?>())
            .Returns(reachableHexes);

        var targetPosition1 = new HexPosition(targetHex1, HexDirection.Top);
        var targetPosition2 = new HexPosition(targetHex2, HexDirection.Top);
        var pathSegment1 = new PathSegment(mech.Position!, targetPosition1, [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }]);
        var pathSegment2 = new PathSegment(mech.Position!, targetPosition2, [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }]);
        var path1 = new MovementPath([pathSegment1], MovementType.Walk);
        var path2 = new MovementPath([pathSegment2], MovementType.Walk);

        _battleMap.FindPath(Arg.Any<HexPosition>(), Arg.Any<HexPosition>(), MovementType.Walk,
                Arg.Any<int>(), Arg.Any<int>(), Arg.Any<IReadOnlySet<HexCoordinates>>(), PathFindingMode.Longest, Arg.Any<int?>())
            .Returns(callInfo =>
            {
                var destination = callInfo.ArgAt<HexPosition>(1);
                return destination.Coordinates.ToData() == targetHex1.ToData() ? path1 : path2;
            });

        _tacticalEvaluator.EvaluatePath(mech, Arg.Any<MovementPath>(), Arg.Any<IReadOnlyList<IUnit>>(), Arg.Any<ITurnState>())
            .Returns(callInfo =>
            {
                var path = callInfo.ArgAt<MovementPath>(1);

                // Both defensive/offensive are equal, only rear-arc differs
                var enemiesInRearArc = path.Destination.Coordinates.ToData() == targetHex1.ToData() ? 2 : 1;
                return new PositionScore
                {
                    Position = path.Destination,
                    MovementType = path.MovementType,
                    Path = path,
                    OffensiveIndex = 0,
                    DefensiveIndex = 0,
                    EnemiesInRearArc = enemiesInRearArc
                };
            });

        MoveUnitCommand capturedCommand = default;
        var commandCaptured = false;
        _clientGame.MoveUnit(Arg.Do<MoveUnitCommand>(cmd => { capturedCommand = cmd; commandCaptured = true; })).Returns(true);

        // Act
        await _sut.MakeDecision(_player, _turnState);

        // Assert
        commandCaptured.ShouldBeTrue();
        capturedCommand.MovementPath[^1].To.Coordinates.ShouldBe(targetHex2.ToData());
    }
    
    [Fact]
    public async Task ExecuteMoveForUnit_WhenNoCandidateScores_ShouldSkipTurn()
    {
        // Arrange
        var unit = CreateMockUnit(hasMoved: false, isDeployed: true);
        _player.AliveUnits.Returns([unit]);
        _clientGame.Players.Returns([_player]);
        
        // Mock empty reachable hexes (no candidates)
        _battleMap.GetReachableHexes(Arg.Any<HexPosition>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<IReadOnlySet<HexCoordinates>>(), Arg.Any<int?>())
            .Returns(new List<HexReachabilityData>());
        
        MoveUnitCommand capturedCommand = default;
        var commandCaptured = false;
        _clientGame.MoveUnit(Arg.Do<MoveUnitCommand>(cmd => { capturedCommand = cmd; commandCaptured = true; })).Returns(true);
        
        // Act
        await _sut.MakeDecision(_player, _turnState);
        
        // Assert
        commandCaptured.ShouldBeTrue();
        capturedCommand.MovementType.ShouldBe(MovementType.StandingStill);
    }

    [Fact]
    public async Task MakeDecision_WhenBotDecisionException_ShouldRethrow()
    {
        // Arrange
        _player.AliveUnits.Returns([]);
        _clientGame.Players.Returns([_player]);
        
        // Simulate SkipTurn being called with no valid units (will throw BotDecisionException)
        var unit = CreateMockUnit(hasMoved: false, isDeployed: false);
        unit.Position.Returns((HexPosition?)null);
        _player.AliveUnits.Returns([unit]);
        
        // Act & Assert
        var exception = await Should.ThrowAsync<BotDecisionException>(async () =>
        {
            await _sut.MakeDecision(_player, _turnState);
        });
        
        exception.DecisionEngineType.ShouldBe(nameof(MovementEngine));
        exception.PlayerId.ShouldBe(_player.Id);
    }

    [Fact]
    public async Task MakeDecision_WhenUnexpectedException_ShouldSkipTurn()
    {
        // Arrange
        var unit = CreateMockUnit(hasMoved: false, isDeployed: true);
        _player.AliveUnits.Returns([unit]);
        _clientGame.Players.Returns([_player]);
        
        // Set up the battle map to return valid paths
        var targetHex = new HexCoordinates(2, 2);
        var reachableHexes = new List<HexReachabilityData> { new(targetHex, HexSurface.Ground, 1) };
        
        _battleMap.GetReachableHexes(Arg.Any<HexPosition>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<IReadOnlySet<HexCoordinates>>(), Arg.Any<int?>())
            .Returns(reachableHexes);
        
        var targetPosition = new HexPosition(targetHex, HexDirection.Top);
        var startPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var pathSegment = new PathSegment(startPosition, targetPosition, [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }]);
        var movementPath = new MovementPath([pathSegment], MovementType.Walk);
        
        _battleMap.FindPath(Arg.Any<HexPosition>(), Arg.Any<HexPosition>(), Arg.Any<MovementType>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<IReadOnlySet<HexCoordinates>>(), PathFindingMode.Longest, Arg.Any<int?>())
            .Returns(movementPath);
        
        // Mock evaluator to throw an unexpected exception (this must come AFTER battle map setup)
        _tacticalEvaluator.EvaluatePath(Arg.Any<IUnit>(), Arg.Any<MovementPath>(), Arg.Any<IReadOnlyList<IUnit>>())
            .Returns(_ => throw new InvalidOperationException("Unexpected error"));
        
        MoveUnitCommand capturedCommand = default;
        var commandCaptured = false;
        _clientGame.MoveUnit(Arg.Do<MoveUnitCommand>(cmd => { capturedCommand = cmd; commandCaptured = true; })).Returns(true);
        
        // Act - Should not throw, should gracefully skip turn
        await _sut.MakeDecision(_player, _turnState);
        
        // Assert
        commandCaptured.ShouldBeTrue();
        capturedCommand.MovementType.ShouldBe(MovementType.StandingStill);
    }

    [Fact]
    public async Task MakeDecision_WhenAnExceptionOccursBeforeAUnitIsSelected_ShouldSkipTurnWithAnUnmovedUnit()
    {
        // Arrange - a failure outside path evaluation (here priority calculation) must still
        // degrade gracefully instead of leaving the phase without a command.
        var unit = CreateMockUnit(hasMoved: false, isDeployed: true);
        _player.AliveUnits.Returns([unit]);
        _clientGame.Players.Returns([_player]);

        var priorityCalculator = Substitute.For<IUnitPriorityCalculator>();
        priorityCalculator.CalculatePriority(Arg.Any<IUnit>(), Arg.Any<MovementPhaseState>())
            .Returns(_ => throw new InvalidOperationException("Priority calculation failed"));

        var components = new MovementEvaluationComponents(
            Substitute.For<IMoveCandidateProvider>(),
            priorityCalculator,
            Substitute.For<IMovementPathPlanner>(),
            new MovementCommandSender(_clientGame));
        var sut = new MovementEngine(_clientGame, components);

        MoveUnitCommand capturedCommand = default;
        var commandCaptured = false;
        _clientGame.MoveUnit(Arg.Do<MoveUnitCommand>(cmd => { capturedCommand = cmd; commandCaptured = true; })).Returns(true);

        // Act
        await sut.MakeDecision(_player, _turnState);

        // Assert - unitToMove is still null, so SkipTurn falls back to the first unmoved unit
        commandCaptured.ShouldBeTrue();
        capturedCommand.UnitId.ShouldBe(unit.Id);
        capturedCommand.MovementType.ShouldBe(MovementType.StandingStill);
    }
    
    [Fact]
    public async Task MakeDecision_WhenMascAvailable_ShouldActivateThenMove()
    {
        var mech = CreateTestMech();
        var masc = new Masc();
        mech.Parts[PartLocation.LeftTorso].TryAddComponent(masc, [0]).ShouldBeTrue();
        _player.AliveUnits.Returns([mech]);
        _clientGame.Players.Returns([_player]);
        SetupValidMovement();
        var activationCalled = false;
        _clientGame.ActivateMasc(Arg.Any<MascActivationCommand>())
            .Returns(callInfo =>
            {
                activationCalled = true;
                masc.ApplyActivation(0);
                return Task.FromResult(true);
            });
        _clientGame.MoveUnit(Arg.Any<MoveUnitCommand>()).Returns(true);

        await _sut.MakeDecision(_player, _turnState);

        activationCalled.ShouldBeTrue();
        await _clientGame.Received(1).MoveUnit(Arg.Is<MoveUnitCommand>(command =>
            command.UnitId == mech.Id));
    }

    [Fact]
    public async Task MakeDecision_WhenMascActivationEndsMovement_ShouldNotMove()
    {
        var mech = CreateTestMech();
        var masc = new Masc();
        mech.Parts[PartLocation.LeftTorso].TryAddComponent(masc, [0]).ShouldBeTrue();
        _player.AliveUnits.Returns([mech]);
        _clientGame.Players.Returns([_player]);
        _clientGame.ActivateMasc(Arg.Any<MascActivationCommand>())
            .Returns(callInfo =>
            {
                mech.Move(MovementPath.CreateSingleSegmentPath(mech.Position!), null, true);
                return Task.FromResult(true);
            });

        await _sut.MakeDecision(_player, _turnState);

        await _clientGame.Received(1).ActivateMasc(Arg.Is<MascActivationCommand>(command =>
            command.UnitId == mech.Id && command.PlayerId == _player.Id));
        await _clientGame.DidNotReceive().MoveUnit(Arg.Any<MoveUnitCommand>());
    }

    private void SetupValidMovement()
    {
        var targetHex = new HexCoordinates(2, 2);
        var reachableHexes = new List<HexReachabilityData> { new(targetHex, HexSurface.Ground, 1) };
        
        _battleMap.GetReachableHexes(Arg.Any<HexPosition>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<IReadOnlySet<HexCoordinates>>(), Arg.Any<int?>())
            .Returns(reachableHexes);
        
        var targetPosition = new HexPosition(targetHex, HexDirection.Top);
        var startPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var pathSegment = new PathSegment(startPosition, targetPosition, [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }]);
        var movementPath = new MovementPath([pathSegment], MovementType.Walk);
        
        _battleMap.FindPath(Arg.Any<HexPosition>(), Arg.Any<HexPosition>(), Arg.Any<MovementType>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<IReadOnlySet<HexCoordinates>>(), PathFindingMode.Longest, Arg.Any<int?>())
            .Returns(movementPath);
        
        var positionScore = new PositionScore
        {
            Position = targetPosition,
            MovementType = MovementType.Walk,
            Path = movementPath,
            OffensiveIndex = 10,
            DefensiveIndex = 5,
            EnemiesInRearArc = 0
        };
        
        _tacticalEvaluator.EvaluatePath(Arg.Any<IUnit>(), Arg.Any<MovementPath>(), Arg.Any<IReadOnlyList<IUnit>>())
            .Returns(positionScore);
    }

    private static void ConfigureLrmBoat(IUnit unit)
    {
        // Mock 20 LRM tubes
        var lrm20 = new Lrm20();
        unit.GetAvailableComponents<Weapon>().Returns([lrm20]);
    }

    private static void ConfigureScout(IUnit unit)
    {
        unit.GetAvailableComponents<Weapon>().Returns([]);
        unit.GetMovementPoints(MovementType.Walk).Returns(7);
        unit.GetMovementPoints(MovementType.Jump).Returns(0);
    }
    
    private static void ConfigureBrawler(IUnit unit)
    {
        unit.GetAvailableComponents<Weapon>().Returns([]);
        unit.GetMovementPoints(MovementType.Walk).Returns(3);
        unit.GetMovementPoints(MovementType.Jump).Returns(0);
    }

    private static IUnit CreateMockUnit(bool hasMoved, bool isDeployed = true, bool isImmobile = false, Guid? id = null)
    {
        var unit = Substitute.For<IUnit>();
        unit.Id.Returns(id ?? Guid.NewGuid());
        unit.HasMoved.Returns(hasMoved);
        unit.IsImmobile.Returns(isImmobile);
        unit.IsDeployed.Returns(isDeployed);
        unit.GetMovementPoints(MovementType.Walk).Returns(4);
        unit.GetMovementPoints(MovementType.Run).Returns(6);
        unit.GetMovementPoints(MovementType.Jump).Returns(0);
        unit.GetAvailableComponents<Weapon>().Returns([]);
        
        unit.IsDestroyed.Returns(false);

        if (isDeployed)
        {
            var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
            unit.Position.Returns(position);
        }
        else
        {
            unit.Position.Returns((HexPosition?)null);
        }
        
        return unit;
    }

    private static Mech CreateProneMech(bool canStandup)
    {
        var mech = CreateTestMech();
        mech.SetProne();
        
        if (!canStandup)
        {
            // Shutdown the mech so it can't stand up
            var shutdownData = new ShutdownData { Reason = ShutdownReason.Voluntary, Turn = 1 };
            mech.Shutdown(shutdownData);
        }
        
        return mech;
    }

    internal static Mech CreateTestMech()
    {
        var parts = CreateBasicPartsData(engineRating: 200);
        var centerTorso = parts.Single(p => p.Location == PartLocation.CenterTorso);
        
        // Add jump jets to enable jumping
        var jumpJetData = new ComponentData
        {
            Type = MakaMekComponent.JumpJet,
            Assignments = [new LocationSlotAssignment(PartLocation.CenterTorso, 3, 1)]
        };
        centerTorso.TryAddComponent(new JumpJets(jumpJetData)).ShouldBeTrue();
        
        var mech = new Mech("Test Jumper", "TST-1J", 50, parts);
        var pilot = new MechWarrior("Test", "Pilot");
        mech.AssignPilot(pilot);
        
        // Deploy the mech
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        mech.Deploy(position, null);
        
        return mech;
    }

    private static List<UnitPart> CreateBasicPartsData(int engineRating = 100)
    {
        var engineData = new ComponentData
        {
            Type = MakaMekComponent.Engine,
            Assignments =
            [
                new LocationSlotAssignment(PartLocation.CenterTorso, 0, 3),
                new LocationSlotAssignment(PartLocation.CenterTorso, 7, 3)
            ],
            SpecificData = new EngineStateData(EngineType.Fusion, engineRating)
        };
        var centerTorso = new CenterTorso("CenterTorso", 31, 10, 6);
        centerTorso.TryAddComponent(new Engine(engineData), [0, 1, 2, 7, 8, 9]).ShouldBeTrue();
        return
        [
            new Head("Head", 9, 3),
            centerTorso,
            new SideTorso("LeftTorso", PartLocation.LeftTorso, 25, 8, 6),
            new SideTorso("RightTorso", PartLocation.RightTorso, 25, 8, 6),
            new Arm("RightArm", PartLocation.RightArm, 17, 6),
            new Arm("LeftArm", PartLocation.LeftArm, 17, 6),
            new Leg("RightLeg", PartLocation.RightLeg, 25, 8),
            new Leg("LeftLeg", PartLocation.LeftLeg, 25, 8)
        ];
    }

    [Fact]
    public async Task MakeDecision_WhenPhaseActiveUnitIdSet_ShouldMoveThatUnit()
    {
        // Arrange
        var highPriorityUnit = CreateMockUnit(hasMoved: false, id: Guid.NewGuid());
        ConfigureLrmBoat(highPriorityUnit); // Priority 90
        
        var lowPriorityUnit = CreateMockUnit(hasMoved: false, id: Guid.NewGuid());
        ConfigureScout(lowPriorityUnit); // Priority 20
        
        _player.AliveUnits.Returns([highPriorityUnit, lowPriorityUnit]);
        _clientGame.Players.Returns([_player]);
        
        SetupValidMovement();
        
        MoveUnitCommand capturedCommand = default;
        var commandCaptured = false;
        _clientGame.MoveUnit(Arg.Do<MoveUnitCommand>(cmd => { capturedCommand = cmd; commandCaptured = true; })).Returns(true);
        
        // Simulate logic setting PhaseActiveUnitId to the low-priority unit
        var turnState = new TurnState(_clientGame.Id, _clientGame.Turn)
        {
            PhaseActiveUnitId = lowPriorityUnit.Id
        };
        
        // Act
        await _sut.MakeDecision(_player, turnState);
        
        // Assert
        commandCaptured.ShouldBeTrue();
        capturedCommand.UnitId.ShouldBe(lowPriorityUnit.Id);
    }

    [Fact]
    public async Task ExecuteMoveForUnit_WithFullAggressiveness_ShouldUseOffensiveFirstSorting()
    {
        // Arrange
        var mech = CreateTestMech();
        _player.AliveUnits.Returns([mech]);
        _clientGame.Players.Returns([_player]);

        var targetHex1 = new HexCoordinates(2, 2);
        var targetHex2 = new HexCoordinates(3, 3);
        var reachableHexes = new List<HexReachabilityData> { new(targetHex1, HexSurface.Ground, 1), new(targetHex2, HexSurface.Ground, 1) };
        _battleMap.GetReachableHexes(Arg.Any<HexPosition>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<IReadOnlySet<HexCoordinates>>(), Arg.Any<int?>())
            .Returns(reachableHexes);

        var targetPosition1 = new HexPosition(targetHex1, HexDirection.Top);
        var targetPosition2 = new HexPosition(targetHex2, HexDirection.Top);
        var pathSegment1 = new PathSegment(mech.Position!, targetPosition1, [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }]);
        var pathSegment2 = new PathSegment(mech.Position!, targetPosition2, [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }]);
        var path1 = new MovementPath([pathSegment1], MovementType.Walk);
        var path2 = new MovementPath([pathSegment2], MovementType.Walk);

        _battleMap.FindPath(Arg.Any<HexPosition>(), Arg.Any<HexPosition>(), MovementType.Walk,
                Arg.Any<int>(), Arg.Any<int>(), Arg.Any<IReadOnlySet<HexCoordinates>>(), PathFindingMode.Longest, Arg.Any<int?>())
            .Returns(callInfo =>
            {
                var destination = callInfo.ArgAt<HexPosition>(1);
                return destination.Coordinates.ToData() == targetHex1.ToData() ? path1 : path2;
            });

        // Position 1: High offensive (20), high defensive (20)
        // Position 2: Low offensive (5), low defensive (5)
        // With full aggressiveness (1.0): combined = 1.0 * offensive - 0 * defensive
        // Position 1 combined: 1.0 * 20 - 0 * 20 = 20
        // Position 2 combined: 1.0 * 5 - 0 * 5 = 5
        // Should prefer position 1 (higher combined score)
        _tacticalEvaluator.EvaluatePath(mech, Arg.Any<MovementPath>(), Arg.Any<IReadOnlyList<IUnit>>(), Arg.Any<ITurnState>())
            .Returns(callInfo =>
            {
                var path = callInfo.ArgAt<MovementPath>(1);
                var isPath1 = path.Destination.Coordinates.ToData() == targetHex1.ToData();
                return new PositionScore
                {
                    Position = path.Destination,
                    MovementType = path.MovementType,
                    Path = path,
                    OffensiveIndex = isPath1 ? 20 : 5,
                    DefensiveIndex = isPath1 ? 20 : 5,
                    EnemiesInRearArc = 0 // Equal rear arc exposure
                };
            });

        MoveUnitCommand capturedCommand = default;
        var commandCaptured = false;
        _clientGame.MoveUnit(Arg.Do<MoveUnitCommand>(cmd => { capturedCommand = cmd; commandCaptured = true; })).Returns(true);

        // Act - Use fully aggressive settings
        var aggressiveSettings = new BotSettings(1.0f);
        await _sut.MakeDecision(_player, _turnState, aggressiveSettings);

        // Assert - Should select position 1 (higher combined score)
        commandCaptured.ShouldBeTrue();
        capturedCommand.MovementPath[^1].To.Coordinates.ShouldBe(targetHex1.ToData());
    }

    [Fact]
    public async Task ExecuteMoveForUnit_WithZeroAggressiveness_ShouldUseDefensiveFirstSorting()
    {
        // Arrange
        var mech = CreateTestMech();
        _player.AliveUnits.Returns([mech]);
        _clientGame.Players.Returns([_player]);

        var targetHex1 = new HexCoordinates(2, 2);
        var targetHex2 = new HexCoordinates(3, 3);
        var reachableHexes = new List<HexReachabilityData> { new(targetHex1, HexSurface.Ground, 1), new(targetHex2, HexSurface.Ground, 1) };
        _battleMap.GetReachableHexes(Arg.Any<HexPosition>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<IReadOnlySet<HexCoordinates>>(), Arg.Any<int?>())
            .Returns(reachableHexes);

        var targetPosition1 = new HexPosition(targetHex1, HexDirection.Top);
        var targetPosition2 = new HexPosition(targetHex2, HexDirection.Top);
        var pathSegment1 = new PathSegment(mech.Position!, targetPosition1, [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }]);
        var pathSegment2 = new PathSegment(mech.Position!, targetPosition2, [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }]);
        var path1 = new MovementPath([pathSegment1], MovementType.Walk);
        var path2 = new MovementPath([pathSegment2], MovementType.Walk);

        _battleMap.FindPath(Arg.Any<HexPosition>(), Arg.Any<HexPosition>(), MovementType.Walk,
                Arg.Any<int>(), Arg.Any<int>(), Arg.Any<IReadOnlySet<HexCoordinates>>(), PathFindingMode.Longest, Arg.Any<int?>())
            .Returns(callInfo =>
            {
                var destination = callInfo.ArgAt<HexPosition>(1);
                return destination.Coordinates.ToData() == targetHex1.ToData() ? path1 : path2;
            });

        // Position 1: High offensive (20), high defensive (20)
        // Position 2: Low offensive (5), low defensive (5)
        // With zero aggressiveness (0.0): combined = 0 * offensive - 1.0 * defensive
        // Position 1 combined: 0 * 20 - 1.0 * 20 = -20
        // Position 2 combined: 0 * 5 - 1.0 * 5 = -5
        // Should prefer position 2 (higher combined score, less defensive penalty)
        _tacticalEvaluator.EvaluatePath(mech, Arg.Any<MovementPath>(), Arg.Any<IReadOnlyList<IUnit>>(), Arg.Any<ITurnState>())
            .Returns(callInfo =>
            {
                var path = callInfo.ArgAt<MovementPath>(1);
                var isPath1 = path.Destination.Coordinates.ToData() == targetHex1.ToData();
                return new PositionScore
                {
                    Position = path.Destination,
                    MovementType = path.MovementType,
                    Path = path,
                    OffensiveIndex = isPath1 ? 20 : 5,
                    DefensiveIndex = isPath1 ? 20 : 5,
                    EnemiesInRearArc = 0 // Equal rear arc exposure
                };
            });

        MoveUnitCommand capturedCommand = default;
        var commandCaptured = false;
        _clientGame.MoveUnit(Arg.Do<MoveUnitCommand>(cmd => { capturedCommand = cmd; commandCaptured = true; })).Returns(true);

        // Act - Use fully defensive settings
        var defensiveSettings = new BotSettings(0.0f);
        await _sut.MakeDecision(_player, _turnState, defensiveSettings);

        // Assert - Should select position 2 (higher combined score, less defensive penalty)
        commandCaptured.ShouldBeTrue();
        capturedCommand.MovementPath[^1].To.Coordinates.ShouldBe(targetHex2.ToData());
    }

        [Theory]
        [InlineData(0.0f)]
        [InlineData(1.0f)]
        public async Task ExecuteMoveForUnit_WithRearArcDifference_ShouldPrioritizeRearArcRegardlessOfAggressiveness(float aggressivenessIndex){
        // Arrange
        var mech = CreateTestMech();
        _player.AliveUnits.Returns([mech]);
        _clientGame.Players.Returns([_player]);

        var targetHex1 = new HexCoordinates(2, 2);
        var targetHex2 = new HexCoordinates(3, 3);
        var reachableHexes = new List<HexReachabilityData> { new(targetHex1, HexSurface.Ground, 1), new(targetHex2, HexSurface.Ground, 1) };
        _battleMap.GetReachableHexes(Arg.Any<HexPosition>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<IReadOnlySet<HexCoordinates>>(), Arg.Any<int?>())
            .Returns(reachableHexes);

        var targetPosition1 = new HexPosition(targetHex1, HexDirection.Top);
        var targetPosition2 = new HexPosition(targetHex2, HexDirection.Top);
        var pathSegment1 = new PathSegment(mech.Position!, targetPosition1, [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }]);
        var pathSegment2 = new PathSegment(mech.Position!, targetPosition2, [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }]);
        var path1 = new MovementPath([pathSegment1], MovementType.Walk);
        var path2 = new MovementPath([pathSegment2], MovementType.Walk);

        _battleMap.FindPath(Arg.Any<HexPosition>(), Arg.Any<HexPosition>(), MovementType.Walk,
                Arg.Any<int>(), Arg.Any<int>(), Arg.Any<IReadOnlySet<HexCoordinates>>(), PathFindingMode.Longest, Arg.Any<int?>())
            .Returns(callInfo =>
            {
                var destination = callInfo.ArgAt<HexPosition>(1);
                return destination.Coordinates.ToData() == targetHex1.ToData() ? path1 : path2;
            });

        // Position 1: High offensive (100), low defensive (5), but 2 enemies in rear arc
        // Position 2: Low offensive (1), high defensive (20), but 0 enemies in rear arc
        // Regardless of aggressiveness, position 2 should be preferred (fewer rear arc enemies is primary sort key)
        _tacticalEvaluator.EvaluatePath(mech, Arg.Any<MovementPath>(), Arg.Any<IReadOnlyList<IUnit>>(), Arg.Any<ITurnState>())
            .Returns(callInfo =>
            {
                var path = callInfo.ArgAt<MovementPath>(1);
                var isPath1 = path.Destination.Coordinates.ToData() == targetHex1.ToData();
                return new PositionScore
                {
                    Position = path.Destination,
                    MovementType = path.MovementType,
                    Path = path,
                    OffensiveIndex = isPath1 ? 100 : 1,
                    DefensiveIndex = isPath1 ? 5 : 20,
                    EnemiesInRearArc = isPath1 ? 2 : 0
                };
            });

        MoveUnitCommand capturedCommand = default;
        var commandCaptured = false;
        _clientGame.MoveUnit(Arg.Do<MoveUnitCommand>(cmd => { capturedCommand = cmd; commandCaptured = true; })).Returns(true);

        // Act - Test with full aggressiveness (should still prioritize rear arc)
        var aggressiveSettings = new BotSettings(aggressivenessIndex);
        await _sut.MakeDecision(_player, _turnState, aggressiveSettings);

        // Assert - Should select position 2 (fewer enemies in rear arc)
        commandCaptured.ShouldBeTrue();
        capturedCommand.MovementPath[^1].To.Coordinates.ShouldBe(targetHex2.ToData());
    }
}
