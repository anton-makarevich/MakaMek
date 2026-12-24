using AsyncAwaitBestPractices.MVVM;
using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Bots.Models;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Data.Game.Players;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Models.Game.Factories;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.Setup;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MakaMek.Services;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels.Setup;

public class GameSetupSessionRandomUnitsTests
{
    private readonly IUnitsLoader _unitsLoader = Substitute.For<IUnitsLoader>();
    private readonly IBattleValueCalculator _battleValueCalculator = Substitute.For<IBattleValueCalculator>();
    private readonly IDispatcherService _dispatcherService = Substitute.For<IDispatcherService>();
    private readonly Dictionary<string, int> _designBattleValues = [];
    private readonly GameSetupSession _session;

    public GameSetupSessionRandomUnitsTests()
    {
        var mechFactory = new MechFactory(
            new TotalWarfareRulesProvider(),
            new ClassicBattletechComponentProvider(),
            Substitute.For<ILocalizationService>());
        var factory = Substitute.For<IMechFactory>();
        factory.Create(Arg.Any<UnitData>()).Returns(call => mechFactory.Create(call.Arg<UnitData>()));
        _battleValueCalculator.CalculateBattleValue(Arg.Any<IUnit>())
            .Returns(call => Breakdown(_designBattleValues[call.Arg<IUnit>().Model]));
        _dispatcherService.When(x => x.RunOnUIThread(Arg.Any<Action>()))
            .Do(x => x.Arg<Action>()());

        _session = new GameSetupSession(
            _unitsLoader,
            _dispatcherService,
            Substitute.For<IGameFactory>(),
            factory,
            _battleValueCalculator,
            Substitute.For<IBotManager>(),
            new DefaultPlayerStore(Substitute.For<IFileCachingService>()),
            new GameSetupDialogService(factory, _battleValueCalculator, tint => new ColorPickerViewModel(tint)),
            new LocalPlayerCommands(Substitute.For<IBotManager>()),
            new RandomUnitSelector(_ => 0),
            Substitute.For<IPilotProvider>());
    }

    [Fact]
    public async Task CanAddRandomUnits_RequiresALoadedCatalogueALimitAndAPositiveRemainingBudget()
    {
        var playerVm = await CreatePlayerAsync();
        _session.ApplyServerConfig(new GameServerConfig { MaxBattleValuePerPlayer = 200 });
        _session.CanAddRandomUnits(playerVm).ShouldBeFalse("the catalogue has not been loaded");

        await LoadCatalogueAsync(("Light", 100));
        _session.CanAddRandomUnits(playerVm).ShouldBeTrue();

        _session.ApplyServerConfig(GameServerConfig.Unlimited);
        _session.CanAddRandomUnits(playerVm).ShouldBeFalse("the limit is disabled");

        _session.ApplyServerConfig(new GameServerConfig { MaxBattleValuePerPlayer = 200 });
        await playerVm.AddUnit(CatalogueUnit("Full", 200));
        _session.CanAddRandomUnits(playerVm).ShouldBeFalse("no budget remains");
    }

    [Fact]
    public async Task CanAddRandomUnits_RejectsRemoteAndJoinedPlayers()
    {
        var localPlayer = await CreatePlayerAsync();
        await LoadCatalogueAsync(("Light", 100));
        _session.ApplyServerConfig(new GameServerConfig { MaxBattleValuePerPlayer = 200 });

        localPlayer.Player.Status = PlayerStatus.Joined;
        _session.CanAddRandomUnits(localPlayer).ShouldBeFalse();

        localPlayer.Player.Status = PlayerStatus.NotJoined;
        var remotePlayer = CreatePlayer(isLocalPlayer: false);
        _session.CanAddRandomUnits(remotePlayer).ShouldBeFalse();
    }

    [Fact]
    public async Task CanAddRandomUnits_IsFalseWhileTheCatalogueIsLoading()
    {
        var catalogueRead = new TaskCompletionSource<List<UnitData>>();
        _unitsLoader.LoadUnits().Returns(catalogueRead.Task);
        var playerVm = await CreatePlayerAsync();
        _session.ApplyServerConfig(new GameServerConfig { MaxBattleValuePerPlayer = 200 });

        var loading = _session.LoadAvailableUnitsAsync();
        _session.IsAvailableUnitsLoading.ShouldBeTrue();
        _session.CanAddRandomUnits(playerVm).ShouldBeFalse();

        catalogueRead.SetResult([CatalogueUnit("Light", 100)]);
        await loading;
        _session.IsAvailableUnitsLoading.ShouldBeFalse();
        _session.CanAddRandomUnits(playerVm).ShouldBeTrue();
    }

