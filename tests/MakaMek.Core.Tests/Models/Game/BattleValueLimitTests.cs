using Microsoft.Extensions.Logging;
using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Mechanics;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Mechs.Falling;
using Sanet.MakaMek.Core.Models.Game.Mechanics.PhysicalAttack;
using Sanet.MakaMek.Core.Models.Game.Players;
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
    private readonly Dictionary<Guid, int> _valuesByUnitId = [];
    private readonly TestGame _sut;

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
        _sut = new TestGame(_mechFactory, _battleValueCalculator);
    }

    [Fact]
    public void ValidateJoin_WhenLimitIsUnlimited_DoesNotCreateUnitsOrCalculateBattleValue()
    {
        var unitData = CreateUnitData(500);
        var command = CreateJoinCommand(Guid.NewGuid(), [unitData]);

        var result = _sut.Validate(command);

        result.IsValid.ShouldBeTrue();
        _mechFactory.DidNotReceive().Create(Arg.Any<UnitData>());
        _battleValueCalculator.DidNotReceive().CalculateBattleValue(Arg.Any<IUnit>());
    }

    [Fact]
    public void AdmitPlayer_WhenForceMatchesLimitExactly_AddsPlayerAndUnits()
    {
        _sut.ApplyConfig(Limit(500));
        var unitData = CreateUnitData(500);
        var command = CreateJoinCommand(Guid.NewGuid(), [unitData]);

        var result = _sut.AdmitPlayerForTest(command);

        result.IsValid.ShouldBeTrue();
        var player = _sut.Players.ShouldHaveSingleItem();
        player.Units.ShouldHaveSingleItem();
    }

    [Fact]
    public void AdmitPlayer_WhenForceExceedsLimitByOne_RejectsWithReasonWithoutAddingPlayerOrUnits()
    {
        _sut.ApplyConfig(Limit(499));
        var unitData = CreateUnitData(500);
        var command = CreateJoinCommand(Guid.NewGuid(), [unitData]);

        var result = _sut.AdmitPlayerForTest(command);

        result.IsValid.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.BattleValueLimitExceeded);
        _sut.Players.ShouldBeEmpty();
    }

    [Fact]
    public void OnPlayerJoined_AppliesServerAcceptedJoinEvenWhenLocalLimitIsStricter()
    {
        _sut.ApplyConfig(Limit(100));
        var command = CreateJoinCommand(Guid.NewGuid(), [CreateUnitData(500)]);

        var joined = _sut.OnPlayerJoinedForTest(command);

        joined.ShouldBeTrue();
        _sut.Players.ShouldHaveSingleItem().Units.ShouldHaveSingleItem();
        _battleValueCalculator.DidNotReceive().CalculateBattleValue(Arg.Any<IUnit>());
    }

    [Fact]
    public void OnPlayerJoined_StillRejectsDuplicatePlayers()
    {
        var command = CreateJoinCommand(Guid.NewGuid(), [CreateUnitData(500)]);
        _sut.OnPlayerJoinedForTest(command).ShouldBeTrue();

        _sut.OnPlayerJoinedForTest(command).ShouldBeFalse();

        _sut.Players.ShouldHaveSingleItem();
    }

    [Fact]
    public void ValidateJoin_SumsBattleValueAcrossAllUnits()
    {
        var exactUnits = new[] { CreateUnitData(300), CreateUnitData(700) };
        _sut.ApplyConfig(Limit(1000));
        _sut.Validate(CreateJoinCommand(Guid.NewGuid(), exactUnits)).IsValid.ShouldBeTrue();

        var overUnits = new[] { CreateUnitData(300), CreateUnitData(700) };
        _sut.ApplyConfig(Limit(999));
        var result = _sut.Validate(CreateJoinCommand(Guid.NewGuid(), overUnits));

        result.IsValid.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.BattleValueLimitExceeded);
    }

    [Fact]
    public void AdmitPlayer_EachPlayerReceivesAFullIndependentBudget()
    {
        _sut.ApplyConfig(Limit(500));

        var player1 = _sut.AdmitPlayerForTest(CreateJoinCommand(Guid.NewGuid(), [CreateUnitData(500)]));
        var player2 = _sut.AdmitPlayerForTest(CreateJoinCommand(Guid.NewGuid(), [CreateUnitData(500)]));

        player1.IsValid.ShouldBeTrue();
        player2.IsValid.ShouldBeTrue();
        _sut.Players.Count.ShouldBe(2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ValidateJoin_WhenUnitDataCannotBeProcessed_ReturnsValidationFailed(bool throwFromFactory)
    {
        _sut.ApplyConfig(Limit(500));
        var unitData = CreateUnitData(500);
        var command = CreateJoinCommand(Guid.NewGuid(), [unitData]);
        if (throwFromFactory)
        {
            _mechFactory.Create(Arg.Any<UnitData>())
                .Returns(_ => throw new ArgumentException("invalid unit data"));
        }
        else
        {
            _battleValueCalculator.CalculateBattleValue(Arg.Any<IUnit>())
                .Returns(_ => throw new InvalidOperationException("cannot calculate"));
        }

        var result = _sut.Validate(command);

        result.IsValid.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.ValidationFailed);
    }

    [Fact]
    public void ValidateJoin_UsesRealFactoryAndDesignBattleValueCalculator()
    {
        var rulesProvider = new TotalWarfareRulesProvider();
        var realFactory = new MechFactory(
            rulesProvider,
            new ClassicBattletechComponentProvider(),
            Substitute.For<ILocalizationService>());
        var realCalculator = new MechBattleValueCalculator(rulesProvider);
        var unitData = MechFactoryTests.CreateDummyMechData();
        var designBattleValue = realCalculator.CalculateBattleValue(realFactory.Create(unitData)).Total;
        var game = new TestGame(realFactory, realCalculator);

        game.ApplyConfig(Limit(designBattleValue));
        game.Validate(CreateJoinCommand(Guid.NewGuid(), [unitData])).IsValid.ShouldBeTrue();

        game.ApplyConfig(Limit(designBattleValue - 1));
        var result = game.Validate(CreateJoinCommand(Guid.NewGuid(), [unitData]));

        result.IsValid.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.BattleValueLimitExceeded);
    }

    private UnitData CreateUnitData(int battleValue)
    {
        var unitData = MechFactoryTests.CreateDummyMechData();
        unitData.Id = Guid.NewGuid();
        _valuesByUnitId[unitData.Id.Value] = battleValue;
        return unitData;
    }

    private static JoinGameCommand CreateJoinCommand(Guid playerId, IEnumerable<UnitData> units) =>
        new()
        {
            PlayerId = playerId,
            PlayerName = "Player",
            GameOriginId = Guid.NewGuid(),
            Units = [.. units],
            Tint = "#FF0000",
            PilotAssignments = []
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

    private sealed class TestGame : BaseGame
    {
        public TestGame(IMechFactory mechFactory, IBattleValueCalculator battleValueCalculator)
            : base(
                new TotalWarfareRulesProvider(),
                mechFactory,
                Substitute.For<ICommandPublisher>(),
                Substitute.For<IToHitCalculator>(),
                Substitute.For<IPilotingSkillCalculator>(),
                Substitute.For<IConsciousnessCalculator>(),
                Substitute.For<IHeatEffectsCalculator>(),
                battleValueCalculator,
                new PhysicalAttackEligibility(),
                Substitute.For<IPhysicalAttackCalculator>(),
                Substitute.For<IMovementAttackValidator>(),
                Substitute.For<ILogger>())
        {
        }

        public void ApplyConfig(GameServerConfig config) => SetServerConfig(config);

        public CommandValidationResult Validate(IGameCommand command) => ValidateCommand(command);

        public CommandValidationResult AdmitPlayerForTest(JoinGameCommand command) => AdmitPlayer(command);

        public bool OnPlayerJoinedForTest(JoinGameCommand command) => OnPlayerJoined(command);

        public override void HandleCommand(IGameCommand command)
        {
        }

        protected override PlayerControlType? GetLocalPlayerControlType(Guid playerId) => null;
    }
}
