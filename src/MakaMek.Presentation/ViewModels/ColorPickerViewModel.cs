using System.Windows.Input;
using AsyncAwaitBestPractices.MVVM;
using Sanet.MakaMek.Presentation.ViewModels.Setup;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MVVM.Core.ViewModels;

namespace Sanet.MakaMek.Presentation.ViewModels;

/// <summary>
/// Modal that lets a player replace the randomly generated tint with a color of their choice.
/// The selection is held as an opaque <c>#RRGGBB</c> string so the presentation layer stays
/// UI-framework agnostic; the view converts it to and from the picker's color value.
/// </summary>
public class ColorPickerViewModel : BaseViewModel, IResultProvider<ColorSelectionResult>
{
    private readonly TaskCompletionSource<ColorSelectionResult> _resultTaskCompletionSource = new();
    private string _selectedTint;

    public ColorPickerViewModel(string? initialTint)
    {
        _selectedTint = PlayerTint.Normalize(initialTint);
        AcceptCommand = new AsyncCommand(Accept);
        CancelCommand = new AsyncCommand(Cancel);
    }

    /// <summary>
    /// Gets or sets the currently selected tint as an opaque <c>#RRGGBB</c> string.
    /// </summary>
    public string SelectedTint
    {
        get => _selectedTint;
        set => SetProperty(ref _selectedTint, PlayerTint.Normalize(value));
    }

    /// <summary>
    /// Command that closes the dialog, returning the selected tint.
    /// </summary>
    public ICommand AcceptCommand { get; }

    /// <summary>
    /// Command that closes the dialog without changing the tint.
    /// </summary>
    public ICommand CancelCommand { get; }

    private Task Accept()
    {
        _resultTaskCompletionSource.TrySetResult(ColorSelectionResult.WithTint(SelectedTint));
        return Task.CompletedTask;
    }

    private Task Cancel()
    {
        _resultTaskCompletionSource.TrySetResult(ColorSelectionResult.Cancelled());
        return Task.CompletedTask;
    }

    /// <summary>
    /// Gets a task that completes with the chosen tint or a cancellation.
    /// Note: this method returns the same task instance on every call, so create a new view model
    /// for each dialog invocation.
    /// </summary>
    public Task<ColorSelectionResult> GetResultAsync() => _resultTaskCompletionSource.Task;
}
