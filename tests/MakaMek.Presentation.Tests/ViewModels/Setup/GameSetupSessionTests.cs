using NSubstitute;
using Sanet.MakaMek.Assets.Services;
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
    private readonly GameSetupSession _sut;

    public GameSetupSessionTests()
    {
        _sut = new GameSetupSession(
            Substitute.For<IUnitsLoader>(),
            Substitute.For<IDispatcherService>(),
            Substitute.For<IGameFactory>(),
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
