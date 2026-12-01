using AsyncAwaitBestPractices.MVVM;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.Setup;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels;

public class ColorPickerViewModelTests
{
    [Theory]
    [InlineData("#ff0000", "#FF0000")]
    [InlineData("00ff00", "#00FF00")]
    [InlineData("#CC00FF00", "#00FF00")]
    [InlineData(null, PlayerTint.Default)]
    [InlineData("", PlayerTint.Default)]
    [InlineData("not-a-color", PlayerTint.Default)]
    public void Constructor_ShouldNormalizeTheInitialTint(string? initialTint, string expected)
    {
        var sut = new ColorPickerViewModel(initialTint);

        sut.SelectedTint.ShouldBe(expected);
    }

    [Fact]
    public void SelectedTint_ShouldNormalizeAssignedValues()
    {
        var sut = new ColorPickerViewModel("#000000");

        sut.SelectedTint = "#abcdef";

        sut.SelectedTint.ShouldBe("#ABCDEF");
    }

    [Fact]
    public async Task AcceptCommand_ShouldReturnTheSelectedTint()
    {
        var sut = new ColorPickerViewModel("#123456");
        sut.SelectedTint = "#abcdef";

        await ((IAsyncCommand)sut.AcceptCommand).ExecuteAsync();

        var result = await sut.GetResultAsync();
        result.Tint.ShouldBe("#ABCDEF");
    }

    [Fact]
    public async Task CancelCommand_ShouldReturnCancellation()
    {
        var sut = new ColorPickerViewModel("#123456");

        await ((IAsyncCommand)sut.CancelCommand).ExecuteAsync();

        var result = await sut.GetResultAsync();
        result.Tint.ShouldBeNull();
    }
}
