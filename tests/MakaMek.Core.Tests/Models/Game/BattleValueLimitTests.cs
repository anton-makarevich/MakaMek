using Microsoft.Extensions.Logging;
using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Data.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Dice;
using Sanet.MakaMek.Core.Models.Game.Mechanics;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Mechs.Falling;
using Sanet.MakaMek.Core.Models.Game.Mechanics.PhysicalAttack;
using Sanet.MakaMek.Core.Models.Game.Mechanics.WeaponAttack;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Core.Utils;
using Shouldly;

namespace Sanet.MakaMek.Core.Tests.Models.Game;

public class BattleValueLimitTests
{
    private readonly IRulesProvider _rulesProvider = new TotalWarfareRulesProvider();
    private readonly IMechFactory _mechFactory;
    private readonly IBattleValueCalculator _battleValueCalculator = Substitute.For<IBattleValueCalculator>();
    private readonly ICommandPublisher _commandPublisher = Substitute.For<ICommandPublisher>();
    private readonly Dictionary<Guid, int> _valuesByUnitId = [];

    public BattleValueLimitTests()
    {
        var realMechFactory = new MechFactory(
            _rulesProvider,
            new ClassicBattletechComponentProvider(),
            Substitute.For<ILocalizationService>());
        _mechFactory = Substitute.For<IMechFactory>();
        _mechFactory.Create(Arg.Any<UnitData>())
            .Returns(callInfo => realMechFactory.Create(callInfo.Arg<UnitData>()));
        _battleValueCalculator.CalculateBattleValue(Arg.Any<IUnit>()).Returns(callInfo =>
            CreateBreakdown(_valuesByUnitId[callInfo.Arg<IUnit>().Id]));
    }

    [Fact]
    public void Join_WhenLimitIsUnlimited_IsAcceptedWithoutCalculatingBattleValue()
    {
        var sut = CreateServerGame(_mechFactory, _battleValueCalculator, null);

        sut.HandleCommand(CreateJoinCommand(Guid.NewGuid(), [CreateUnitData(500)]));

        sut.Players.ShouldHaveSingleItem();
        _battleValueCalculator.DidNotReceive().CalculateBattleValue(Arg.Any<IUnit>());
    }

    [Fact]
    public void Join_WhenForceMatchesLimitExactly_AddsPlayerAndUnits()
    {
        var sut = CreateServerGame(_mechFactory, _battleValueCalculator, Limit(500));

        sut.HandleCommand(CreateJoinCommand(Guid.NewGuid(), [CreateUnitData(500)]));

        sut.Players.ShouldHaveSingleItem().Units.ShouldHaveSingleItem();
        _commandPublisher.DidNotReceive().PublishCommand(Arg.Any<ErrorCommand>());
    }

    [Fact]
    public void Join_WhenForceExceedsLimitByOne_IsRejectedWithReasonWithoutAddingPlayer()
    {
        var sut = CreateServerGame(_mechFactory, _battleValueCalculator, Limit(499));
        var idempotencyKey = Guid.NewGuid();

        sut.HandleCommand(CreateJoinCommand(Guid.NewGuid(), [CreateUnitData(500)], idempotencyKey));

        sut.Players.ShouldBeEmpty();
        sut.CommandLog.ShouldBeEmpty();
        _commandPublisher.Received(1).PublishCommand(Arg.Is<ErrorCommand>(cmd =>
            cmd.GameOriginId == sut.Id &&
            cmd.IdempotencyKey == idempotencyKey &&
            cmd.ErrorCode == ErrorCode.BattleValueLimitExceeded));
        _commandPublisher.DidNotReceive().PublishCommand(Arg.Any<JoinGameCommand>());
    }

    [Fact]
    public void Join_SumsBattleValueAcrossAllUnits()
    {
        var sut = CreateServerGame(_mechFactory, _battleValueCalculator, Limit(999));

        sut.HandleCommand(CreateJoinCommand(Guid.NewGuid(), [CreateUnitData(300), CreateUnitData(700)]));

        sut.Players.ShouldBeEmpty();
        _commandPublisher.Received(1).PublishCommand(Arg.Is<ErrorCommand>(cmd =>
            cmd.ErrorCode == ErrorCode.BattleValueLimitExceeded));
    }

    [Fact]
    public void Join_EachPlayerReceivesAFullIndependentBudget()
    {
        var sut = CreateServerGame(_mechFactory, _battleValueCalculator, Limit(500));

        sut.HandleCommand(CreateJoinCommand(Guid.NewGuid(), [CreateUnitData(500)]));
        sut.HandleCommand(CreateJoinCommand(Guid.NewGuid(), [CreateUnitData(500)]));

        sut.Players.Count.ShouldBe(2);
    }


    [Fact]
    public void Join_WhenUnitCreationFails_RejectsWithValidationFailedAndReleasesIdempotencyKey()
    {
        var sut = CreateServerGame(_mechFactory, _battleValueCalculator, Limit(500));
        var playerId = Guid.NewGuid();
        var idempotencyKey = Guid.NewGuid();
        var invalidUnit = CreateUnitData(100);
        _mechFactory.Create(Arg.Is<UnitData>(u => u.Id == invalidUnit.Id))
            .Returns(_ => throw new ArgumentException("Invalid unit data"));

        sut.HandleCommand(CreateJoinCommand(playerId, [invalidUnit], idempotencyKey));
        sut.HandleCommand(CreateJoinCommand(playerId, [CreateUnitData(100)], idempotencyKey));

        sut.Players.ShouldHaveSingleItem().Id.ShouldBe(playerId);
        _commandPublisher.Received(1).PublishCommand(Arg.Is<ErrorCommand>(cmd =>
            cmd.IdempotencyKey == idempotencyKey &&
            cmd.ErrorCode == ErrorCode.ValidationFailed));
        _commandPublisher.DidNotReceive().PublishCommand(Arg.Is<ErrorCommand>(cmd =>
            cmd.ErrorCode == ErrorCode.DuplicateCommand));
    }

