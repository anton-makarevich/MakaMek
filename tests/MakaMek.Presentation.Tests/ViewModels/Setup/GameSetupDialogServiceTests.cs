using NSubstitute;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.Setup;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MVVM.Core.Services;
using Shouldly;
using Sanet.MakaMek.Core.Models.Game.Mechanics;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels.Setup;

public class GameSetupDialogServiceTests
{
    private readonly INavigationService _navigationService = Substitute.For<INavigationService>();
    private readonly GameSetupDialogService _sut;
    private string? _requestedTint;

    public GameSetupDialogServiceTests()
    {
        _sut = new GameSetupDialogService(
            Substitute.For<IMechFactory>(),
            Substitute.For<IBattleValueCalculator>(),
                tint =>
            {
                _requestedTint = tint;
                return new ColorPickerViewModel(tint);
            });
    }

    [Fact]
    public async Task ShowColorPickerAsync_WhenTheTintIsNotEditable_ReturnsNullWithoutOpeningTheDialog()
    {
        var result = await _sut.ShowColorPickerAsync(_navigationService, "#123456", canEdit: false);

        result.ShouldBeNull();
        _requestedTint.ShouldBeNull();
        await _navigationService.DidNotReceive()
            .ShowViewModelForResultAsync<ColorPickerViewModel, ColorSelectionResult>(
                Arg.Any<ColorPickerViewModel>());
    }

    [Fact]
    public async Task ShowColorPickerAsync_SeedsTheDialogWithTheCurrentTint()
    {
        StubResult(ColorSelectionResult.WithTint("#123456"));

        await _sut.ShowColorPickerAsync(_navigationService, "#123456", canEdit: true);

        _requestedTint.ShouldBe("#123456");
    }

    [Fact]
    public async Task ShowColorPickerAsync_WhenAccepted_ReturnsTheChosenTint()
    {
        StubResult(ColorSelectionResult.WithTint("#ABCDEF"));

        var result = await _sut.ShowColorPickerAsync(_navigationService, "#123456", canEdit: true);

        result.ShouldBe("#ABCDEF");
    }

    [Fact]
    public async Task ShowColorPickerAsync_WhenCancelled_ReturnsNull()
    {
        StubResult(ColorSelectionResult.Cancelled());

        var result = await _sut.ShowColorPickerAsync(_navigationService, "#123456", canEdit: true);

        result.ShouldBeNull();
    }

    private void StubResult(ColorSelectionResult result) =>
        _navigationService
            .ShowViewModelForResultAsync<ColorPickerViewModel, ColorSelectionResult>(
                Arg.Any<ColorPickerViewModel>())
            .Returns(result);
}
