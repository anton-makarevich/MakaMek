using Microsoft.Extensions.Logging;
using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Bots.Data;
using Sanet.MakaMek.Bots.Models;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Data.Game.Players;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Mechanics;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Mechs.Falling;
using Sanet.MakaMek.Core.Models.Game.Mechanics.PhysicalAttack;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Services.Cryptography;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Presentation.ViewModels.Setup;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels.Setup;

public class LocalPlayerCommandsTests
{
    [Fact]
    public async Task PublishJoin_WhenJoinFails_RestoresLocalPlayerEditableState()
    {
        var rulesProvider = new TotalWarfareRulesProvider();
        var mechFactory = new MechFactory(
            rulesProvider,
            new ClassicBattletechComponentProvider(),
            Substitute.For<ILocalizationService>());
        var battleValueCalculator = Substitute.For<IBattleValueCalculator>();
        battleValueCalculator.CalculateBattleValue(Arg.Any<IUnit>())
            .Returns(_ => Breakdown(500));
        using var game = new ClientGame(
            rulesProvider,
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
            Substitute.For<IBattleMapFactory>(),
            Substitute.For<IHashService>(),
            Substitute.For<ILogger<ClientGame>>());
        game.ApplyHostServerConfig(new GameServerConfig { MaxBattleValuePerPlayer = 100 });
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var playerVm = new PlayerViewModel(player, isLocalPlayer: true);
        await playerVm.AddUnit(MechFactoryTests.CreateDummyMechData());

        await new LocalPlayerCommands(Substitute.For<IBotManager>()).PublishJoin(game, playerVm);

        playerVm.Player.Status.ShouldBe(PlayerStatus.NotJoined);
        playerVm.CanAddUnit.ShouldBeTrue();
        playerVm.CanRemoveUnit.ShouldBeTrue();
    }

    [Fact]
    public async Task PublishJoin_WhenJoiningThrows_RestoresLocalPlayerEditableState()
    {
        var rulesProvider = new TotalWarfareRulesProvider();
        var mechFactory = new MechFactory(
            rulesProvider,
            new ClassicBattletechComponentProvider(),
            Substitute.For<ILocalizationService>());
        var battleValueCalculator = Substitute.For<IBattleValueCalculator>();
        battleValueCalculator.CalculateBattleValue(Arg.Any<IUnit>())
            .Returns(_ => Breakdown(500));
        var commandPublisher = Substitute.For<ICommandPublisher>();
        commandPublisher.When(p => p.PublishCommand(Arg.Any<IGameCommand>()))
            .Throw(new InvalidOperationException("transport unavailable"));
        using var game = new ClientGame(
            rulesProvider,
            mechFactory,
            commandPublisher,
            Substitute.For<IToHitCalculator>(),
            Substitute.For<IPilotingSkillCalculator>(),
            Substitute.For<IConsciousnessCalculator>(),
            Substitute.For<IHeatEffectsCalculator>(),
            battleValueCalculator,
            new PhysicalAttackEligibility(),
            Substitute.For<IPhysicalAttackCalculator>(),
            Substitute.For<IMovementAttackValidator>(),
            Substitute.For<IBattleMapFactory>(),
            Substitute.For<IHashService>(),
            Substitute.For<ILogger<ClientGame>>());
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var playerVm = new PlayerViewModel(player, isLocalPlayer: true);
        await playerVm.AddUnit(MechFactoryTests.CreateDummyMechData());

        var logger = Substitute.For<ILogger<LocalPlayerCommands>>();
        await new LocalPlayerCommands(Substitute.For<IBotManager>(), logger).PublishJoin(game, playerVm);

        playerVm.Player.Status.ShouldBe(PlayerStatus.NotJoined);
        playerVm.CanAddUnit.ShouldBeTrue();
        playerVm.CanRemoveUnit.ShouldBeTrue();
        logger.Received(1).Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            Arg.Is<Exception>(ex => ex.Message == "transport unavailable"),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task PublishJoin_WhenBotJoinFails_RemovesBotRegistration()
    {
        var rulesProvider = new TotalWarfareRulesProvider();
        var mechFactory = new MechFactory(
            rulesProvider,
            new ClassicBattletechComponentProvider(),
            Substitute.For<ILocalizationService>());
        var battleValueCalculator = Substitute.For<IBattleValueCalculator>();
        battleValueCalculator.CalculateBattleValue(Arg.Any<IUnit>())
            .Returns(_ => Breakdown(500));
        using var game = new ClientGame(
            rulesProvider,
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
            Substitute.For<IBattleMapFactory>(),
            Substitute.For<IHashService>(),
            Substitute.For<ILogger<ClientGame>>());
        game.ApplyHostServerConfig(new GameServerConfig { MaxBattleValuePerPlayer = 100 });
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Bot);
        var playerVm = new PlayerViewModel(player, isLocalPlayer: true);
        await playerVm.AddUnit(MechFactoryTests.CreateDummyMechData());
        var botManager = Substitute.For<IBotManager>();

        await new LocalPlayerCommands(botManager).PublishJoin(game, playerVm);

        botManager.Received(1).AddBot(player, Arg.Any<BotSettings>());
        botManager.Received(1).RemoveBot(player.Id);
        playerVm.Player.Status.ShouldBe(PlayerStatus.NotJoined);
    }