    [Fact]
    public async Task LoadAvailableUnitsAsync_StaysLoadingUntilAllOverlappingReadsComplete()
    {
        var playerVm = await CreatePlayerAsync();
        _session.ApplyServerConfig(new GameServerConfig { MaxBattleValuePerPlayer = 200 });
        var firstRead = new TaskCompletionSource<List<UnitData>>();
        var secondRead = new TaskCompletionSource<List<UnitData>>();
        _unitsLoader.LoadUnits().Returns(firstRead.Task, secondRead.Task);

        var firstLoad = _session.LoadAvailableUnitsAsync();
        var secondLoad = _session.LoadAvailableUnitsAsync();
        firstRead.SetResult([CatalogueUnit("Light", 100)]);
        await firstLoad;

        _session.IsAvailableUnitsLoading.ShouldBeTrue("another catalogue read is still pending");
        _session.CanAddRandomUnits(playerVm).ShouldBeFalse();

        secondRead.SetResult([CatalogueUnit("Medium", 150)]);
        await secondLoad;

        _session.IsAvailableUnitsLoading.ShouldBeFalse();
        _session.CanAddRandomUnits(playerVm).ShouldBeTrue();
        _session.AvailableUnits.ShouldHaveSingleItem().Model.ShouldBe("Medium");
    }

    [Fact]
    public async Task LoadAvailableUnitsAsync_KeepsTheLatestStartedReadWhenReadsFinishOutOfOrder()
    {
        var playerVm = await CreatePlayerAsync();
        _session.ApplyServerConfig(new GameServerConfig { MaxBattleValuePerPlayer = 200 });
        var firstRead = new TaskCompletionSource<List<UnitData>>();
        var secondRead = new TaskCompletionSource<List<UnitData>>();
        _unitsLoader.LoadUnits().Returns(firstRead.Task, secondRead.Task);

        var firstLoad = _session.LoadAvailableUnitsAsync();
        var secondLoad = _session.LoadAvailableUnitsAsync();
        secondRead.SetResult([CatalogueUnit("Medium", 150)]);
        await secondLoad;

        _session.AvailableUnits.ShouldHaveSingleItem().Model.ShouldBe("Medium");
        _session.IsAvailableUnitsLoading.ShouldBeTrue();

        firstRead.SetResult([CatalogueUnit("Light", 100)]);
        await firstLoad;

        _session.AvailableUnits.ShouldHaveSingleItem().Model.ShouldBe("Medium",
            "an older read must not overwrite the newer snapshot");
        _session.IsAvailableUnitsLoading.ShouldBeFalse();
        _session.CanAddRandomUnits(playerVm).ShouldBeTrue();
    }

    [Fact]
    public async Task LoadAvailableUnitsAsync_StopsLoadingWhenTheLastOverlappingReadFails()
    {
        var firstRead = new TaskCompletionSource<List<UnitData>>();
        var secondRead = new TaskCompletionSource<List<UnitData>>();
        _unitsLoader.LoadUnits().Returns(firstRead.Task, secondRead.Task);
        var firstLoad = _session.LoadAvailableUnitsAsync();
        var secondLoad = _session.LoadAvailableUnitsAsync();
        firstRead.SetResult([CatalogueUnit("Light", 100)]);
        await firstLoad;

        secondRead.SetException(new InvalidOperationException("catalogue failed"));
        await Should.ThrowAsync<InvalidOperationException>(secondLoad);

        _session.IsAvailableUnitsLoading.ShouldBeFalse();
        _session.AvailableUnits.ShouldHaveSingleItem().Model.ShouldBe("Light");
    }

