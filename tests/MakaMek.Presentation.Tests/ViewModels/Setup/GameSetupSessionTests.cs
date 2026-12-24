using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Bots.Models;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Players;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Models.Game.Factories;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.Setup;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MakaMek.Services;
using Sanet.MVVM.Core.Services;
using Shouldly;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Models.Units.Pilots;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels.Setup;

public class GameSetupSessionTests
{
    private readonly IFileCachingService _cachingService = Substitute.For<IFileCachingService>();
    private readonly IUnitsLoader _unitsLoader = Substitute.For<IUnitsLoader>();
    private readonly IPilotProvider _pilotProvider = Substitute.For<IPilotProvider>();
    private readonly GameSetupSession _sut;

    public GameSetupSessionTests()
    {
        _sut = CreateSession(_pilotProvider);
    }

    [Fact]
    public void CreateDefaultPilot_UsesTheSessionPilotProvider()
    {
        var expected = PilotData.CreateDefaultPilot("Session", "Pilot");
        _pilotProvider.CreatePilot().Returns(expected);

        _sut.CreateDefaultPilot().ShouldBe(expected);

        _pilotProvider.Received(1).CreatePilot();
    }

    [Fact]
    public void CreateDefaultPilot_EachSessionHasItsOwnProviderCursor()
    {
        var firstSession = CreateSession(CreatePilotProvider("Alpha One"));
        var secondSession = CreateSession(CreatePilotProvider("Alpha One"));

        firstSession.CreateDefaultPilot().FirstName.ShouldBe("Alpha");
        firstSession.CreateDefaultPilot().FirstName.ShouldBe("MechWarrior");
        secondSession.CreateDefaultPilot().FirstName.ShouldBe("Alpha");
    }

    private GameSetupSession CreateSession(IPilotProvider pilotProvider) =>
        new(
            _unitsLoader,
            Substitute.For<IDispatcherService>(),
            Substitute.For<IGameFactory>(),
            Substitute.For<IMechFactory>(),
            Substitute.For<IBattleValueCalculator>(),
            Substitute.For<IBotManager>(),
            new DefaultPlayerStore(_cachingService),
            new GameSetupDialogService(
                Substitute.For<IMechFactory>(),
                Substitute.For<IBattleValueCalculator>(),
                tint => new ColorPickerViewModel(tint)),
            new LocalPlayerCommands(Substitute.For<IBotManager>()),
            new RandomUnitSelector(),
            pilotProvider);

    private static PilotProvider CreatePilotProvider(string content) =>
        new(
            () => new MemoryStream(Encoding.UTF8.GetBytes(content)),
            NullLogger<PilotProvider>.Instance);

    [Fact]
    public async Task AddDefaultPlayerAsync_RechecksAdmissionAfterLoadingTheCachedPlayer()
    {
        // Arrange - the default-player read stays pending while the lobby fills up
        var cacheRead = new TaskCompletionSource<byte[]?>();
        _cachingService.TryGetCachedFile(Arg.Any<string>()).Returns(cacheRead.Task);
        var canAddPlayer = true;

        // Act
        var addTask = _sut.AddDefaultPlayerAsync(
            (_, _) => throw new InvalidOperationException("the default player must not be created"),
            () => canAddPlayer);
        canAddPlayer = false;
        cacheRead.SetResult(null);

        // Assert - the stale pre-read admission must not add a fifth player
        (await addTask).ShouldBeFalse();
        _sut.Players.ShouldBeEmpty();
    }

    [Fact]
    public async Task ShowColorPickerAsync_ShouldApplyTheChosenTintToThePlayer()
    {
        // Arrange
        var navigationService = StubColorPicker(ColorSelectionResult.WithTint("#abcdef"));
        var playerVm = CreateLocalPlayer("#112233");

        // Act
        await _sut.ShowColorPickerAsync(navigationService, playerVm);

        // Assert
        playerVm.Tint.ShouldBe("#ABCDEF");
        playerVm.Player.Tint.ShouldBe("#ABCDEF");
    }

    [Fact]
    public async Task ShowColorPickerAsync_WhenCancelled_ShouldLeaveTheTintUnchanged()
    {
        // Arrange
        var navigationService = StubColorPicker(ColorSelectionResult.Cancelled());
        var playerVm = CreateLocalPlayer("#112233");

        // Act
        await _sut.ShowColorPickerAsync(navigationService, playerVm);

        // Assert
        playerVm.Tint.ShouldBe("#112233");
    }

    [Fact]
    public async Task ShowColorPickerAsync_WhenTheTintIsNotEditable_ShouldNotOpenTheDialog()
    {
        // Arrange
        var navigationService = Substitute.For<INavigationService>();
        var playerVm = CreateLocalPlayer();
        playerVm.Player.Status = PlayerStatus.Joined;

        // Act
        await _sut.ShowColorPickerAsync(navigationService, playerVm);

        // Assert
        await navigationService.DidNotReceive()
            .ShowViewModelForResultAsync<ColorPickerViewModel, ColorSelectionResult>(
                Arg.Any<ColorPickerViewModel>());
    }