    [Fact]
    public async Task PublishJoin_WhenBotJoinThrows_RemovesBotRegistration()
    {
        var rulesProvider = new TotalWarfareRulesProvider();
        var mechFactory = new MechFactory(
            rulesProvider,
            new ClassicBattletechComponentProvider(),
            Substitute.For<ILocalizationService>());
        var battleValueCalculator = Substitute.For<IBattleValueCalculator>();
        battleValueCalculator.CalculateBattleValue(Arg.Any<IUnit>())
            .Returns(_ => Breakdown(500));
        var commandPublisher = Substitute.For<ICommandPublisher>();
        commandPublisher.When(p => p.PublishCommand(Arg.Any<IGameCommand>()))
            .Throw(new InvalidOperationException("transport unavailable"));
        using var game = new ClientGame(
            rulesProvider,
            mechFactory,
            commandPublisher,
            Substitute.For<IToHitCalculator>(),
            Substitute.For<IPilotingSkillCalculator>(),
            Substitute.For<IConsciousnessCalculator>(),
            Substitute.For<IHeatEffectsCalculator>(),
            battleValueCalculator,
            new PhysicalAttackEligibility(),
            Substitute.For<IPhysicalAttackCalculator>(),
            Substitute.For<IMovementAttackValidator>(),
            Substitute.For<IBattleMapFactory>(),
            Substitute.For<IHashService>(),
            Substitute.For<ILogger<ClientGame>>());
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Bot);
        var playerVm = new PlayerViewModel(player, isLocalPlayer: true);
        await playerVm.AddUnit(MechFactoryTests.CreateDummyMechData());
        var botManager = Substitute.For<IBotManager>();

        await new LocalPlayerCommands(botManager).PublishJoin(game, playerVm);

        botManager.Received(1).AddBot(player, Arg.Any<BotSettings>());
        botManager.Received(1).RemoveBot(player.Id);
        playerVm.Player.Status.ShouldBe(PlayerStatus.NotJoined);
    }

    [Fact]
    public async Task PublishJoin_WhenHumanJoinFails_DoesNotRemoveBotRegistration()
    {
        var rulesProvider = new TotalWarfareRulesProvider();
        var mechFactory = new MechFactory(
            rulesProvider,
            new ClassicBattletechComponentProvider(),
            Substitute.For<ILocalizationService>());
        var battleValueCalculator = Substitute.For<IBattleValueCalculator>();
        battleValueCalculator.CalculateBattleValue(Arg.Any<IUnit>())
            .Returns(_ => Breakdown(500));
        using var game = new ClientGame(
            rulesProvider,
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
            Substitute.For<IBattleMapFactory>(),
            Substitute.For<IHashService>(),
            Substitute.For<ILogger<ClientGame>>());
        game.ApplyHostServerConfig(new GameServerConfig { MaxBattleValuePerPlayer = 100 });
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var playerVm = new PlayerViewModel(player, isLocalPlayer: true);
        await playerVm.AddUnit(MechFactoryTests.CreateDummyMechData());
        var botManager = Substitute.For<IBotManager>();

        await new LocalPlayerCommands(botManager).PublishJoin(game, playerVm);

        botManager.DidNotReceive().AddBot(Arg.Any<IPlayer>(), Arg.Any<BotSettings>());
        botManager.DidNotReceive().RemoveBot(Arg.Any<Guid>());
        playerVm.Player.Status.ShouldBe(PlayerStatus.NotJoined);
    }

    private static BattleValueBreakdown Breakdown(int total) =>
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
            EquipmentBattleValue = 100,
            TonnageBattleValue = 0,
            WeaponBattleRating = 0,
            BattleValueMovementPoints = 0,
            SpeedFactor = 0,
            OffensiveBattleRating = 0,
            PilotSkillMultiplier = 1,
            UnskilledBattleValue = total,
            Total = total
        };
}