    [Fact]
    public async Task AddRandomUnitsAsync_PreservesStagedUnitsAndStagesACopyWithItsOwnPilot()
    {
        var playerVm = await CreatePlayerAsync();
        _session.ApplyServerConfig(new GameServerConfig { MaxBattleValuePerPlayer = 200 });
        await LoadCatalogueAsync(("Light", 100));
        var stagedUnit = CatalogueUnit("Staged", 50);
        var stagedPilot = PilotData.CreateDefaultPilot("Veteran", "Ace");
        await playerVm.AddUnit(stagedUnit, stagedPilot);

        var added = await _session.AddRandomUnitsAsync(playerVm);

        added.ShouldBeTrue();
        playerVm.Units.Count.ShouldBe(2);
        playerVm.Units[0].Id.ShouldBe(stagedUnit.Id!.Value, "the staged unit keeps its identity");
        playerVm.GetPilotDataForUnit(stagedUnit.Id!.Value).ShouldBe(stagedPilot);
        var randomUnit = playerVm.Units[1];
        (randomUnit.Id != Guid.Empty).ShouldBeTrue("every generated unit receives its own id");
        (randomUnit.Id != stagedUnit.Id!.Value).ShouldBeTrue();
        randomUnit.Model.ShouldBe("Light");
        playerVm.GetPilotDataForUnit(randomUnit.Id).ShouldNotBeNull();
        playerVm.UsedBattleValue.ShouldBe(150);
        playerVm.RemainingBattleValue.ShouldBe(50);
    }

    [Fact]
    public async Task AddRandomUnitsAsync_FillsTheRemainingBudgetWithTheAvailableDesign()
    {
        var playerVm = await CreatePlayerAsync();
        _session.ApplyServerConfig(new GameServerConfig { MaxBattleValuePerPlayer = 300 });
        await LoadCatalogueAsync(("Light", 100));
        await playerVm.AddUnit(CatalogueUnit("Staged", 50));

        var added = await _session.AddRandomUnitsAsync(playerVm);

        added.ShouldBeTrue();
        playerVm.Units.Count.ShouldBe(3);
        playerVm.UsedBattleValue.ShouldBe(250);
        playerVm.RemainingBattleValue.ShouldBe(50);
    }

    [Fact]
    public async Task AddRandomUnitsAsync_CalculatesEachDesignBattleValueOnlyOnceForTheFill()
    {
        var playerVm = await CreatePlayerAsync();
        _session.ApplyServerConfig(new GameServerConfig { MaxBattleValuePerPlayer = 300 });
        await LoadCatalogueAsync(("Light", 100));

        var added = await _session.AddRandomUnitsAsync(playerVm);

        added.ShouldBeTrue();
        playerVm.Units.Count.ShouldBe(3);
        playerVm.UsedBattleValue.ShouldBe(300);
        _battleValueCalculator.Received(1).CalculateBattleValue(Arg.Any<IUnit>());
    }

    [Fact]
    public async Task AddRandomUnitsAsync_WhenNoDesignFits_DoesNotChangeTheForce()
    {
        var playerVm = await CreatePlayerAsync();
        _session.ApplyServerConfig(new GameServerConfig { MaxBattleValuePerPlayer = 200 });
        await LoadCatalogueAsync(("Heavy", 300));

        var added = await _session.AddRandomUnitsAsync(playerVm);

        added.ShouldBeFalse();
        playerVm.Units.ShouldBeEmpty();
        playerVm.UsedBattleValue.ShouldBe(0);
    }

    [Fact]
    public async Task AddRandomUnitsAsync_RechecksEligibilityAtExecutionTime()
    {
        var playerVm = await CreatePlayerAsync();
        _session.ApplyServerConfig(new GameServerConfig { MaxBattleValuePerPlayer = 200 });
        await LoadCatalogueAsync(("Light", 100));
        playerVm.Player.Status = PlayerStatus.Joined;

        var added = await _session.AddRandomUnitsAsync(playerVm);

        added.ShouldBeFalse();
        playerVm.Units.ShouldBeEmpty();
    }

    [Fact]
    public async Task AddRandomUnitsCommand_ShowsLocalizedWarningOnlyWhenNoDesignFits()
    {
        var playerVm = await CreatePlayerAsync();
        _session.ApplyServerConfig(new GameServerConfig { MaxBattleValuePerPlayer = 200 });
        await LoadCatalogueAsync(("Heavy", 300));
        playerVm.HasRandomAddWarning.ShouldBeFalse();

        await ((IAsyncCommand)playerVm.AddRandomUnitsCommand).ExecuteAsync();

        playerVm.HasRandomAddWarning.ShouldBeTrue();

        _designBattleValues["Heavy"] = 100;
        await ((IAsyncCommand)playerVm.AddRandomUnitsCommand).ExecuteAsync();

        playerVm.HasRandomAddWarning.ShouldBeFalse();
        playerVm.Units.Count.ShouldBe(2);
        playerVm.UsedBattleValue.ShouldBe(200);
    }