    [Fact]
    public async Task ShowColorPickerAsync_WhenThePlayerJoinsWhileTheDialogIsOpen_ShouldDiscardTheResult()
    {
        // Arrange - the dialog is still open when the player's status changes
        var playerVm = CreateLocalPlayer("#112233");
        var navigationService = Substitute.For<INavigationService>();
        navigationService
            .ShowViewModelForResultAsync<ColorPickerViewModel, ColorSelectionResult>(
                Arg.Any<ColorPickerViewModel>())
            .Returns(_ =>
            {
                playerVm.Player.Status = PlayerStatus.Joined;
                return Task.FromResult(ColorSelectionResult.WithTint("#00FF00"));
            });

        // Act
        await _sut.ShowColorPickerAsync(navigationService, playerVm);

        // Assert - the tint is published on join, so a late choice must not be applied
        playerVm.Player.Tint.ShouldBe("#112233");
    }

    [Fact]
    public void ApplyServerConfig_UpdatesEveryPlayerBudgetAndKeepsOverBudgetUnits()
    {
        var player = new Player(
            PlayerData.CreateDefault(),
            PlayerControlType.Human);
        var playerVm = new PlayerViewModel(
            player,
            isLocalPlayer: true,
            calculateBattleValue: _ => 600);
        playerVm.AddUnits(
            [MechFactoryTests.CreateDummyMechData()],
            []);
        _sut.Players.Add(playerVm);

        _sut.ApplyServerConfig(new GameServerConfig { MaxBattleValuePerPlayer = 500 });

        _sut.MaxBattleValuePerPlayer.ShouldBe(500);
        playerVm.BattleValueLimit.ShouldBe(500);
        playerVm.IsOverBattleValueBudget.ShouldBeTrue();
        playerVm.Units.ShouldHaveSingleItem();
        playerVm.CanJoin.ShouldBeFalse();
    }

    [Fact]
    public void ApplyServerConfig_WithUnlimitedConfig_RemovesEveryPlayerBudget()
    {
        var playerVm = CreateLocalPlayer();
        _sut.Players.Add(playerVm);
        _sut.ApplyServerConfig(new GameServerConfig { MaxBattleValuePerPlayer = 5000 });

        _sut.ApplyServerConfig(GameServerConfig.Unlimited);

        _sut.MaxBattleValuePerPlayer.ShouldBeNull();
        playerVm.HasBattleValueLimit.ShouldBeFalse();
    }

    [Fact]
    public async Task AddPlayerAsync_AppliesTheCurrentLimitToTheNewPlayer()
    {
        _sut.ApplyServerConfig(new GameServerConfig { MaxBattleValuePerPlayer = 5000 });

        await _sut.AddPlayerAsync(null, PlayerControlType.Human,
            (player, _) => new PlayerViewModel(player, isLocalPlayer: true), canAddPlayer: true);

        _sut.Players.ShouldHaveSingleItem().BattleValueLimit.ShouldBe(5000);
    }

    [Fact]
    public async Task ShowAvailableUnitsTable_OpensPickerWithThePlayersRemainingBudget()
    {
        _unitsLoader.LoadUnits().Returns([]);
        await _sut.LoadAvailableUnitsAsync();
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var playerVm = new PlayerViewModel(player, isLocalPlayer: true);
        _sut.Players.Add(playerVm);
        _sut.ApplyServerConfig(new GameServerConfig { MaxBattleValuePerPlayer = 5000 });
        var navigationService = Substitute.For<INavigationService>();
        navigationService
            .ShowViewModelForResultAsync<AvailableUnitsTableViewModel, UnitSelectionResult>(
                Arg.Any<AvailableUnitsTableViewModel>())
            .Returns(UnitSelectionResult.Cancelled());

        await _sut.ShowAvailableUnitsTableAsync(navigationService, playerVm);

        await navigationService.Received(1)
            .ShowViewModelForResultAsync<AvailableUnitsTableViewModel, UnitSelectionResult>(
                Arg.Is<AvailableUnitsTableViewModel>(vm => vm.RemainingBattleValue == 5000));
    }

    private static PlayerViewModel CreateLocalPlayer(string tint = "#112233")
    {
        var player = new Player(
            PlayerData.CreateDefault() with { Tint = tint },
            PlayerControlType.Human);
        return new PlayerViewModel(player, isLocalPlayer: true);
    }

    private static INavigationService StubColorPicker(ColorSelectionResult result)
    {
        var navigationService = Substitute.For<INavigationService>();
        navigationService
            .ShowViewModelForResultAsync<ColorPickerViewModel, ColorSelectionResult>(
                Arg.Any<ColorPickerViewModel>())
            .Returns(result);
        return navigationService;
    }
}