    [Fact]
    public void Join_UsesRealFactoryAndDesignBattleValueCalculator()
    {
        var realFactory = new MechFactory(
            _rulesProvider,
            new ClassicBattletechComponentProvider(),
            Substitute.For<ILocalizationService>());
        var realCalculator = new MechBattleValueCalculator(_rulesProvider);
        var unitData = MechFactoryTests.CreateDummyMechData();
        var designBattleValue = realCalculator.CalculateBattleValue(realFactory.Create(unitData)).Total;

        var exactFit = CreateServerGame(realFactory, realCalculator, Limit(designBattleValue));
        exactFit.HandleCommand(CreateJoinCommand(Guid.NewGuid(), [unitData]));
        var overLimit = CreateServerGame(realFactory, realCalculator, Limit(designBattleValue - 1));
        overLimit.HandleCommand(CreateJoinCommand(Guid.NewGuid(), [unitData]));

        exactFit.Players.ShouldHaveSingleItem();
        overLimit.Players.ShouldBeEmpty();
    }

    [Fact]
    public void Join_AfterConfigUpdateOnEmptyLobby_IsValidatedAgainstTheNewLimit()
    {
        var sut = CreateServerGame(_mechFactory, _battleValueCalculator, null);

        sut.TryUpdateServerConfig(Limit(499)).ShouldBeTrue();
        sut.HandleCommand(CreateJoinCommand(Guid.NewGuid(), [CreateUnitData(500)]));

        sut.Players.ShouldBeEmpty();
    }

    [Fact]
    public void LobbyStatusRequest_PublishesTheServerConfig()
    {
        var sut = CreateServerGame(_mechFactory, _battleValueCalculator, Limit(500));

        sut.HandleCommand(new RequestGameLobbyStatusCommand { GameOriginId = Guid.NewGuid() });

        _commandPublisher.Received(1).PublishCommand(Arg.Is<GameServerConfigUpdatedCommand>(cmd =>
            cmd.GameOriginId == sut.Id && cmd.Config == Limit(500)));
    }

    private UnitData CreateUnitData(int battleValue)
    {
        var unitData = MechFactoryTests.CreateDummyMechData();
        unitData.Id = Guid.NewGuid();
        _valuesByUnitId[unitData.Id.Value] = battleValue;
        return unitData;
    }

    private static JoinGameCommand CreateJoinCommand(
        Guid playerId,
        IEnumerable<UnitData> units,
        Guid? idempotencyKey = null) =>
        new()
        {
            PlayerId = playerId,
            PlayerName = "Player",
            GameOriginId = Guid.NewGuid(),
            Units = [.. units],
            Tint = "#FF0000",
            PilotAssignments = [],
            IdempotencyKey = idempotencyKey
        };

    private static GameServerConfig Limit(int maxBattleValue) =>
        new() { MaxBattleValuePerPlayer = maxBattleValue };

    internal static BattleValueBreakdown CreateBreakdown(int total) =>
        new()
        {
            ArmorPoints = 0,
            StructurePoints = 0,
            ArmorBattleValue = 0,
            StructureBattleValue = 0,
            GyroBattleValue = 0,
            DefensiveEquipmentBattleValue = 0,
            ExplosiveAmmoPenalty = 0,
            DefensiveSubtotal = 0,
            TargetMovementModifier = 0,
            DefensiveFactor = 0,
            DefensiveBattleRating = 0,
            HeatSinkCapacity = 0,
            MovementHeat = 0,
            HeatEfficiency = 0,
            TotalWeaponHeat = 0,
            Weapons = [],
            AmmoBattleValue = 0,
            EquipmentBattleValue = 0,
            TonnageBattleValue = 0,
            WeaponBattleRating = 0,
            BattleValueMovementPoints = 0,
            SpeedFactor = 0,
            OffensiveBattleRating = 0,
            PilotSkillMultiplier = 1,
            UnskilledBattleValue = total,
            Total = total
        };

    private ServerGame CreateServerGame(
        IMechFactory mechFactory,
        IBattleValueCalculator battleValueCalculator,
        GameServerConfig? serverConfig) =>
        new(_rulesProvider,
            mechFactory,
            _commandPublisher,
            Substitute.For<IDiceRoller>(),
            Substitute.For<IToHitCalculator>(),
            Substitute.For<IDamageTransferCalculator>(),
            Substitute.For<ICriticalHitsCalculator>(),
            Substitute.For<IHullBreachCalculator>(),
            Substitute.For<IPilotingSkillCalculator>(),
            Substitute.For<IConsciousnessCalculator>(),
            Substitute.For<IHeatEffectsCalculator>(),
            battleValueCalculator,
            new PhysicalAttackEligibility(),
            Substitute.For<IPhysicalAttackCalculator>(),
            Substitute.For<IMovementAttackValidator>(),
            Substitute.For<IFallProcessor>(),
            Substitute.For<IWeaponAttackResolver>(),
            Substitute.For<IPhysicalAttackResolver>(),
            Substitute.For<ILogger<ServerGame>>(),
            new BattleTechPhaseManager(),
            serverConfig);
}