    [Fact]
    public async Task LoadAvailableUnitsAsync_RefreshesThePlayersCommandState()
    {
        var playerVm = await CreatePlayerAsync();
        _session.ApplyServerConfig(new GameServerConfig { MaxBattleValuePerPlayer = 200 });
        var notifications = new List<string>();
        playerVm.PropertyChanged += (_, args) => notifications.Add(args.PropertyName!);

        await LoadCatalogueAsync(("Light", 100));

        notifications.ShouldContain(nameof(PlayerViewModel.CanAddRandomUnits));
        notifications.ShouldContain(nameof(PlayerViewModel.IsRandomAddVisible));
        playerVm.CanAddRandomUnits.ShouldBeTrue();
        _dispatcherService.Received().RunOnUIThread(Arg.Any<Action>());
    }

    [Fact]
    public async Task AddRandomUnitsAsync_WhenBudgetChangesDuringFill_ShouldStopBeforeOverBudget()
    {
        var session = CreateSession(new RandomUnitSelector(_ => 0));
        var playerVm = await CreatePlayerAsync(session);
        session.ApplyServerConfig(new GameServerConfig { MaxBattleValuePerPlayer = 200 });
        await LoadCatalogueAsync(session, ("LightA", 100), ("LightB", 100));
        playerVm.Units.CollectionChanged += (_, _) =>
        {
            if (playerVm.Units.Count == 1)
                session.ApplyServerConfig(new GameServerConfig { MaxBattleValuePerPlayer = 100 });
        };

        var added = await session.AddRandomUnitsAsync(playerVm);

        added.ShouldBeTrue();
        playerVm.Units.Count.ShouldBe(1);
        playerVm.UsedBattleValue.ShouldBe(100);
        playerVm.IsOverBattleValueBudget.ShouldBeFalse();
    }

    private async Task<PlayerViewModel> CreatePlayerAsync(GameSetupSession? session = null)
    {
        var targetSession = session ?? _session;
        var playerVm = CreatePlayer(session: targetSession);
        await targetSession.AddPlayerAsync(
            null,
            PlayerControlType.Human,
            (_, _) => playerVm,
            canAddPlayer: true);
        return playerVm;
    }

    private PlayerViewModel CreatePlayer(bool isLocalPlayer = true, GameSetupSession? session = null)
    {
        var targetSession = session ?? _session;
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        return new PlayerViewModel(
            player,
            isLocalPlayer,
            calculateBattleValue: unit => _designBattleValues[unit.Model],
            canAddRandomUnits: targetSession.CanAddRandomUnits,
            addRandomUnits: targetSession.AddRandomUnitsAsync);
    }

    private GameSetupSession CreateSession(RandomUnitSelector selector)
    {
        var mechFactory = new MechFactory(
            new TotalWarfareRulesProvider(),
            new ClassicBattletechComponentProvider(),
            Substitute.For<ILocalizationService>());
        var factory = Substitute.For<IMechFactory>();
        factory.Create(Arg.Any<UnitData>()).Returns(call => mechFactory.Create(call.Arg<UnitData>()));

        return new GameSetupSession(
            _unitsLoader,
            _dispatcherService,
            Substitute.For<IGameFactory>(),
            factory,
            _battleValueCalculator,
            Substitute.For<IBotManager>(),
            new DefaultPlayerStore(Substitute.For<IFileCachingService>()),
            new GameSetupDialogService(factory, _battleValueCalculator, tint => new ColorPickerViewModel(tint)),
            new LocalPlayerCommands(Substitute.For<IBotManager>()),
            selector,
            Substitute.For<IPilotProvider>());
    }

    private async Task LoadCatalogueAsync(params (string Model, int BattleValue)[] designs)
    {
        await LoadCatalogueAsync(_session, designs);
    }

    private async Task LoadCatalogueAsync(GameSetupSession session, params (string Model, int BattleValue)[] designs)
    {
        foreach (var design in designs)
        {
            _designBattleValues[design.Model] = design.BattleValue;
        }
        _unitsLoader.LoadUnits().Returns(designs.Select(design => CatalogueUnit(design.Model, design.BattleValue)).ToList());
        await session.LoadAvailableUnitsAsync();
    }

    private UnitData CatalogueUnit(string model, int battleValue)
    {
        _designBattleValues[model] = battleValue;
        return MechFactoryTests.CreateDummyMechData() with
        {
            Id = Guid.NewGuid(),
            Chassis = model,
            Model = model
        };
    }

    private static BattleValueBreakdown Breakdown(int total) => new()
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
        UnskilledBattleValue = 0,
        Total = total
    };
}
