using NSubstitute;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Bots.Models;
using Sanet.MakaMek.Core.Data.Game.Players;
using Sanet.MakaMek.Core.Models.Game.Factories;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.Setup;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MakaMek.Services;
using Sanet.MVVM.Core.Services;
using Shouldly;
using Sanet.MakaMek.Core.Models.Game.Mechanics;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels.Setup;

public class GameSetupSessionTests
{
    private readonly IFileCachingService _cachingService = Substitute.For<IFileCachingService>();
    private readonly IUnitsLoader _unitsLoader = Substitute.For<IUnitsLoader>();
    private readonly GameSetupSession _sut;

    public GameSetupSessionTests()
    {
        _sut = new GameSetupSession(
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
            new LocalPlayerCommands(Substitute.For<IBotManager>()));
    }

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
    public void InitializeJoinClientSession_StartsUnsynchronizedUntilSnapshotArrives()
    {
        _sut.InitializeJoinClientSession();

        _sut.IsServerConfigSynchronized.ShouldBeFalse();
        _sut.MaxBattleValuePerPlayer.ShouldBeNull();

        _sut.ApplyServerConfigSnapshot(new Sanet.MakaMek.Core.Data.Game.GameServerConfig
        {
            MaxBattleValuePerPlayer = 4000
        });

        _sut.IsServerConfigSynchronized.ShouldBeTrue();
        _sut.MaxBattleValuePerPlayer.ShouldBe(4000);
    }

    [Fact]
    public void ApplyServerConfigSnapshot_UpdatesEveryPlayerBudgetAndCanJoinState()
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

        _sut.ApplyServerConfigSnapshot(new Sanet.MakaMek.Core.Data.Game.GameServerConfig
        {
            MaxBattleValuePerPlayer = 500
        });

        playerVm.BattleValueLimit.ShouldBe(500);
        playerVm.HasBattleValueLimit.ShouldBeTrue();
        playerVm.IsOverBattleValueBudget.ShouldBeTrue();
        playerVm.CanJoin.ShouldBeFalse();
    }

    [Fact]
    public void ApplyHostServerConfig_UpdatesConfigAndAllowsDisablingLimit()
    {
        var playerVm = CreateLocalPlayer();
        _sut.Players.Add(playerVm);

        _sut.ApplyHostServerConfig(new Sanet.MakaMek.Core.Data.Game.GameServerConfig
        {
            MaxBattleValuePerPlayer = 5000
        });
        _sut.MaxBattleValuePerPlayer.ShouldBe(5000);
        playerVm.BattleValueLimit.ShouldBe(5000);

        _sut.ApplyHostServerConfig(Sanet.MakaMek.Core.Data.Game.GameServerConfig.Unlimited);
        _sut.MaxBattleValuePerPlayer.ShouldBeNull();
        playerVm.HasBattleValueLimit.ShouldBeFalse();
    }

    [Fact]
    public async Task ShowAvailableUnitsTable_DoesNotOpenUntilServerConfigIsSynchronized()
    {
        _unitsLoader.LoadUnits().Returns([]);
        await _sut.LoadAvailableUnitsAsync();
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var playerVm = new PlayerViewModel(player, isLocalPlayer: true);
        _sut.Players.Add(playerVm);
        _sut.InitializeJoinClientSession();
        var navigationService = Substitute.For<INavigationService>();
        navigationService
            .ShowViewModelForResultAsync<AvailableUnitsTableViewModel, UnitSelectionResult>(
                Arg.Any<AvailableUnitsTableViewModel>())
            .Returns(UnitSelectionResult.Cancelled());

        await _sut.ShowAvailableUnitsTableAsync(navigationService, playerVm);

        await navigationService.DidNotReceive()
            .ShowViewModelForResultAsync<AvailableUnitsTableViewModel, UnitSelectionResult>(
                Arg.Any<AvailableUnitsTableViewModel>());

        _sut.ApplyServerConfigSnapshot(new Sanet.MakaMek.Core.Data.Game.GameServerConfig
        {
            MaxBattleValuePerPlayer = 5000
        });

        await _sut.ShowAvailableUnitsTableAsync(navigationService, playerVm);

        await navigationService.Received(1)
            .ShowViewModelForResultAsync<AvailableUnitsTableViewModel, UnitSelectionResult>(
                Arg.Is<AvailableUnitsTableViewModel>(vm => vm.RemainingBattleValue == 5000));
    }

    [Fact]
    public void SyncHostConfigToServer_WithLimitedHostConfig_PublishesTheConfig()
    {
        var gameManager = Substitute.For<Sanet.MakaMek.Core.Models.Game.IGameManager>();
        _sut.InitializeHostSession();
        var config = new Sanet.MakaMek.Core.Data.Game.GameServerConfig { MaxBattleValuePerPlayer = 4000 };
        _sut.ApplyHostServerConfig(config);

        _sut.SyncHostConfigToServer(gameManager);

        gameManager.Received(1).TryUpdateServerConfig(config);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SyncHostConfigToServer_WithoutALimitedHostConfig_DoesNotPublish(bool hostSession)
    {
        var gameManager = Substitute.For<Sanet.MakaMek.Core.Models.Game.IGameManager>();
        var limitedConfig = new Sanet.MakaMek.Core.Data.Game.GameServerConfig
        {
            MaxBattleValuePerPlayer = 4000
        };
        if (hostSession)
        {
            _sut.InitializeHostSession();
            _sut.ApplyHostServerConfig(Sanet.MakaMek.Core.Data.Game.GameServerConfig.Unlimited);
        }
        else
        {
            _sut.InitializeJoinClientSession();
            _sut.ApplyServerConfigSnapshot(limitedConfig);
        }

        _sut.SyncHostConfigToServer(gameManager);

        gameManager.DidNotReceive().TryUpdateServerConfig(
            Arg.Any<Sanet.MakaMek.Core.Data.Game.GameServerConfig>());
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
